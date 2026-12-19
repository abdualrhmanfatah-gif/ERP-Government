using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.FinancialSettings.Common.Services;
using ERP_Government.Domain.Accounting.Entities;
using ERP_Government.Domain.Accounting.Enums;
using ERP_Government.Domain.FinancialSettings.Enums;

namespace ERP_Government.Application.FinancialSettings.Commands.ClosingEntries;

// T-017-030 — ReverseClosingEntryCommandHandler (M11)
// يعكس قيد الإقفال المرتبط (قيد عكسي Posted، أسطر معكوسة) ثم يعيد فتح السنة
// وفكّ قفل الفترات، ويولّد سجل إقفال عكسي (IsReversal=true, ReversalOfId)
// مرتبطاً بالقيد العكسي، ويضع حالة السجل الأصلي Reversed وإتاحة توليد إقفال جديد.
// العكس هنا لا يمر عبر ReverseJournalEntryCommand لأن حراسات الفترة/السنة فيه
// تشترط فترة مفتوحة — وقد فُكّ القفل أعلاه ضمن نفس المعاملة — وتجنب ربط صلاحية
// JournalEntries.Reverse بصلاحية ClosingEntries.Reverse.
public class ReverseClosingEntryCommandHandler(
    IApplicationDbContext context,
    IDocumentSequenceService documentSequenceService) : IRequestHandler<ReverseClosingEntryCommand, Result<int>>
{
    private const int BaseCurrencyId = 1;

    public async Task<Result<int>> Handle(
        ReverseClosingEntryCommand request,
        CancellationToken cancellationToken)
    {
        var original = await context.YearEndClosingEntries
            .Include(e => e.FiscalYear)
            .FirstOrDefaultAsync(e => e.Id == request.Id, cancellationToken);

        if (original is null)
            return Result<int>.Failure(["Closing entry not found."]);

        if (original.Status != ClosingEntryStatus.Posted)
            return Result<int>.Failure(["Only posted closing entries can be reversed."]);

        if (original.IsReversal)
            return Result<int>.Failure(["A reversal entry cannot be reversed again."]);

        if (original.JournalEntryId is null)
            return Result<int>.Failure(["Posted closing entry has no linked journal entry."]);

        var postedJournal = await context.JournalEntries
            .FindAsync(original.JournalEntryId.Value, cancellationToken);

        if (postedJournal is null)
            return Result<int>.Failure(["Linked closing journal entry not found."]);

        if (postedJournal.EntryStatus == EntryStatus.Reversed)
            return Result<int>.Failure(["Closing journal entry has already been reversed."]);

        var laterFiscalYearIds = await context.FiscalYears
            .Where(year => year.StartDate > original.FiscalYear.EndDate)
            .Select(year => year.Id)
            .ToListAsync(cancellationToken);
        if (await FiscalYearReversalGuard.HasUnreversedPostedEntriesAsync(
                context,
                laterFiscalYearIds,
                [],
                cancellationToken))
        {
            return Result<int>.Failure([
                "Cannot reverse this closing entry while later fiscal years contain posted entries that have not been reversed. " +
                "Reverse downstream transactions, closings, and opening entries in reverse fiscal-year order first."
            ]);
        }

        // Reopen fiscal year and unlock periods — قبل إنشاء القيد العكسي
        // (الحسابات الانتقالية للسنة تُفتح مع عكس الإقفال).
        var fiscalYear = original.FiscalYear;
        fiscalYear.Status = FiscalYearStatus.Open;
        fiscalYear.IsClosed = false;
        fiscalYear.ClosingJournalEntryId = null;

        var periods = await context.FiscalPeriods
            .Where(p => p.FiscalYearId == fiscalYear.Id && p.IsActive)
            .ToListAsync(cancellationToken);

        foreach (var period in periods)
        {
            period.IsLockedForPosting = false;
        }

        var originalLines = await context.JournalEntryLines
            .Where(l => l.JournalEntryId == postedJournal.Id)
            .ToListAsync(cancellationToken);

        var reversalEntryNumber = await documentSequenceService
            .GenerateNextNumberAsync("JournalEntry", cancellationToken);
        if (reversalEntryNumber.StartsWith("Error:", StringComparison.OrdinalIgnoreCase))
            return Result<int>.Failure([reversalEntryNumber]);

        var reversalReason = request.Reason ?? $"Reversal of {original.ClosingEntryNumber}";

        // القيد العكسي — نفس تاريخ القيد الأصلي ليبقى داخل نطاق فترته.
        var reversalJournal = new JournalEntry
        {
            EntryNumber = reversalEntryNumber,
            Ref = $"Reversal of {postedJournal.EntryNumber}",
            DocumentDate = postedJournal.DocumentDate,
            PostingDate = postedJournal.DocumentDate,
            EntryType = postedJournal.EntryType,
            EntryStatus = EntryStatus.Posted,
            JournalId = postedJournal.JournalId,
            PeriodId = postedJournal.PeriodId,
            FiscalYearId = postedJournal.FiscalYearId,
            Narration = $"عكس الإقفال: {reversalReason}",
            ReversalOfId = postedJournal.Id,
            ReversalReason = reversalReason,
            PostedAt = DateTimeOffset.UtcNow,
            IsSystemGenerated = true,
            SourceType = postedJournal.SourceType,
            SourceId = postedJournal.SourceId,
            SourceAttempt = postedJournal.SourceAttempt,
            SourceOperation = "Reverse"
        };

        context.JournalEntries.Add(reversalJournal);
        await context.SaveChangesAsync(cancellationToken);

        var sequence = 1;
        foreach (var line in originalLines)
        {
            context.JournalEntryLines.Add(new JournalEntryLine
            {
                JournalEntryId = reversalJournal.Id,
                Sequence = sequence++,
                AccountId = line.AccountId,
                Description = $"Reversal: {line.Description}",
                CurrencyId = line.CurrencyId,
                ExchangeRate = line.ExchangeRate,
                Debit = line.Credit, // Swap
                Credit = line.Debit, // Swap
                CostCenterId = line.CostCenterId
            });
        }

        // Generate reversal closing record number
        var entryNumber = await GenerateEntryNumber(cancellationToken);

        var reversalEntry = new YearEndClosingEntry
        {
            ClosingEntryNumber = entryNumber,
            FiscalYearId = original.FiscalYearId,
            ClosingDate = DateOnly.FromDateTime(DateTime.UtcNow),
            Description = reversalReason,
            Status = ClosingEntryStatus.Posted,
            IsReversal = true,
            ReversalOfId = original.Id,
            JournalEntryId = reversalJournal.Id,
            // السجلان يخرجان من قائمة "النشط" حتى يسمح توليد إقفال جديد للسنة
            // (حراسة GenerateYearEndClosing: سجل نشط واحد لكل سنة).
            IsActive = false
        };

        context.YearEndClosingEntries.Add(reversalEntry);

        original.Status = ClosingEntryStatus.Reversed;
        original.IsActive = false;

        await context.SaveChangesAsync(cancellationToken);

        return Result<int>.Success(reversalEntry.Id);
    }


    private async Task<string> GenerateEntryNumber(CancellationToken cancellationToken)
    {
        var year = DateTime.UtcNow.Year;
        var count = await context.YearEndClosingEntries
            .CountAsync(e => e.ClosingEntryNumber.StartsWith($"YEC-{year}"), cancellationToken);

        return $"YEC-{year}-{(count + 1):D4}";
    }
}
