using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Security;
using ERP_Government.Application.Accounting.Reports.Common;
using ERP_Government.Application.FinancialSettings.Common.Services;
using ERP_Government.Domain.Accounting.Entities;
using ERP_Government.Domain.Accounting.Enums;
using Microsoft.EntityFrameworkCore;

namespace ERP_Government.Application.FinancialSettings.Commands.OpeningEntries;

// M13 — قيد الافتتاح للسنة التالية: يرحّل أرصدة الحسابات الدائمة (الأقسام 1 و2 —
// ويشمل ضمنياً 1743 التي تُرحَّل كما هي وفق قرار صاحب المشروع) من كل السنوات
// حتى السنة المصدر إلى قيد Opening مرحّل متوازن في السنة التالية، بقيد واحد لكل سنة
// (هوية مصدر YearOpening/nextYear/Create — الفهرس الفريد المفلتر يدعم الفحص).
// يُرفض الإنشاء إذا كان لأي حساب من المجموعة 28 رصيد غير مصفَّر (DEP-044 §3).
[Authorize(Policy = PermissionCodes.FiscalYearsOpen)]
public class CreateNextYearOpeningCommand : IRequest<Result<int>>
{
    public int SourceFiscalYearId { get; init; }
}

public class CreateNextYearOpeningCommandValidator : AbstractValidator<CreateNextYearOpeningCommand>
{
    public CreateNextYearOpeningCommandValidator()
    {
        RuleFor(x => x.SourceFiscalYearId)
            .GreaterThan(0).WithMessage("Source fiscal year ID is required.");
    }
}

public class CreateNextYearOpeningCommandHandler(
    IApplicationDbContext context,
    IDocumentSequenceService documentSequenceService) : IRequestHandler<CreateNextYearOpeningCommand, Result<int>>
{
    private const int BaseCurrencyId = 1;

    public async Task<Result<int>> Handle(
        CreateNextYearOpeningCommand request,
        CancellationToken cancellationToken)
    {
        var sourceYear = await context.FiscalYears
            .FindAsync(request.SourceFiscalYearId, cancellationToken);

        if (sourceYear is null)
            return Result<int>.Failure(["Source fiscal year not found."]);

        if (!sourceYear.IsClosed)
            return Result<int>.Failure(["Source fiscal year must be closed before creating the next year opening entry."]);

        var nextYear = await context.FiscalYears
            .FirstOrDefaultAsync(fy => fy.YearNumber == sourceYear.YearNumber + 1, cancellationToken);

        if (nextYear is null)
            return Result<int>.Failure(["Next fiscal year not found. Create it first."]);

        // تفرد القيد الافتتاحي لكل سنة — فحص الهوية قبل الإنشاء
        var previousOpenings = await context.JournalEntries
            .Where(entry => entry.SourceType == "YearOpening"
                         && entry.SourceId == nextYear.Id
                         && entry.SourceOperation == "Create")
            .Select(entry => new { entry.Id, entry.SourceAttempt, entry.EntryType, entry.EntryStatus })
            .ToListAsync(cancellationToken);
        var openingIds = previousOpenings.Select(entry => entry.Id).ToList();
        var reversedOpeningIds = await context.JournalEntries
            .Where(entry => entry.EntryStatus == EntryStatus.Posted
                         && entry.SourceType == "YearOpening"
                         && entry.SourceOperation == "Reverse"
                         && entry.ReversalOfId.HasValue
                         && openingIds.Contains(entry.ReversalOfId.Value))
            .Select(entry => entry.ReversalOfId!.Value)
            .ToListAsync(cancellationToken);
        var reversedOpeningIdSet = reversedOpeningIds.ToHashSet();
        var unresolvedOpenings = previousOpenings
            .Where(entry => entry.EntryType != MoveEntryType.Opening
                         || (entry.EntryStatus != EntryStatus.Posted && entry.EntryStatus != EntryStatus.Reversed)
                         || !reversedOpeningIdSet.Contains(entry.Id))
            .ToList();

        if (unresolvedOpenings.Count > 0)
            return Result<int>.Failure([$"An active or incomplete opening entry already exists for fiscal year {nextYear.Name}."]);

        var sourceAttempt = previousOpenings.Count == 0
            ? 1
            : previousOpenings.Max(entry => entry.SourceAttempt ?? 0) + 1;

        // اعتمد افتتاحية السنة المصدر والحركات اللاحقة لها؛ لا تجمع افتتاحيات السنوات القديمة مرة أخرى.
        var sourceBalances = await FiscalYearBalanceResolver.GetBalancesAsOfAsync(
            context,
            sourceYear.EndDate,
            cancellationToken);
        var sourceAccounts = await context.Accounts
            .Where(account => sourceBalances.Keys.Contains(account.Id))
            .Select(account => new { account.Id, account.Code })
            .ToListAsync(cancellationToken);
        var accountCodes = sourceAccounts.ToDictionary(account => account.Id, account => account.Code);
        var nets = sourceBalances
            .Where(balance => accountCodes.ContainsKey(balance.Key))
            .Select(balance => new
            {
                AccountId = balance.Key,
                AccountCode = accountCodes[balance.Key],
                NetDebit = balance.Value
            })
            .ToList();

        // DEP-044 §3 — يُمنع ترحيل أرصدة غير معالجة من حسابات المجموعة 28
        // (العمليات الجارية/التوزيع) إلى السنة التالية: يجب تصفيرها بالإقفال أولاً.
        var unsettledGroup28 = nets
            .Where(net => net.AccountCode.StartsWith("28", StringComparison.Ordinal) && net.NetDebit != 0m)
            .ToList();

        if (unsettledGroup28.Count > 0)
        {
            var details = string.Join(
                ", ",
                unsettledGroup28.Select(net =>
                    net.NetDebit > 0
                        ? $"{net.AccountCode} (مدين {net.NetDebit})"
                        : $"{net.AccountCode} (دائن {-net.NetDebit})"));

            return Result<int>.Failure([
                $"Group-28 accounts must be settled to zero before creating the opening entry: {details}."
            ]);
        }

        nets = nets
            .Where(net => net.AccountCode.Length > 0
                          && (net.AccountCode[0] == '1' || net.AccountCode[0] == '2')
                          && net.NetDebit != 0m)
            .ToList();

        if (nets.Count == 0)
            return Result<int>.Failure(["No opening balances to carry forward."]);

        var totalDebit = nets.Where(n => n.NetDebit > 0).Sum(n => n.NetDebit);
        var totalCredit = nets.Where(n => n.NetDebit < 0).Sum(n => -n.NetDebit);

        if (totalDebit != totalCredit)
            return Result<int>.Failure([
                $"Opening balances are not balanced: total debit ({totalDebit}) != total credit ({totalCredit})."
            ]);

        var firstPeriod = await context.FiscalPeriods
            .Where(p => p.FiscalYearId == nextYear.Id)
            .OrderBy(p => p.StartDate)
            .FirstOrDefaultAsync(cancellationToken);

        if (firstPeriod is null)
            return Result<int>.Failure(["No fiscal periods found for the next fiscal year."]);

        var entryNumber = await documentSequenceService.GenerateNextNumberAsync("JournalEntry", cancellationToken);
        if (entryNumber.StartsWith("Error:", StringComparison.OrdinalIgnoreCase))
            return Result<int>.Failure([entryNumber]);

        var journalEntry = new JournalEntry
        {
            EntryNumber = entryNumber,
            DocumentDate = nextYear.StartDate,
            PostingDate = nextYear.StartDate,
            EntryType = MoveEntryType.Opening,
            EntryStatus = EntryStatus.Posted,
            PeriodId = firstPeriod.Id,
            FiscalYearId = nextYear.Id,
            Narration = $"قيد افتتاحي للسنة المالية {nextYear.Name} من أرصدة {sourceYear.Name}",
            IsSystemGenerated = true,
            SourceType = "YearOpening",
            SourceId = nextYear.Id,
            SourceAttempt = sourceAttempt,
            SourceOperation = "Create",
            PostedAt = DateTimeOffset.UtcNow
        };

        context.JournalEntries.Add(journalEntry);
        await context.SaveChangesAsync(cancellationToken);

        var sequence = 1;
        foreach (var net in nets)
        {
            context.JournalEntryLines.Add(new JournalEntryLine
            {
                JournalEntryId = journalEntry.Id,
                Sequence = sequence++,
                AccountId = net.AccountId,
                Description = $"رصيد افتتاحي {nextYear.Name}",
                CurrencyId = BaseCurrencyId,
                ExchangeRate = 1,
                Debit = net.NetDebit > 0 ? net.NetDebit : 0m,
                Credit = net.NetDebit < 0 ? -net.NetDebit : 0m
            });
        }

        await context.SaveChangesAsync(cancellationToken);

        return Result<int>.Success(journalEntry.Id);
    }
}
