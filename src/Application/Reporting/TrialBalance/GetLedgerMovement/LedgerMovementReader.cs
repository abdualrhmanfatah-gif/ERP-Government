using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Domain.Accounting.Enums;
using Microsoft.EntityFrameworkCore;

namespace ERP_Government.Application.Reporting.TrialBalance.GetLedgerMovement;

internal static class LedgerMovementReader
{
    public static async Task<LedgerMovementDto> ReadAsync(
        IApplicationDbContext dbContext,
        int accountId,
        int fiscalYearId,
        CancellationToken cancellationToken)
    {
        var account = await dbContext.Accounts
            .AsNoTracking()
            .FirstAsync(a => a.Id == accountId, cancellationToken);

        var fiscalYear = await dbContext.FiscalYears
            .AsNoTracking()
            .FirstAsync(fy => fy.Id == fiscalYearId, cancellationToken);

        var lines = await dbContext.JournalEntryLines
            .AsNoTracking()
            .Include(line => line.JournalEntry)
            .Where(line => line.AccountId == accountId
                        && line.JournalEntry.FiscalYearId == fiscalYearId
                        && line.JournalEntry.EntryStatus == EntryStatus.Posted)
            .OrderBy(line => line.JournalEntry.DocumentDate)
            .ThenBy(line => line.JournalEntry.EntryNumber)
            .ToListAsync(cancellationToken);

        var runningBalance = await dbContext.JournalEntryLines
            .AsNoTracking()
            .Where(line => line.AccountId == accountId
                        && line.JournalEntry.EntryStatus == EntryStatus.Posted
                        && line.JournalEntry.DocumentDate < fiscalYear.StartDate)
            .SumAsync(line => line.Debit - line.Credit, cancellationToken);

        var entries = lines.Select(line =>
        {
            runningBalance += line.Debit - line.Credit;

            return new LedgerMovementLineDto
            {
                JournalEntryId = line.JournalEntryId,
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
}
