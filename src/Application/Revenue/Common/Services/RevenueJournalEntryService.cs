using ERP_Government.Application.FinancialSettings.Common.Services;
using ERP_Government.Domain.Accounting.Entities;
using ERP_Government.Domain.Accounting.Enums;
using ERP_Government.Domain.FinancialSettings.Enums;
using Microsoft.EntityFrameworkCore;

namespace ERP_Government.Application.Revenue.Common.Services;

public class RevenueJournalEntryService(
    IApplicationDbContext context,
    IDocumentSequenceService sequenceService)
{
    public async Task<JournalEntry> CreateSystemJournalEntryAsync(
        string narration,
        List<(int AccountId, decimal Debit, decimal Credit, string? Description)> lines,
        CancellationToken cancellationToken,
        string? sourceType = null,
        int? sourceId = null,
        int sourceAttempt = 1,
        string? sourceOperation = null)
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        var period = await context.FiscalPeriods
            .Where(p => p.IsActive && p.StartDate <= today && p.EndDate >= today)
            .FirstOrDefaultAsync(cancellationToken)
            ?? await context.FiscalPeriods.FirstOrDefaultAsync(cancellationToken)
            ?? throw new InvalidOperationException("No active fiscal period found for today.");

        // Fiscal guards — same gates the manual posting path enforces
        // (PostJournalEntryCommand / CreateSystemJournalEntryCommand).
        if (period.IsLockedForPosting)
            throw new InvalidOperationException("Fiscal period is locked for posting.");

        var fiscalYear = await context.FiscalYears.FindAsync(new object[] { period.FiscalYearId }, cancellationToken)
            ?? throw new InvalidOperationException("Fiscal year not found for the active period.");

        if (fiscalYear.Status != FiscalYearStatus.Open)
            throw new InvalidOperationException("Fiscal year is not Open.");

        if (today < period.StartDate || today > period.EndDate)
            throw new InvalidOperationException("Document date must be within the fiscal period range.");

        // Idempotency at the financial-effect boundary (DEP-029): a redelivered
        // source event reuses the entry its tuple already identifies instead of
        // creating a second one. The unique filtered index on
        // (SourceType, SourceId, SourceAttempt, SourceOperation) backs this lookup.
        if (sourceType is not null && sourceId is not null && sourceOperation is not null)
        {
            var existing = await context.JournalEntries
                .FirstOrDefaultAsync(e =>
                    e.SourceType == sourceType
                    && e.SourceId == sourceId
                    && e.SourceAttempt == sourceAttempt
                    && e.SourceOperation == sourceOperation,
                    cancellationToken);

            if (existing is not null)
                return existing;
        }

        // Balance enforcement: a system entry must never post imbalanced.
        var totalDebit = lines.Sum(l => l.Debit);
        var totalCredit = lines.Sum(l => l.Credit);
        if (totalDebit != totalCredit)
            throw new InvalidOperationException(
                $"Imbalanced system entry: total Debit ({totalDebit}) != total Credit ({totalCredit}).");

        var entryNumber = await sequenceService.GenerateNextNumberAsync("JournalEntry", cancellationToken);

        var entry = new JournalEntry
        {
            EntryNumber = entryNumber,
            DocumentDate = today,
            PostingDate = today,
            EntryStatus = EntryStatus.Posted,
            EntryType = MoveEntryType.SystemGenerated,
            PeriodId = period.Id,
            FiscalYearId = period.FiscalYearId,
            IsSystemGenerated = true,
            Narration = narration,
            Created = DateTimeOffset.UtcNow,
            CreatedBy = "System",
            SourceType = sourceType,
            SourceId = sourceId,
            SourceAttempt = sourceAttempt,
            SourceOperation = sourceOperation
        };

        context.JournalEntries.Add(entry);
        await context.SaveChangesAsync(cancellationToken);

        int seq = 1;
        foreach (var l in lines)
        {
            context.JournalEntryLines.Add(new JournalEntryLine
            {
                JournalEntryId = entry.Id,
                Sequence = seq++,
                AccountId = l.AccountId,
                Debit = l.Debit,
                Credit = l.Credit,
                Description = l.Description,
                CurrencyId = 1,
                ExchangeRate = 1
            });
        }

        await context.SaveChangesAsync(cancellationToken);
        return entry;
    }

    public async Task<int> GetOrCreateSystemAccountAsync(string code, string nameAr, NormalBalanceType balanceType, CancellationToken cancellationToken)
    {
        var account = await context.Accounts
            .FirstOrDefaultAsync(a => a.Code == code, cancellationToken);

        if (account is not null)
            return account.Id;

        var defaultGroup = await context.AccountGroups.FirstOrDefaultAsync(cancellationToken);
        int groupId = defaultGroup?.Id ?? 1;

        account = new Account
        {
            Code = code,
            Name = nameAr,
            AccountGroupId = groupId,
            NormalBalance = balanceType,
            IsPostable = true,
            IsActive = true,
            Created = DateTimeOffset.UtcNow,
            CreatedBy = "System"
        };

        context.Accounts.Add(account);
        await context.SaveChangesAsync(cancellationToken);
        return account.Id;
    }
}
