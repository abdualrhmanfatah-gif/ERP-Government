using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Domain.Accounting.Entities;
using ERP_Government.Domain.Accounting.Enums;
using Microsoft.EntityFrameworkCore;

namespace ERP_Government.Application.Accounting.Reports.Common;

internal static class FiscalYearBalanceResolver
{
    public static async Task<OpeningBalanceSnapshot> GetOpeningBalancesAsync(
        IApplicationDbContext context,
        int fiscalYearId,
        DateOnly fiscalYearStartDate,
        CancellationToken cancellationToken)
    {
        var activeOpeningId = await GetActiveOfficialOpeningIdAsync(context, fiscalYearId, cancellationToken);
        if (activeOpeningId is int openingId)
        {
            var openingBalances = await context.JournalEntryLines
                .AsNoTracking()
                .Where(line => line.JournalEntryId == openingId
                            && line.JournalEntry.EntryStatus == EntryStatus.Posted)
                .GroupBy(line => line.AccountId)
                .Select(group => new
                {
                    AccountId = group.Key,
                    Balance = group.Sum(line => line.Debit - line.Credit)
                })
                .ToDictionaryAsync(row => row.AccountId, row => row.Balance, cancellationToken);

            return new OpeningBalanceSnapshot(true, openingBalances);
        }

        var historicalBalances = await GetBalancesAsOfAsync(
            context,
            fiscalYearStartDate.AddDays(-1),
            cancellationToken);
        return new OpeningBalanceSnapshot(false, historicalBalances);
    }

    public static async Task<IReadOnlyDictionary<int, decimal>> GetBalancesAsOfAsync(
        IApplicationDbContext context,
        DateOnly asOfDate,
        CancellationToken cancellationToken)
    {
        var openingEntries = await context.JournalEntryLines
            .AsNoTracking()
            .Where(line => line.JournalEntry.EntryStatus == EntryStatus.Posted
                        && line.JournalEntry.DocumentDate <= asOfDate
                        && line.JournalEntry.EntryType == MoveEntryType.Opening
                        && line.JournalEntry.SourceType == "YearOpening"
                        && line.JournalEntry.SourceId == line.JournalEntry.FiscalYearId
                        && line.JournalEntry.SourceOperation == "Create")
            .Select(line => new OfficialOpeningReference(
                line.JournalEntry.Id,
                line.JournalEntry.FiscalYearId,
                line.JournalEntry.DocumentDate))
            .ToListAsync(cancellationToken);
        openingEntries = openingEntries.DistinctBy(opening => opening.Id).ToList();

        var reversedOpeningIds = await context.JournalEntryLines
            .AsNoTracking()
            .Where(line => line.JournalEntry.EntryStatus == EntryStatus.Posted
                        && line.JournalEntry.SourceType == "YearOpening"
                        && line.JournalEntry.SourceOperation == "Reverse"
                        && line.JournalEntry.ReversalOfId.HasValue)
            .Select(line => line.JournalEntry.ReversalOfId!.Value)
            .ToListAsync(cancellationToken);
        var reversedOpeningIdSet = reversedOpeningIds.ToHashSet();

        var activeOpenings = openingEntries
            .Where(opening => !reversedOpeningIdSet.Contains(opening.Id)
                           && opening.DocumentDate <= asOfDate)
            .GroupBy(opening => opening.FiscalYearId)
            .ToList();

        var duplicateOpenings = activeOpenings.FirstOrDefault(group => group.Count() > 1);
        if (duplicateOpenings is not null)
        {
            throw new InvalidOperationException(
                $"Fiscal year {duplicateOpenings.Key} has multiple active official opening entries.");
        }

        var latestOpening = activeOpenings
            .Select(group => group.Single())
            .OrderByDescending(opening => opening.DocumentDate)
            .ThenByDescending(opening => opening.FiscalYearId)
            .FirstOrDefault();

        var balances = new Dictionary<int, decimal>();
        if (latestOpening is null)
        {
            await AddGroupedBalancesAsync(
                context,
                balances,
                asOfDate,
                null,
                excludeOpeningEntries: false,
                cancellationToken);
            return balances;
        }

        var checkpointBalances = await context.JournalEntryLines
            .AsNoTracking()
            .Where(line => line.JournalEntryId == latestOpening.Id
                        && line.JournalEntry.EntryStatus == EntryStatus.Posted)
            .GroupBy(line => line.AccountId)
            .Select(group => new
            {
                AccountId = group.Key,
                Balance = group.Sum(line => line.Debit - line.Credit)
            })
            .ToListAsync(cancellationToken);
        foreach (var row in checkpointBalances)
        {
            balances[row.AccountId] = row.Balance;
        }

        await AddGroupedBalancesAsync(
            context,
            balances,
            asOfDate,
            latestOpening.DocumentDate,
            excludeOpeningEntries: true,
            cancellationToken);

        return balances;
    }

    public static async Task<int?> GetActiveOfficialOpeningIdAsync(
        IApplicationDbContext context,
        int fiscalYearId,
        CancellationToken cancellationToken)
    {
        var openingIds = await context.JournalEntryLines
            .AsNoTracking()
            .Where(line => line.JournalEntry.FiscalYearId == fiscalYearId
                        && line.JournalEntry.EntryStatus == EntryStatus.Posted
                        && line.JournalEntry.EntryType == MoveEntryType.Opening
                        && line.JournalEntry.SourceType == "YearOpening"
                        && line.JournalEntry.SourceId == fiscalYearId
                        && line.JournalEntry.SourceOperation == "Create")
            .Select(line => line.JournalEntry.Id)
            .ToListAsync(cancellationToken);
        openingIds = openingIds.Distinct().ToList();

        var reversedIds = await context.JournalEntryLines
            .AsNoTracking()
            .Where(line => line.JournalEntry.EntryStatus == EntryStatus.Posted
                        && line.JournalEntry.SourceType == "YearOpening"
                        && line.JournalEntry.SourceOperation == "Reverse"
                        && line.JournalEntry.ReversalOfId.HasValue
                        && openingIds.Contains(line.JournalEntry.ReversalOfId.Value))
            .Select(line => line.JournalEntry.ReversalOfId!.Value)
            .ToListAsync(cancellationToken);

        var activeIds = openingIds.Except(reversedIds).ToList();
        if (activeIds.Count > 1)
        {
            throw new InvalidOperationException(
                $"Fiscal year {fiscalYearId} has multiple active official opening entries.");
        }

        return activeIds.Count == 0 ? null : activeIds[0];
    }

    public static bool IsYearOpeningJournal(JournalEntry entry) =>
        entry.EntryType == MoveEntryType.Opening
        && entry.SourceType == "YearOpening"
        && entry.SourceId == entry.FiscalYearId
        && entry.SourceOperation is "Create" or "Reverse";

    private static async Task AddGroupedBalancesAsync(
        IApplicationDbContext context,
        IDictionary<int, decimal> balances,
        DateOnly asOfDate,
        DateOnly? fromDate,
        bool excludeOpeningEntries,
        CancellationToken cancellationToken)
    {
        var query = context.JournalEntryLines
            .AsNoTracking()
            .Where(line => line.JournalEntry.EntryStatus == EntryStatus.Posted
                        && line.JournalEntry.DocumentDate <= asOfDate);

        if (fromDate.HasValue)
        {
            query = query.Where(line => line.JournalEntry.DocumentDate >= fromDate.Value);
        }

        if (excludeOpeningEntries)
        {
            query = query.Where(line => line.JournalEntry.SourceType != "YearOpening"
                                     || line.JournalEntry.SourceId != line.JournalEntry.FiscalYearId
                                     || (line.JournalEntry.SourceOperation != "Create"
                                         && line.JournalEntry.SourceOperation != "Reverse"));
        }

        var rows = await query
            .GroupBy(line => line.AccountId)
            .Select(group => new
            {
                AccountId = group.Key,
                Balance = group.Sum(line => line.Debit - line.Credit)
            })
            .ToListAsync(cancellationToken);

        foreach (var row in rows)
        {
            balances.TryGetValue(row.AccountId, out var existingBalance);
            balances[row.AccountId] = existingBalance + row.Balance;
        }
    }

    internal sealed record OpeningBalanceSnapshot(
        bool HasOfficialOpening,
        IReadOnlyDictionary<int, decimal> Balances);

    private sealed record OfficialOpeningReference(
        int Id,
        int FiscalYearId,
        DateOnly DocumentDate);
}
