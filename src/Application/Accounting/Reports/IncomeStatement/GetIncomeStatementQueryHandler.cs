using ERP_Government.Application.Accounting.Reports.Common;
using ERP_Government.Domain.Accounting.Enums;
using Microsoft.EntityFrameworkCore;

namespace ERP_Government.Application.Accounting.Reports.IncomeStatement;

public class GetIncomeStatementQueryHandler(
    IApplicationDbContext context,
    ReportAuditService auditService) : IRequestHandler<GetIncomeStatementQuery, IncomeStatementDto>
{
    public async Task<IncomeStatementDto> Handle(
        GetIncomeStatementQuery request,
        CancellationToken cancellationToken)
    {
        try
        {
            var startDate = ReportDateParser.TryParse(request.StartDate, out var s) ? s : DateOnly.FromDateTime(DateTime.Today.AddMonths(-1));
            var endDate = ReportDateParser.TryParse(request.EndDate, out var e) ? e : DateOnly.FromDateTime(DateTime.Today);

            var revenueLines = await context.JournalEntryLines
                .Include(ml => ml.JournalEntry)
                .Include(ml => ml.Account)
                    .ThenInclude(a => a.AccountGroup)
                .Where(ml => ml.JournalEntry.EntryStatus == EntryStatus.Posted
                          && ml.Account.AccountGroup.Type == AccountGroupType.Revenue
                          && ml.JournalEntry.DocumentDate >= startDate
                          && ml.JournalEntry.DocumentDate <= endDate)
                .ToListAsync(cancellationToken);

            var expenseLines = await context.JournalEntryLines
                .Include(ml => ml.JournalEntry)
                .Include(ml => ml.Account)
                    .ThenInclude(a => a.AccountGroup)
                .Where(ml => ml.JournalEntry.EntryStatus == EntryStatus.Posted
                          && ml.Account.AccountGroup.Type == AccountGroupType.Expense
                          && ml.JournalEntry.DocumentDate >= startDate
                          && ml.JournalEntry.DocumentDate <= endDate)
                .ToListAsync(cancellationToken);

            var accounts = await context.Accounts
                .Include(account => account.AccountGroup)
                .ToListAsync(cancellationToken);
            var accountsById = accounts.ToDictionary(account => account.Id);
            var displayAccountById = AccountDisplayLevel.MapToDisplayAccounts(
                accounts.Select(account => new AccountDisplayNode(account.Id, account.ParentId)),
            AccountDisplayLevel.Normalize(request.DisplayLevel));

            var revenue = BuildGroup(revenueLines, AccountGroupType.Revenue, displayAccountById, accountsById);
            var expenses = BuildGroup(expenseLines, AccountGroupType.Expense, displayAccountById, accountsById);

            var result = new IncomeStatementDto
            {
                StartDate = startDate,
                EndDate = endDate,
                Currency = "YER",
                Revenue = revenue,
                Expenses = expenses,
                NetIncome = revenue.Total - expenses.Total,
                GeneratedAt = DateTimeOffset.UtcNow,
            };

            await auditService.LogAsync("IncomeStatement", request, "Screen", true, cancellationToken: cancellationToken);
            return result;
        }
        catch (Exception ex)
        {
            await auditService.LogAsync("IncomeStatement", request, "Screen", false, ex.Message, cancellationToken);
            throw;
        }
    }

    private static IncomeStatementGroup BuildGroup(
        List<Domain.Accounting.Entities.JournalEntryLine> lines,
        AccountGroupType groupType,
        IReadOnlyDictionary<int, int> displayAccountById,
        IReadOnlyDictionary<int, Domain.Accounting.Entities.Account> accountsById)
    {
        var sections = lines
            .GroupBy(line => displayAccountById[line.AccountId])
            .Select(group => new
            {
                Account = accountsById[group.Key],
                Debit = group.Sum(line => line.Debit),
                Credit = group.Sum(line => line.Credit),
            })
            .GroupBy(account => account.Account.AccountGroup)
            .OrderBy(g => g.Key.Code)
            .Select(g => new ReportSection
            {
                Title = g.Key.Name,
                TitleEn = g.Key.Name,
                Lines = g.OrderBy(account => account.Account.Code).Select(account => new ReportLine
                {
                    AccountCode = account.Account.Code,
                    AccountName = account.Account.Name,
                    Debit = account.Debit,
                    Credit = account.Credit,
                    Balance = groupType == AccountGroupType.Revenue
                        ? account.Credit - account.Debit
                        : account.Debit - account.Credit,
                }).ToList(),
                Total = g.Sum(account => groupType == AccountGroupType.Revenue
                    ? account.Credit - account.Debit
                    : account.Debit - account.Credit),
            })
            .ToList();

        return new IncomeStatementGroup
        {
            Sections = sections,
            Total = sections.Sum(s => s.Total),
        };
    }
}
