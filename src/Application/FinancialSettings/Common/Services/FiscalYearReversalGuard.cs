using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Domain.Accounting.Enums;
using Microsoft.EntityFrameworkCore;

namespace ERP_Government.Application.FinancialSettings.Common.Services;

internal static class FiscalYearReversalGuard
{
    public static async Task<bool> HasUnreversedPostedEntriesAsync(
        IApplicationDbContext context,
        IReadOnlyCollection<int> fiscalYearIds,
        IReadOnlyCollection<int> excludedJournalEntryIds,
        CancellationToken cancellationToken)
    {
        if (fiscalYearIds.Count == 0)
        {
            return false;
        }

        var fiscalYearEntries = await context.JournalEntries
            .AsNoTracking()
            .Where(entry => fiscalYearIds.Contains(entry.FiscalYearId))
            .Select(entry => new { entry.Id, entry.FiscalYearId, entry.EntryStatus, entry.ReversalOfId })
            .ToListAsync(cancellationToken);
        var entriesById = fiscalYearEntries.ToDictionary(entry => entry.Id);
        var postedEntries = fiscalYearEntries
            .Where(entry => entry.EntryStatus == EntryStatus.Posted)
            .ToList();
        var reversalTargets = postedEntries
            .Where(entry => entry.ReversalOfId.HasValue)
            .Select(entry => entry.ReversalOfId!.Value)
            .ToHashSet();
        var excluded = excludedJournalEntryIds.ToHashSet();
        var fiscalYearIdSet = fiscalYearIds.ToHashSet();

        return postedEntries.Any(entry =>
            !excluded.Contains(entry.Id)
            && (entry.ReversalOfId is int reversalOfId
                ? !entriesById.TryGetValue(reversalOfId, out var reversedEntry)
                  || !fiscalYearIdSet.Contains(reversedEntry.FiscalYearId)
                : !reversalTargets.Contains(entry.Id)));
    }
}
