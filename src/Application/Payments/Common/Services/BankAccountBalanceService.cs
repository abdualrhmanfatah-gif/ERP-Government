using ERP_Government.Domain.Accounting.Enums;

namespace ERP_Government.Application.Payments.Common.Services;

/// <summary>Live balances of one bank account, computed from JournalEntryLines.</summary>
public sealed record BankAccountBalances(decimal Opening, decimal Current);

public interface IBankAccountBalanceService
{
    /// <summary>
    /// Opening = entered opening balance + posted Opening-entry movements on the GL account.
    /// Current = entered opening balance + all posted movements (Debit − Credit) on the GL account.
    /// DEP-026: balances are never stored; they are computed at query time.
    /// </summary>
    Task<Dictionary<int, BankAccountBalances>> GetBalancesAsync(
        IReadOnlyCollection<int> bankAccountIds,
        CancellationToken cancellationToken);
}

public sealed class BankAccountBalanceService(IApplicationDbContext context)
    : IBankAccountBalanceService
{
    public async Task<Dictionary<int, BankAccountBalances>> GetBalancesAsync(
        IReadOnlyCollection<int> bankAccountIds,
        CancellationToken cancellationToken)
    {
        if (bankAccountIds.Count == 0)
            return [];

        return await context.BankAccounts
            .AsNoTracking()
            .Where(a => bankAccountIds.Contains(a.Id))
            .Select(a => new
            {
                a.Id,
                Opening = (a.OpeningBalance ?? 0m) + (context.JournalEntryLines
                    .Where(l => a.GlAccountId.HasValue
                             && l.AccountId == a.GlAccountId.Value
                             && l.JournalEntry.EntryStatus == EntryStatus.Posted
                             && l.JournalEntry.EntryType == MoveEntryType.Opening)
                    .Sum(l => (decimal?)(l.Debit - l.Credit)) ?? 0m),
                Current = (a.OpeningBalance ?? 0m) + (context.JournalEntryLines
                    .Where(l => a.GlAccountId.HasValue
                             && l.AccountId == a.GlAccountId.Value
                             && l.JournalEntry.EntryStatus == EntryStatus.Posted)
                    .Sum(l => (decimal?)(l.Debit - l.Credit)) ?? 0m)
            })
            .ToDictionaryAsync(
                x => x.Id,
                x => new BankAccountBalances(x.Opening, x.Current),
                cancellationToken);
    }
}
