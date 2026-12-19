using ERP_Government.Application.Accounting.Reports.Common;
using ERP_Government.Domain.Accounting.Enums;
using Microsoft.EntityFrameworkCore;

namespace ERP_Government.Application.Accounting.Reports.GeneralLedger;

public class GetGeneralLedgerQueryHandler(
    IApplicationDbContext context,
    ReportAuditService auditService) : IRequestHandler<GetGeneralLedgerQuery, GeneralLedgerDto>
{
    public async Task<GeneralLedgerDto> Handle(
        GetGeneralLedgerQuery request,
        CancellationToken cancellationToken)
    {
        try
        {
            var startDate = ReportDateParser.TryParse(request.StartDate, out var s) ? s : (DateOnly?)null;
            var endDate = ReportDateParser.TryParse(request.EndDate, out var e) ? e : (DateOnly?)null;

            // If FiscalPeriodId is provided, resolve its date range
            if (request.FiscalPeriodId.HasValue && (!startDate.HasValue || !endDate.HasValue))
            {
                var period = await context.FiscalPeriods
                    .FirstOrDefaultAsync(p => p.Id == request.FiscalPeriodId.Value, cancellationToken);
                if (period != null)
                {
                    startDate ??= period.StartDate;
                    endDate ??= period.EndDate;
                }
            }

            var query = context.JournalEntryLines
                .Include(ml => ml.JournalEntry)
                .Include(ml => ml.Account)
                .Where(ml => ml.JournalEntry.EntryStatus == EntryStatus.Posted);

            if (request.AccountId.HasValue)
                query = query.Where(ml => ml.AccountId == request.AccountId.Value);

            if (!string.IsNullOrEmpty(request.AccountCode))
                query = query.Where(ml => ml.Account.Code == request.AccountCode);

            if (startDate.HasValue)
                query = query.Where(ml => ml.JournalEntry.DocumentDate >= startDate.Value);

            if (endDate.HasValue)
                query = query.Where(ml => ml.JournalEntry.DocumentDate <= endDate.Value);

            var page = request.Page ?? 1;
            var pageSize = request.PageSize ?? 500;

            var allLines = await query
                .OrderBy(ml => ml.JournalEntry.DocumentDate)
                .ThenBy(ml => ml.JournalEntry.EntryNumber)
                .ThenBy(ml => ml.Sequence)
                .ToListAsync(cancellationToken);
            var movementLines = allLines
                .Where(line => !FiscalYearBalanceResolver.IsYearOpeningJournal(line.JournalEntry))
                .ToList();

            var accounts = await context.Accounts
                .ToListAsync(cancellationToken);
            var accountsById = accounts.ToDictionary(account => account.Id);
            var displayAccountById = AccountDisplayLevel.MapToDisplayAccounts(
                accounts.Select(account => new AccountDisplayNode(account.Id, account.ParentId)),
                AccountDisplayLevel.Normalize(request.DisplayLevel));

            var runningBalances = new Dictionary<int, decimal>();
            var reportLines = new List<GeneralLedgerLine>(movementLines.Count + accounts.Count);
            if (startDate.HasValue)
            {
                var openingBalances = await FiscalYearBalanceResolver.GetBalancesAsOfAsync(
                    context,
                    startDate.Value.AddDays(-1),
                    cancellationToken);
                var openingByDisplayAccount = new Dictionary<int, decimal>();
                foreach (var (accountId, balance) in openingBalances)
                {
                    if (request.AccountId.HasValue && accountId != request.AccountId.Value)
                    {
                        continue;
                    }

                    if (!string.IsNullOrEmpty(request.AccountCode)
                        && accountsById[accountId].Code != request.AccountCode)
                    {
                        continue;
                    }

                    var displayAccountId = displayAccountById[accountId];
                    openingByDisplayAccount.TryGetValue(displayAccountId, out var existingBalance);
                    openingByDisplayAccount[displayAccountId] = existingBalance + balance;
                }

                foreach (var (displayAccountId, balance) in openingByDisplayAccount)
                {
                    if (balance == 0m)
                    {
                        continue;
                    }

                    runningBalances[displayAccountId] = balance;
                    var displayAccount = accountsById[displayAccountId];
                    reportLines.Add(new GeneralLedgerLine
                    {
                        DocumentDate = startDate.Value.AddDays(-1),
                        EntryNumber = OpeningBalanceEntryNumber,
                        Narration = "الرصيد السابق للفترة",
                        AccountCode = displayAccount.Code,
                        AccountName = displayAccount.Name,
                        Debit = Math.Max(balance, 0m),
                        Credit = Math.Max(-balance, 0m),
                        RunningBalance = balance,
                    });
                }
            }

            foreach (var line in movementLines)
            {
                var displayAccountId = displayAccountById[line.AccountId];
                runningBalances.TryGetValue(displayAccountId, out var runningBalance);
                runningBalance += line.Debit - line.Credit;
                runningBalances[displayAccountId] = runningBalance;
                var displayAccount = accountsById[displayAccountId];
                reportLines.Add(new GeneralLedgerLine
                {
                    DocumentDate = line.JournalEntry.DocumentDate,
                    EntryNumber = line.JournalEntry.EntryNumber,
                    Reference = line.JournalEntry.Ref ?? string.Empty,
                    Narration = line.JournalEntry.Narration ?? string.Empty,
                    AccountCode = displayAccount.Code,
                    AccountName = displayAccount.Name,
                    Debit = line.Debit,
                    Credit = line.Credit,
                    RunningBalance = runningBalance,
                });
            }

            var totalCount = reportLines.Count;

            // Apply pagination
            var pagedLines = reportLines
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToList();

            var result = new GeneralLedgerDto
            {
                Currency = "YER",
                TotalLines = totalCount,
                Page = page,
                PageSize = pageSize,
                Lines = pagedLines,
                Totals = new GeneralLedgerTotals
                {
                    Debit = pagedLines
                        .Where(line => line.EntryNumber != OpeningBalanceEntryNumber)
                        .Sum(line => line.Debit),
                    Credit = pagedLines
                        .Where(line => line.EntryNumber != OpeningBalanceEntryNumber)
                        .Sum(line => line.Credit),
                },
                GeneratedAt = DateTimeOffset.UtcNow,
            };

            await auditService.LogAsync("GeneralLedger", request, "Screen", true, cancellationToken: cancellationToken);
            return result;
        }
        catch (Exception ex)
        {
            await auditService.LogAsync("GeneralLedger", request, "Screen", false, ex.Message, cancellationToken);
            throw;
        }
    }

    private const string OpeningBalanceEntryNumber = "OPENING BALANCE";
}
