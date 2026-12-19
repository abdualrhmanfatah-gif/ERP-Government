using ERP_Government.Application.Accounting.Reports.Common;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Accounting.Enums;
using Microsoft.EntityFrameworkCore;

namespace ERP_Government.Application.Accounting.Reports.TrialBalance;

[Authorize(Policy = PermissionCodes.ViewTrialBalance)]
public class GetTrialBalanceQuery : IRequest<TrialBalanceDto>
{
    public int FiscalYearId { get; init; }

    public int FiscalPeriodId { get; init; }

    public int? DisplayLevel { get; init; }
}

public class GetTrialBalanceQueryHandler(
    IApplicationDbContext context,
    ReportAuditService auditService) : IRequestHandler<GetTrialBalanceQuery, TrialBalanceDto>
{
    public async Task<TrialBalanceDto> Handle(
        GetTrialBalanceQuery request,
        CancellationToken cancellationToken)
    {
        try
        {
            // Live aggregation from posted JournalEntryLines (DEP-026 — AccountBalances removed)
            var lines = await context.JournalEntryLines
                .Include(x => x.JournalEntry)
                .Include(x => x.Account)
                    .ThenInclude(a => a.AccountGroup)
                .Where(x => x.JournalEntry.EntryStatus == EntryStatus.Posted
                         && x.JournalEntry.FiscalYearId == request.FiscalYearId
                         && x.JournalEntry.PeriodId == request.FiscalPeriodId)
                .ToListAsync(cancellationToken);
            lines = lines
                .Where(line => !FiscalYearBalanceResolver.IsYearOpeningJournal(line.JournalEntry))
                .ToList();

            var fiscalYearName = await context.FiscalYears
                .Where(f => f.Id == request.FiscalYearId)
                .Select(f => f.Name)
                .FirstOrDefaultAsync(cancellationToken) ?? string.Empty;
            var periodName = await context.FiscalPeriods
                .Where(p => p.Id == request.FiscalPeriodId)
                .Select(p => p.Name)
                .FirstOrDefaultAsync(cancellationToken) ?? string.Empty;

            var perAccount = lines
                .GroupBy(x => x.Account)
                .ToList();

            var accounts = await context.Accounts
                .Include(account => account.AccountGroup)
                .ToListAsync(cancellationToken);
            var accountsById = accounts.ToDictionary(account => account.Id);
            var displayAccountById = AccountDisplayLevel.MapToDisplayAccounts(
                accounts.Select(account => new AccountDisplayNode(account.Id, account.ParentId)),
                AccountDisplayLevel.Normalize(request.DisplayLevel));

            var accountTotals = perAccount
                .GroupBy(group => displayAccountById[group.Key.Id])
                .Select(group => new
                {
                    Account = accountsById[group.Key],
                    Debit = group.Sum(account => account.Sum(line => line.Debit)),
                    Credit = group.Sum(account => account.Sum(line => line.Credit)),
                })
                .ToList();

            var currencyCode = "YER";

            var sections = accountTotals
                .GroupBy(x => x.Account.AccountGroup)
                .OrderBy(g => g.Key.Code)
                .Select(g => new ReportSection
                {
                    Title = g.Key.Name,
                    TitleEn = g.Key.Name,
                    Lines = g.OrderBy(x => x.Account.Code).Select(x => new ReportLine
                    {
                        AccountCode = x.Account.Code,
                        AccountName = x.Account.Name,
                        Debit = x.Debit,
                        Credit = x.Credit,
                        Balance = x.Debit - x.Credit,
                    }).ToList(),
                    Total = g.Sum(x => x.Debit - x.Credit),
                })
                .ToList();

            var totalDebit = accountTotals.Sum(x => x.Debit);
            var totalCredit = accountTotals.Sum(x => x.Credit);

            var result = new TrialBalanceDto
            {
                FiscalYearId = request.FiscalYearId,
                FiscalYearName = fiscalYearName,
                FiscalPeriodId = request.FiscalPeriodId,
                PeriodName = periodName,
                Sections = sections,
                TotalDebit = totalDebit,
                TotalCredit = totalCredit,
                IsBalanced = totalDebit == totalCredit,
                Currency = currencyCode,
                GeneratedAt = DateTimeOffset.UtcNow,
            };

            await auditService.LogAsync("TrialBalance", request, "Screen", true, cancellationToken: cancellationToken);
            return result;
        }
        catch (Exception ex)
        {
            await auditService.LogAsync("TrialBalance", request, "Screen", false, ex.Message, cancellationToken);
            throw;
        }
    }
}

public class GetTrialBalanceQueryValidator : AbstractValidator<GetTrialBalanceQuery>
{
    public GetTrialBalanceQueryValidator()
    {
        RuleFor(x => x.FiscalYearId)
            .GreaterThan(0)
            .WithMessage("Invalid fiscal year ID.");

        RuleFor(x => x.FiscalPeriodId)
            .GreaterThan(0)
            .WithMessage("Invalid fiscal period ID.");
    }
}
