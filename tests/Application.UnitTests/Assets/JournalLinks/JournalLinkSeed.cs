using ERP_Government.Domain.Accounting.Entities;
using ERP_Government.Domain.Accounting.Enums;
using ERP_Government.Domain.FinancialSettings.Entities;
using ERP_Government.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ERP_Government.Application.UnitTests.Assets.JournalLinks;

/// <summary>
/// Builds the posted entry an allocation draws on: the entry, its line, and the frozen
/// base amount of that line as it is written when the entry posts (FR-094, FR-096).
/// </summary>
internal static class JournalLinkSeed
{
    private static int _entrySequence;

    public static async Task<JournalEntryLine> PostedLineAsync(
        ApplicationDbContext context,
        int accountId,
        decimal debit,
        decimal credit,
        decimal availableBaseAmount,
        int? currencyId = null,
        decimal exchangeRate = 1m,
        DateOnly? documentDate = null)
    {
        var period = await context.FiscalPeriods.AsNoTracking().FirstAsync();
        var baseCurrencyId = await context.Currencies
            .AsNoTracking()
            .Where(c => c.IsBase && c.IsActive)
            .Select(c => c.Id)
            .FirstAsync();
        var lineCurrencyId = currencyId ?? baseCurrencyId;
        var entryDate = documentDate ?? new DateOnly(2026, 1, 15);

        var entry = new JournalEntry
        {
            EntryNumber = $"JE-ALLOC-{Interlocked.Increment(ref _entrySequence):D6}",
            DocumentDate = entryDate,
            PeriodId = period.Id,
            FiscalYearId = period.FiscalYearId,
            EntryStatus = EntryStatus.Posted,
            IsSystemGenerated = true,
            PostingSnapshot = new PostingSnapshot
            {
                BaseCurrencyId = baseCurrencyId,
                EffectiveDate = entryDate
            },
            Lines = [new JournalEntryLine
            {
                Sequence = 1,
                AccountId = accountId,
                CurrencyId = lineCurrencyId,
                ExchangeRate = exchangeRate,
                Debit = debit,
                Credit = credit
            }]
        };

        context.JournalEntries.Add(entry);
        await context.SaveChangesAsync(CancellationToken.None);

        var line = entry.Lines.Single();

        // The snapshot names the line only once its id exists, the way posting does.
        entry.PostingSnapshot!.Lines.Add(new PostingSnapshotLine
        {
            JournalEntryLineId = line.Id,
            CurrencyId = lineCurrencyId,
            OriginalAmount = debit + credit,
            BaseCurrencyId = baseCurrencyId,
            ExchangeRate = exchangeRate,
            ExchangeRateDate = entryDate,
            BaseAmount = availableBaseAmount
        });
        await context.SaveChangesAsync(CancellationToken.None);

        return line;
    }
}
