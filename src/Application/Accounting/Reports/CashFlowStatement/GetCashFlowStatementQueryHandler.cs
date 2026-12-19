using ERP_Government.Application.Accounting.Reports.Common;
using ERP_Government.Domain.Accounting.Enums;
using Microsoft.EntityFrameworkCore;

namespace ERP_Government.Application.Accounting.Reports.CashFlowStatement;

public class GetCashFlowStatementQueryHandler(
    IApplicationDbContext context,
    ReportAuditService auditService) : IRequestHandler<GetCashFlowStatementQuery, CashFlowStatementDto>
{
    public async Task<CashFlowStatementDto> Handle(
        GetCashFlowStatementQuery request,
        CancellationToken cancellationToken)
    {
        try
        {
            var startDate = ReportDateParser.TryParse(request.StartDate, out var s) ? s : DateOnly.FromDateTime(DateTime.Today.AddMonths(-1));
            var endDate = ReportDateParser.TryParse(request.EndDate, out var e) ? e : DateOnly.FromDateTime(DateTime.Today);

            // Get all posted JournalEntryLines in period with account groups
            var journalEntryLines = await context.JournalEntryLines
                .Include(ml => ml.JournalEntry)
                .Include(ml => ml.Account)
                    .ThenInclude(a => a.AccountGroup)
                .Where(ml => ml.JournalEntry.EntryStatus == EntryStatus.Posted
                          && ml.JournalEntry.DocumentDate >= startDate
                          && ml.JournalEntry.DocumentDate <= endDate)
                .ToListAsync(cancellationToken);
            journalEntryLines = journalEntryLines
                .Where(line => !FiscalYearBalanceResolver.IsYearOpeningJournal(line.JournalEntry))
                .ToList();

            var accounts = await context.Accounts
                .Include(account => account.AccountGroup)
                .ToListAsync(cancellationToken);
            var accountsById = accounts.ToDictionary(account => account.Id);
            var displayAccountById = AccountDisplayLevel.MapToDisplayAccounts(
                accounts.Select(account => new AccountDisplayNode(account.Id, account.ParentId)),
                AccountDisplayLevel.Normalize(request.DisplayLevel));

            // Cash accounts are the postable cashbox and current-bank leaves in chart group 18.
            // Time deposits and uncleared checks require an explicit cash-equivalent policy.
            var cashAccounts = accounts
                .Where(account => account.IsActive
                               && account.IsPostable
                               && (account.Code.StartsWith("181", StringComparison.Ordinal)
                                   || account.Code.StartsWith("1821", StringComparison.Ordinal)
                                   || account.Code.StartsWith("1822", StringComparison.Ordinal)))
                .ToList();
            var cashAccountIds = cashAccounts.Select(account => account.Id).ToHashSet();

            // Opening Cash: normalized cash account balances as of startDate - 1 day.
            var openingDate = startDate.AddDays(-1);
            var openingBalances = await FiscalYearBalanceResolver.GetBalancesAsOfAsync(
                context,
                openingDate,
                cancellationToken);
            var openingCash = openingBalances
                .Where(balance => cashAccountIds.Contains(balance.Key))
                .Sum(balance => balance.Value);

            // Classify by account group type (cash accounts excluded — they are the statement's subject)
            var operating = BuildSection("الأنشطة التشغيلية", "Operating Activities",
                journalEntryLines, cashAccountIds, CashFlowSectionType.Operating, displayAccountById, accountsById);
            var investing = BuildSection("أنشطة الاستثمار", "Investing Activities",
                journalEntryLines, cashAccountIds, CashFlowSectionType.Investing, displayAccountById, accountsById);
            var financing = BuildSection("أنشطة التمويل", "Financing Activities",
                journalEntryLines, cashAccountIds, CashFlowSectionType.Financing, displayAccountById, accountsById);

            var netChange = operating.Total + investing.Total + financing.Total;
            var closingCash = openingCash + netChange;

            // Reconcile
            var endingBalances = await FiscalYearBalanceResolver.GetBalancesAsOfAsync(
                context,
                endDate,
                cancellationToken);
            var glCashBalance = endingBalances
                .Where(balance => cashAccountIds.Contains(balance.Key))
                .Sum(balance => balance.Value);

            var reconciled = Math.Abs(closingCash - glCashBalance) <= 0.0001m;

            var result = new CashFlowStatementDto
            {
                StartDate = startDate,
                EndDate = endDate,
                Currency = "YER",
                Operating = operating,
                Investing = investing,
                Financing = financing,
                NetChange = netChange,
                OpeningCash = openingCash,
                ClosingCash = closingCash,
                Reconciled = reconciled,
                GeneratedAt = DateTimeOffset.UtcNow,
            };

            await auditService.LogAsync("CashFlowStatement", request, "Screen", true, cancellationToken: cancellationToken);
            return result;
        }
        catch (Exception ex)
        {
            await auditService.LogAsync("CashFlowStatement", request, "Screen", false, ex.Message, cancellationToken);
            throw;
        }
    }

    private static CashFlowSection BuildSection(
        string titleAr,
        string title,
        List<Domain.Accounting.Entities.JournalEntryLine> journalEntryLines,
        IReadOnlySet<int> cashAccountIds,
        CashFlowSectionType sectionType,
        IReadOnlyDictionary<int, int> displayAccountById,
        IReadOnlyDictionary<int, Domain.Accounting.Entities.Account> accountsById)
    {
        IReadOnlyList<AccountGroupType> sectionTypes = sectionType switch
        {
            CashFlowSectionType.Operating => [AccountGroupType.Revenue, AccountGroupType.Expense],
            CashFlowSectionType.Investing => [AccountGroupType.Asset],
            CashFlowSectionType.Financing => [AccountGroupType.Equity, AccountGroupType.Liability],
            _ => [],
        };

        var sectionLines = journalEntryLines
            .Where(ml => !cashAccountIds.Contains(ml.AccountId)
                      && !ml.Account.IsReconcilable
                      && sectionTypes.Contains(ml.Account.AccountGroup.Type))
            .ToList();

        var items = sectionLines
            .GroupBy(line => displayAccountById[line.AccountId])
            .Select(group => new CashFlowLineItem
            {
                AccountCode = accountsById[group.Key].Code,
                AccountName = accountsById[group.Key].Name,
                Description = accountsById[group.Key].Name,
                Amount = group.Sum(line => line.Credit - line.Debit),
            })
            .OrderBy(item => item.AccountCode)
            .ToList();

        return new CashFlowSection
        {
            Title = title,
            TitleAr = titleAr,
            Items = items,
            Total = items.Sum(i => i.Amount),
        };
    }
}
