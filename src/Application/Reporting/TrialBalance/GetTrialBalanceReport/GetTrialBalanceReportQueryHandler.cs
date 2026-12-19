using ERP_Government.Application.Accounting.Reports.Common;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Domain.Accounting.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace ERP_Government.Application.Reporting.TrialBalance.GetTrialBalanceReport;

public class GetTrialBalanceReportQueryHandler(IApplicationDbContext dbContext)
    : IRequestHandler<GetTrialBalanceReportQuery, TrialBalanceReportDto>
{
    public async Task<TrialBalanceReportDto> Handle(
        GetTrialBalanceReportQuery request,
        CancellationToken cancellationToken)
    {
        var fiscalYear = await dbContext.FiscalYears
            .AsNoTracking()
            .FirstAsync(fy => fy.Id == request.FiscalYearId, cancellationToken);

        var yearStartDate = fiscalYear.StartDate;
        var yearEndDate = fiscalYear.EndDate;

        DateOnly periodEndDate = yearEndDate;
        string? periodName = null;

        if (request.FiscalPeriodId.HasValue)
        {
            var period = await dbContext.FiscalPeriods
                .AsNoTracking()
                .FirstAsync(p => p.Id == request.FiscalPeriodId.Value, cancellationToken);
            periodEndDate = period.EndDate;
            periodName = period.Name;
        }

        var query = dbContext.JournalEntryLines
            .AsNoTracking()
            .Include(l => l.JournalEntry)
            .Include(l => l.Account)
                .ThenInclude(a => a.AccountGroup)
            .Where(l => l.JournalEntry.FiscalYearId == request.FiscalYearId
                     && l.JournalEntry.EntryStatus == EntryStatus.Posted);

        var allLines = await query.ToListAsync(cancellationToken);

        var accounts = await dbContext.Accounts
            .AsNoTracking()
            .Include(account => account.AccountGroup)
            .ToListAsync(cancellationToken);
        var accountsById = accounts.ToDictionary(account => account.Id);
        var opening = await FiscalYearBalanceResolver.GetOpeningBalancesAsync(
            dbContext,
            request.FiscalYearId,
            yearStartDate,
            cancellationToken);
        var periodLines = allLines
            .Where(line => line.JournalEntry.DocumentDate <= periodEndDate
                        && !FiscalYearBalanceResolver.IsYearOpeningJournal(line.JournalEntry))
            .ToList();
        var accountIds = periodLines.Select(line => line.AccountId)
            .Concat(opening.Balances.Keys)
            .Distinct()
            .ToHashSet();
        var lineData = accounts
            .Where(account => accountIds.Contains(account.Id))
            .Select(account =>
            {
                var accountMovements = periodLines.Where(line => line.AccountId == account.Id);
                opening.Balances.TryGetValue(account.Id, out var openingBalance);
                var debitTotal = accountMovements.Sum(line => line.Debit);
                var creditTotal = accountMovements.Sum(line => line.Credit);
                var openingDebit = Math.Max(openingBalance, 0m);
                var openingCredit = Math.Max(-openingBalance, 0m);

                return new TrialBalanceLineDto
                {
                    AccountId = account.Id,
                    AccountCode = account.Code,
                    AccountName = account.Name,
                    AccountType = account.AccountGroup.Type.ToString(),
                    OpeningBalance = openingBalance,
                    OpeningDebit = openingDebit,
                    OpeningCredit = openingCredit,
                    DebitTotal = debitTotal,
                    CreditTotal = creditTotal,
                    ClosingBalance = openingBalance + debitTotal - creditTotal
                };
            })
            .OrderBy(line => line.AccountCode)
            .ToList();

        var displayAccountById = AccountDisplayLevel.MapToDisplayAccounts(
            accounts.Select(account => new AccountDisplayNode(account.Id, account.ParentId)),
            AccountDisplayLevel.Normalize(request.DisplayLevel));
        lineData = lineData
            .GroupBy(line => displayAccountById[line.AccountId])
            .Select(group => new TrialBalanceLineDto
            {
                AccountId = group.Key,
                AccountCode = accountsById[group.Key].Code,
                AccountName = accountsById[group.Key].Name,
                AccountType = accountsById[group.Key].AccountGroup.Type.ToString(),
                OpeningBalance = group.Sum(line => line.OpeningBalance),
                OpeningDebit = group.Sum(line => line.OpeningDebit),
                OpeningCredit = group.Sum(line => line.OpeningCredit),
                DebitTotal = group.Sum(line => line.DebitTotal),
                CreditTotal = group.Sum(line => line.CreditTotal),
                ClosingBalance = group.Sum(line => line.ClosingBalance),
            })
            .OrderBy(line => line.AccountCode)
            .ToList();

        var totalDebits = lineData.Sum(l => l.DebitTotal);
        var totalCredits = lineData.Sum(l => l.CreditTotal);

        // Reconciliation check
        if (totalDebits != totalCredits)
        {
            throw new InvalidOperationException(
                $"Trial balance reconciliation failed: Total Debits ({totalDebits}) ≠ Total Credits ({totalCredits}).");
        }

        return new TrialBalanceReportDto
        {
            FiscalYearId = request.FiscalYearId,
            FiscalYearName = fiscalYear.Name,
            FiscalPeriodId = request.FiscalPeriodId,
            FiscalPeriodName = periodName,
            Lines = lineData,
            Totals = new TrialBalanceTotalDto
            {
                TotalDebits = totalDebits,
                TotalCredits = totalCredits,
                TotalOpeningBalance = lineData.Sum(l => l.OpeningBalance),
                TotalClosingBalance = lineData.Sum(l => l.ClosingBalance)
            }
        };
    }
}
