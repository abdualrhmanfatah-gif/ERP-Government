using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.FinancialSettings.Common.DTOs;
using ERP_Government.Application.FinancialSettings.Common.Services;
using ERP_Government.Domain.Accounting.Entities;
using ERP_Government.Domain.Accounting.Enums;
using ERP_Government.Domain.FinancialSettings.Enums;
using Microsoft.EntityFrameworkCore;

namespace ERP_Government.Application.FinancialSettings.Commands.ClosingEntries;

// T-017-031 — PostClosingEntryCommandHandler (M9/M10)
// ينشئ قيد إقفال Posted متوازناً من مقترح ClosingProposalCalculator وفق DEP-044 (النسخة 2):
// تصفير الإيرادات (مدين) والمصروفات (دائن) على حساب العمليات الجاري للقطاع (2814)
// + سطر التحويل (عجز: مدين 1743/دائن 281x — فائض: مدين 281x/دائن 2822 ثم مدين 2822/دائن 2221)
// + ترحيل رصيد 2822 الدائن إلى 2221 — بحيث 281x = 0 و2822 = 0 بعد التسلسل.
// يربط القيد بالسجل (JournalEntryId) وبالسنة (FiscalYear.ClosingJournalEntryId) (M10).
public class PostClosingEntryCommandHandler(
    IApplicationDbContext context,
    IDocumentSequenceService documentSequenceService) : IRequestHandler<PostClosingEntryCommand, Result<int>>
{
    // عملة القاعدة (YER) — قيود الإقفال بالعملة المحلية كما في قيود الإيرادات النظامية.
    private const int BaseCurrencyId = 1;

    public async Task<Result<int>> Handle(
        PostClosingEntryCommand request,
        CancellationToken cancellationToken)
    {
        var closingEntry = await context.YearEndClosingEntries
            .FindAsync(request.Id, cancellationToken);

        if (closingEntry is null)
            return Result<int>.Failure(["Closing entry not found."]);

        if (closingEntry.IsReversal)
            return Result<int>.Failure(["A reversal closing entry cannot be posted."]);

        if (closingEntry.Status != ClosingEntryStatus.Approved)
            return Result<int>.Failure(["Only approved closing entries can be posted."]);

        if (closingEntry.JournalEntryId is not null)
            return Result<int>.Failure(["Closing entry has already been posted."]);

        var fiscalYear = await context.FiscalYears
            .FindAsync(closingEntry.FiscalYearId, cancellationToken);

        if (fiscalYear is null)
            return Result<int>.Failure(["Fiscal year not found."]);

        ClosingProposalDto? proposal;

        try
        {
            proposal = await BuildProposalAsync(closingEntry.FiscalYearId, cancellationToken);
        }
        catch (InvalidOperationException ex)
        {
            // فشل فحوص المقترح (حسابات النتائج مفقودة، أو رصيد مدين على 2822،
            // أو ضوابط DEP-044 §3: 281x/2822 غير مصفّرة أو القيد غير متوازن) — رفض نظيف بلا ترحيل.
            return Result<int>.Failure([ex.Message]);
        }

        if (proposal is null || proposal.Lines.Count == 0)
            return Result<int>.Failure(["No closing balances found for this fiscal year."]);

        // الفترة المستخدمة لتاريخ الإقفال هي الفترة التي تغلق نهاية السنة.
        var period = await context.FiscalPeriods
            .Where(p => p.FiscalYearId == fiscalYear.Id
                        && p.StartDate <= fiscalYear.EndDate && p.EndDate >= fiscalYear.EndDate)
            .OrderByDescending(p => p.EndDate)
            .FirstOrDefaultAsync(cancellationToken)
            ?? await context.FiscalPeriods
                .Where(p => p.FiscalYearId == fiscalYear.Id)
                .OrderByDescending(p => p.EndDate)
                .FirstOrDefaultAsync(cancellationToken);

        if (period is null)
            return Result<int>.Failure(["No fiscal periods found for the fiscal year."]);

        var entryNumber = await documentSequenceService.GenerateNextNumberAsync("JournalEntry", cancellationToken);
        if (entryNumber.StartsWith("Error:", StringComparison.OrdinalIgnoreCase))
            return Result<int>.Failure([entryNumber]);

        var journalEntry = new JournalEntry
        {
            EntryNumber = entryNumber,
            DocumentDate = fiscalYear.EndDate,
            PostingDate = fiscalYear.EndDate,
            EntryType = MoveEntryType.SystemGenerated,
            EntryStatus = EntryStatus.Posted,
            PeriodId = period.Id,
            FiscalYearId = fiscalYear.Id,
            Narration = $"إقفال نتيجة النشاط للسنة المالية {fiscalYear.Name} ({closingEntry.ClosingEntryNumber})",
            IsSystemGenerated = true,
            SourceType = "YearEndClosing",
            SourceId = closingEntry.Id,
            SourceAttempt = 1,
            SourceOperation = "Create",
            PostedAt = DateTimeOffset.UtcNow
        };

        context.JournalEntries.Add(journalEntry);
        await context.SaveChangesAsync(cancellationToken);

        var sequence = 1;
        foreach (var line in proposal.Lines)
        {
            context.JournalEntryLines.Add(new JournalEntryLine
            {
                JournalEntryId = journalEntry.Id,
                Sequence = sequence++,
                AccountId = line.AccountId,
                Description = line.IsResult
                    ? (proposal.ResultType == "Surplus" ? "نتيجة النشاط (فائض)" : proposal.ResultType == "Loss" ? "نتيجة النشاط (خسارة)" : "نتيجة النشاط")
                    : $"إقفال حساب {line.AccountCode} - {line.AccountName}",
                CurrencyId = BaseCurrencyId,
                ExchangeRate = 1,
                Debit = line.Debit,
                Credit = line.Credit
            });
        }

        // ربط القيد (M10) + إغلاق السنة ومنع أي ترحيل لاحق عليها.
        closingEntry.JournalEntryId = journalEntry.Id;
        closingEntry.Status = ClosingEntryStatus.Posted;
        fiscalYear.ClosingJournalEntryId = journalEntry.Id;
        fiscalYear.Status = FiscalYearStatus.HardClosed;
        fiscalYear.IsClosed = true;

        await context.SaveChangesAsync(cancellationToken);

        return Result<int>.Success(journalEntry.Id);
    }

    private async Task<ClosingProposalDto?> BuildProposalAsync(
        int fiscalYearId,
        CancellationToken cancellationToken)
    {
        var accountNets = await ClosingProposalCalculator.GetAccountNetsAsync(
            context, fiscalYearId, cancellationToken);

        var resultAccountIds = await ClosingProposalCalculator.GetResultAccountIdsAsync(
            context, cancellationToken);

        if (!resultAccountIds.ContainsKey(ClosingProposalCalculator.CurrentSurplusAccountCode))
        {
            return null;
        }

        return ClosingProposalCalculator.Build(accountNets, resultAccountIds);
    }
}
