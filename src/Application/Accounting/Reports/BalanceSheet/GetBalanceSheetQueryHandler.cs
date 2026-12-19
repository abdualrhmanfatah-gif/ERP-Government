using ERP_Government.Application.Accounting.Reports.Common;
using ERP_Government.Domain.Accounting.Enums;
using Microsoft.EntityFrameworkCore;

namespace ERP_Government.Application.Accounting.Reports.BalanceSheet;

public class GetBalanceSheetQueryHandler(
    IApplicationDbContext context,
    ReportAuditService auditService) : IRequestHandler<GetBalanceSheetQuery, BalanceSheetDto>
{
    public async Task<BalanceSheetDto> Handle(
        GetBalanceSheetQuery request,
        CancellationToken cancellationToken)
    {
        try
        {
            var asOfDate = ReportDateParser.TryParse(request.AsOfDate, out var parsed)
                ? parsed
                : DateOnly.FromDateTime(DateTime.Today);

            if (request.FiscalPeriodId is int fiscalPeriodId)
            {
                var periodEndDate = await context.FiscalPeriods
                    .Where(x => x.Id == fiscalPeriodId)
                    .Select(x => (DateOnly?)x.EndDate)
                    .FirstOrDefaultAsync(cancellationToken);

                if (periodEndDate.HasValue && asOfDate > periodEndDate.Value)
                {
                    asOfDate = periodEndDate.Value;
                }
            }

            var currency = await context.Currencies
                .Where(x => x.IsBase && x.IsActive)
                .Select(x => x.Code)
                .FirstOrDefaultAsync(cancellationToken) ?? "YER";

            var resolvedBalances = await FiscalYearBalanceResolver.GetBalancesAsOfAsync(
                context,
                asOfDate,
                cancellationToken);

            var accountRows = await context.Accounts
                .Select(x => new BalanceSheetAccount
                {
                    AccountId = x.Id,
                    ParentId = x.ParentId,
                    IsPostable = x.IsPostable,
                    AccountCode = x.Code,
                    AccountName = x.Name,
                    AccountGroupParentCode = x.AccountGroup.Parent != null ? x.AccountGroup.Parent.Code : x.AccountGroup.Code,
                    AccountGroupParentName = x.AccountGroup.Parent != null ? x.AccountGroup.Parent.Name : x.AccountGroup.Name,
                    AccountGroupType = x.AccountGroup.Type,
                })
                .ToListAsync(cancellationToken);

            var directBalances = accountRows.ToDictionary(
                x => x.AccountId,
                x => resolvedBalances.TryGetValue(x.AccountId, out var balance)
                    ? (Debit: Math.Max(balance, 0m), Credit: Math.Max(-balance, 0m))
                    : (Debit: 0m, Credit: 0m));
            var displayAccountById = AccountDisplayLevel.MapToDisplayAccounts(
                accountRows.Select(account => new AccountDisplayNode(account.AccountId, account.ParentId)),
                AccountDisplayLevel.Normalize(request.DisplayLevel));

            // Aggregate each direct posted balance into exactly one display account. A rolled-up
            // parent and a deeper leaf must never both be selected, otherwise the same balance is
            // counted twice when the requested display level intersects an uneven account tree.
            var balances = accountRows
                .GroupBy(account => displayAccountById[account.AccountId])
                .Select(group =>
                {
                    var displayAccount = group.First(account => account.AccountId == group.Key);
                    var debit = group.Sum(account => directBalances[account.AccountId].Debit);
                    var credit = group.Sum(account => directBalances[account.AccountId].Credit);

                    return new BalanceSheetRow
                    {
                        AccountId = displayAccount.AccountId,
                        AccountCode = displayAccount.AccountCode,
                        AccountName = displayAccount.AccountName,
                        AccountGroupParentCode = displayAccount.AccountGroupParentCode,
                        AccountGroupParentName = displayAccount.AccountGroupParentName,
                        AccountGroupType = displayAccount.AccountGroupType,
                        IsPostable = displayAccount.IsPostable,
                        Debit = debit,
                        Credit = credit,
                    };
                })
                .Where(account => account.Debit != 0 || account.Credit != 0)
                .ToList();

            // Presentation classification is deliberately independent from the account-group
            // type: the chart stores accumulated depreciation under group 23 (equity), while
            // the statement presents it as a contra asset. Likewise, provisions under 23 are
            // liabilities in the statement.
            var assets = BuildGroup(balances, IsAssetPresentation);
            var currentAssets = BuildGroup(balances, row =>
                IsAssetPresentation(row) && IsCurrentAssetGroup(row.AccountGroupParentCode));
            var nonCurrentAssets = BuildGroup(balances, row =>
                IsAssetPresentation(row) && !IsCurrentAssetGroup(row.AccountGroupParentCode));
            var fixedAssets = BuildGroup(balances, row =>
                IsAssetPresentation(row)
                && (row.AccountGroupParentCode == "11" || IsContraAsset(row)));

            var liabilities = BuildGroup(balances, IsLiabilityPresentation);
            var currentLiabilities = BuildGroup(balances, row =>
                IsLiabilityPresentation(row) && row.AccountGroupParentCode != "24");
            var nonCurrentLiabilities = BuildGroup(balances, row =>
                IsLiabilityPresentation(row) && row.AccountGroupParentCode == "24");
            var equityBase = BuildGroup(balances, IsEquityPresentation);

            // Net income is computed from direct posted-line balances (once per line), by account type.
            // Not from rolled-up/display rows (would double-count parent+child). Not filtered by
            // IsPostable so a posted line on a non-postable account is still reflected; preventing
            // such postings is enforced separately (see validation gap noted in diagnosis).
            var netIncome = accountRows
                .Where(x => x.AccountGroupType == AccountGroupType.Revenue)
                .Sum(x =>
                {
                    var b = directBalances[x.AccountId];
                    return b.Credit - b.Debit;
                })
                - accountRows
                .Where(x => x.AccountGroupType == AccountGroupType.Expense)
                .Sum(x =>
                {
                    var b = directBalances[x.AccountId];
                    return b.Debit - b.Credit;
                });

            var equitySections = new List<ReportSection>(equityBase.Sections);
            if (netIncome != 0)
            {
                equitySections.Add(new ReportSection
                {
                    Title = "صافي الدخل / الخسارة",
                    TitleEn = "Net Income / Loss",
                    Lines =
                    [
                        new ReportLine
                        {
                            AccountCode = "NI",
                            AccountName = "صافي الدخل",
                            Balance = netIncome,
                        }
                    ],
                    Total = netIncome,
                });
            }

            var totalEquity = equityBase.Total + netIncome;
            var liabilitiesAndEquity = liabilities.Total + totalEquity;

            var result = new BalanceSheetDto
            {
                AsOfDate = asOfDate,
                Currency = currency,
                Assets = assets,
                FixedAssets = fixedAssets,
                CurrentAssets = currentAssets,
                NonCurrentAssets = nonCurrentAssets,
                Liabilities = liabilities,
                CurrentLiabilities = currentLiabilities,
                NonCurrentLiabilities = nonCurrentLiabilities,
                Equity = new BalanceSheetGroup
                {
                    Sections = equitySections,
                    Total = totalEquity,
                },
                LiabilitiesAndEquity = liabilitiesAndEquity,
                Balanced = assets.Total == liabilitiesAndEquity,
                GeneratedAt = DateTimeOffset.UtcNow,
            };

            await auditService.LogAsync("BalanceSheet", request, "Screen", true, cancellationToken: cancellationToken);
            return result;
        }
        catch (Exception ex)
        {
            await auditService.LogAsync("BalanceSheet", request, "Screen", false, ex.Message, cancellationToken);
            throw;
        }
    }

    private static BalanceSheetGroup BuildGroup(
        IReadOnlyCollection<BalanceSheetRow> rows,
        Func<BalanceSheetRow, bool> include)
    {
        var sections = rows
            .Where(include)
            .GroupBy(x => new { AccountGroupCode = x.AccountGroupParentCode, AccountGroupName = x.AccountGroupParentName })
            .OrderBy(g => g.Key.AccountGroupCode)
            .Select(g => new ReportSection
            {
                Title = g.Key.AccountGroupName,
                TitleEn = g.Key.AccountGroupName,
                Lines = g
                    .Where(x => BalanceFor(x) != 0)
                    .OrderBy(x => x.AccountCode.Length)
                    .ThenBy(x => x.AccountCode, StringComparer.Ordinal)
                    .Select(ToReportLine)
                    .ToList(),
                Total = g.Sum(BalanceFor),
            })
            .ToList();

        return new BalanceSheetGroup
        {
            Sections = sections,
            Total = sections.Sum(s => s.Total),
        };
    }

    private static ReportLine ToReportLine(BalanceSheetRow row) =>
        new()
        {
            AccountCode = row.AccountCode,
            AccountName = row.AccountName,
            Debit = row.Debit,
            Credit = row.Credit,
            Balance = BalanceFor(row),
        };

    private static decimal BalanceFor(BalanceSheetRow row) =>
        IsContraAsset(row)
            ? row.Debit - row.Credit
            : row.AccountGroupType == AccountGroupType.Asset
            ? row.Debit - row.Credit
            : row.Credit - row.Debit;

    private static bool IsContraAsset(BalanceSheetRow row) =>
        row.AccountCode.StartsWith("231", StringComparison.Ordinal);

    private static bool IsAssetPresentation(BalanceSheetRow row) =>
        row.AccountGroupType == AccountGroupType.Asset || IsContraAsset(row);

    private static bool IsLiabilityPresentation(BalanceSheetRow row) =>
        row.AccountGroupType == AccountGroupType.Liability
        || (row.AccountCode.StartsWith("23", StringComparison.Ordinal) && !IsContraAsset(row));

    private static bool IsEquityPresentation(BalanceSheetRow row) =>
        row.AccountGroupType == AccountGroupType.Equity
        && !row.AccountCode.StartsWith("23", StringComparison.Ordinal);

    private static bool IsCurrentAssetGroup(string accountGroupCode) =>
        accountGroupCode is "14" or "15" or "16" or "17" or "18";

    private sealed class BalanceSheetRow
    {
        public int AccountId { get; init; }
        public string AccountCode { get; init; } = string.Empty;
        public string AccountName { get; init; } = string.Empty;
        public string AccountGroupParentCode { get; init; } = string.Empty;
        public string AccountGroupParentName { get; init; } = string.Empty;
        public AccountGroupType AccountGroupType { get; init; }
        public bool IsPostable { get; init; }
        public decimal Debit { get; init; }
        public decimal Credit { get; init; }
    }

    private sealed class BalanceSheetAccount
    {
        public int AccountId { get; init; }
        public int? ParentId { get; init; }
        public bool IsPostable { get; init; }
        public string AccountCode { get; init; } = string.Empty;
        public string AccountName { get; init; } = string.Empty;
        public string AccountGroupParentCode { get; init; } = string.Empty;
        public string AccountGroupParentName { get; init; } = string.Empty;
        public AccountGroupType AccountGroupType { get; init; }
    }
}
