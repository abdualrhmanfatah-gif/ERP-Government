using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Accounting.Reports.Common;
using ERP_Government.Domain.Accounting.Enums;
using Microsoft.EntityFrameworkCore;

namespace ERP_Government.Application.Reporting.TrialBalance.GetLedgerMovement;

internal static class LedgerMovementReader
{
    public static async Task<LedgerMovementDto> ReadAsync(
        IApplicationDbContext dbContext,
        int accountId,
        int fiscalYearId,
        int displayLevel,
        CancellationToken cancellationToken)
    {
        var accounts = await dbContext.Accounts
            .AsNoTracking()
            .ToListAsync(cancellationToken);
        var accountsById = accounts.ToDictionary(account => account.Id);
        var displayAccountById = AccountDisplayLevel.MapToDisplayAccounts(
            accounts.Select(account => new AccountDisplayNode(account.Id, account.ParentId)),
            displayLevel);
        var selectedAccountId = displayAccountById[accountId];
        var includedAccountIds = accounts
            .Where(account => IsInSubtree(account.Id, selectedAccountId, accountsById))
            .Select(account => account.Id)
            .ToHashSet();
        var account = accountsById[selectedAccountId];

        var fiscalYear = await dbContext.FiscalYears
            .AsNoTracking()
            .FirstAsync(fy => fy.Id == fiscalYearId, cancellationToken);

        var yearLines = await dbContext.JournalEntryLines
            .AsNoTracking()
            .Include(line => line.JournalEntry)
            .Where(line => includedAccountIds.Contains(line.AccountId)
                        && line.JournalEntry.FiscalYearId == fiscalYearId
                        && line.JournalEntry.EntryStatus == EntryStatus.Posted)
            .OrderBy(line => line.JournalEntry.DocumentDate)
            .ThenBy(line => line.JournalEntry.EntryNumber)
            .ToListAsync(cancellationToken);
        var lines = yearLines
            .Where(line => !FiscalYearBalanceResolver.IsYearOpeningJournal(line.JournalEntry))
            .ToList();

        var opening = await FiscalYearBalanceResolver.GetOpeningBalancesAsync(
            dbContext,
            fiscalYearId,
            fiscalYear.StartDate,
            cancellationToken);
        var runningBalance = opening.Balances
            .Where(balance => includedAccountIds.Contains(balance.Key))
            .Sum(balance => balance.Value);

        var entries = lines.Select(line =>
        {
            runningBalance += line.Debit - line.Credit;

            return new LedgerMovementLineDto
            {
                JournalEntryId = line.JournalEntryId,
                AccountCode = accountsById[displayAccountById[line.AccountId]].Code,
                AccountName = accountsById[displayAccountById[line.AccountId]].Name,
                EntryNumber = line.JournalEntry.EntryNumber,
                EntryDate = line.JournalEntry.DocumentDate,
                Description = line.Description ?? line.JournalEntry.Narration,
                Debit = line.Debit,
                Credit = line.Credit,
                RunningBalance = runningBalance
            };
        }).ToList();

        return new LedgerMovementDto
        {
            AccountId = accountId,
            AccountCode = account.Code,
            AccountName = account.Name,
            Entries = entries,
            Totals = new LedgerMovementTotalDto
            {
                TotalDebits = entries.Sum(entry => entry.Debit),
                TotalCredits = entries.Sum(entry => entry.Credit),
                FinalBalance = runningBalance
            }
        };
    }

    private static bool IsInSubtree(
        int accountId,
        int rootAccountId,
        IReadOnlyDictionary<int, Domain.Accounting.Entities.Account> accountsById)
    {
        var currentId = accountId;
        while (accountsById.TryGetValue(currentId, out var current))
        {
            if (currentId == rootAccountId)
            {
                return true;
            }

            if (current.ParentId is not int parentId)
            {
                return false;
            }

            currentId = parentId;
        }

        return false;
    }
}
