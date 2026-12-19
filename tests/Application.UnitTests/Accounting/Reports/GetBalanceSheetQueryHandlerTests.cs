using ERP_Government.Application.Accounting.Reports.BalanceSheet;
using ERP_Government.Application.Accounting.Reports.Common;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Domain.Accounting.Entities;
using ERP_Government.Domain.Accounting.Enums;
using ERP_Government.Domain.FinancialSettings.Entities;
using ERP_Government.Domain.Security.Entities;
using Moq;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.UnitTests.Accounting.Reports;

[TestFixture]
public class GetBalanceSheetQueryHandlerTests
{
    private Mock<IApplicationDbContext> _contextMock = null!;
    private Mock<IUser> _userMock = null!;
    private Mock<ReportAuditService> _auditMock = null!;
    private GetBalanceSheetQueryHandler _handler = null!;

    [SetUp]
    public void Setup()
    {
        _contextMock = new Mock<IApplicationDbContext>();
        _userMock = new Mock<IUser>();
        _userMock.Setup(u => u.Id).Returns(1);

        _contextMock.Setup(x => x.SecurityAuditLogs)
            .Returns(new List<SecurityAuditLog>().AsQueryable().BuildMockForAsync().Object);
        _contextMock.Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);
        _contextMock.Setup(x => x.Currencies)
            .Returns(new List<Currency>
            {
                new() { Id = 1, Code = "YER", Name = "Yemeni Rial", IsBase = true, IsActive = true }
            }.AsQueryable().BuildMockForAsync().Object);
        SetupFiscalPeriods([]);

        _auditMock = new Mock<ReportAuditService>(_contextMock.Object, _userMock.Object);
        _handler = new GetBalanceSheetQueryHandler(_contextMock.Object, _auditMock.Object);
    }

    [Test]
    public async Task Handle_ClassifiesBalanceSheetIntoDetailedSections()
    {
        var cashGroup = Group(18, "18", "Cash", AccountGroupType.Asset);
        var fixedAssetGroup = Group(11, "11", "Fixed Assets", AccountGroupType.Asset);
        var investmentGroup = Group(13, "13", "Investments", AccountGroupType.Asset);
        var payableGroup = Group(25, "25", "Payables", AccountGroupType.Liability);
        var accrualGroup = Group(27, "27", "Accruals", AccountGroupType.Liability);
        var equityGroup = Group(22, "22", "Equity", AccountGroupType.Equity);
        var revenueGroup = Group(41, "41", "Revenue", AccountGroupType.Revenue);
        var expenseGroup = Group(31, "31", "Expenses", AccountGroupType.Expense);

        SetupJournalEntryLines(
        [
            Line(18101, "18101", "Cash on hand", cashGroup, debit: 100m),
            Line(11001, "11001", "Building", fixedAssetGroup, debit: 250m),
            Line(13001, "13001", "Long investment", investmentGroup, debit: 300m),
            Line(25101, "25101", "Accounts payable", payableGroup, credit: 180m),
            Line(27201, "27201", "Accrued expenses", accrualGroup, credit: 20m),
            Line(22001, "22001", "Paid capital", equityGroup, credit: 400m),
            Line(41001, "41001", "Revenue", revenueGroup, credit: 90m),
            Line(31001, "31001", "Expense", expenseGroup, debit: 40m),
        ]);

        var result = await _handler.Handle(
            new GetBalanceSheetQuery { AsOfDate = "2026-12-31" },
            CancellationToken.None);

        result.CurrentAssets.Sections.Single(x => x.Title == "النقد وما في حكمه").Total.ShouldBe(100m);
        result.NonCurrentAssets.Sections.Single(x => x.Title == "الممتلكات والآلات والمعدات").Total.ShouldBe(250m);
        result.NonCurrentAssets.Sections.Single(x => x.Title == "الاستثمارات طويلة الأجل").Total.ShouldBe(300m);
        result.CurrentLiabilities.Sections.Single(x => x.Title == "الحسابات الدائنة / الذمم الدائنة").Total.ShouldBe(180m);
        result.CurrentLiabilities.Sections.Single(x => x.Title == "المصروفات المستحقة").Total.ShouldBe(20m);
        result.Equity.Sections.Single(x => x.Title == "صافي الدخل / الخسارة").Total.ShouldBe(50m);
        result.Assets.Total.ShouldBe(650m);
        result.LiabilitiesAndEquity.ShouldBe(650m);
        result.Balanced.ShouldBeTrue();
    }

    [Test]
    public async Task Handle_IncludesInactiveAccountsForHistoricalReports()
    {
        var cashGroup = Group(18, "18", "Cash", AccountGroupType.Asset);

        SetupJournalEntryLines(
        [
            Line(18101, "18101", "Inactive cash", cashGroup, debit: 75m, accountIsActive: false),
        ]);

        var result = await _handler.Handle(
            new GetBalanceSheetQuery { AsOfDate = "2026-12-31" },
            CancellationToken.None);

        result.Assets.Total.ShouldBe(75m);
        result.CurrentAssets.Sections.Single(x => x.Title == "النقد وما في حكمه").Total.ShouldBe(75m);
    }

    [Test]
    public async Task Handle_FiscalPeriodCapsAsOfDateToPeriodEnd()
    {
        var cashGroup = Group(18, "18", "Cash", AccountGroupType.Asset);
        SetupFiscalPeriods(
        [
            new()
            {
                Id = 10,
                FiscalYearId = 1,
                PeriodNumber = 1,
                Name = "January",
                StartDate = new DateOnly(2026, 1, 1),
                EndDate = new DateOnly(2026, 1, 31),
                IsActive = true
            }
        ]);

        SetupJournalEntryLines(
        [
            Line(18101, "18101", "January cash", cashGroup, debit: 75m, date: new DateOnly(2026, 1, 31)),
            Line(18101, "18101", "February cash", cashGroup, debit: 25m, date: new DateOnly(2026, 2, 1)),
        ]);

        var result = await _handler.Handle(
            new GetBalanceSheetQuery { AsOfDate = "2026-02-28", FiscalPeriodId = 10 },
            CancellationToken.None);

        result.AsOfDate.ShouldBe(new DateOnly(2026, 1, 31));
        result.Assets.Total.ShouldBe(75m);
    }

    [Test]
    public async Task Handle_DisplayLevelAggregatesEachChildIntoOneDisplayedAccount()
    {
        var fixedAssetGroup = Group(11, "11", "Fixed assets", AccountGroupType.Asset);
        var equityGroup = Group(21, "21", "Capital", AccountGroupType.Equity);
        var lines = new List<JournalEntryLine>
        {
            Line(1134, "1134", "Administrative equipment", fixedAssetGroup, debit: 100m),
            Line(2111, "2111", "Government contribution", equityGroup, credit: 100m),
        };
        var accounts = new List<Account>
        {
            AccountNode(1, "1", "Assets", fixedAssetGroup, parentId: null, isPostable: false),
            AccountNode(11, "11", "Fixed assets", fixedAssetGroup, parentId: 1, isPostable: false),
            AccountNode(113, "113", "Equipment", fixedAssetGroup, parentId: 11, isPostable: false),
            AccountNode(1134, "1134", "Administrative equipment", fixedAssetGroup, parentId: 113),
            AccountNode(2, "2", "Equity", equityGroup, parentId: null, isPostable: false),
            AccountNode(21, "21", "Capital", equityGroup, parentId: 2, isPostable: false),
            AccountNode(211, "211", "Paid capital", equityGroup, parentId: 21, isPostable: false),
            AccountNode(2111, "2111", "Government contribution", equityGroup, parentId: 211),
        };
        SetupJournalEntryLines(lines, accounts);

        var result = await _handler.Handle(
            new GetBalanceSheetQuery { AsOfDate = "2026-12-31", DisplayLevel = 3 },
            CancellationToken.None);

        result.Assets.Total.ShouldBe(100m);
        result.Assets.Sections.SelectMany(x => x.Lines).Single().AccountCode.ShouldBe("113");
        result.Assets.Sections.SelectMany(x => x.Lines).Single().Balance.ShouldBe(100m);
        result.LiabilitiesAndEquity.ShouldBe(100m);
        result.Balanced.ShouldBeTrue();
    }

    [Test]
    public void Validator_AllowsFutureAsOfDate()
    {
        var validator = new GetBalanceSheetQueryValidator();

        var result = validator.Validate(new GetBalanceSheetQuery
        {
            AsOfDate = DateOnly.FromDateTime(DateTime.Today.AddDays(1)).ToString("yyyy-MM-dd")
        });

        result.IsValid.ShouldBeTrue();
    }

    private void SetupJournalEntryLines(List<JournalEntryLine> lines, List<Account>? accounts = null)
    {
        _contextMock.Setup(x => x.JournalEntryLines)
            .Returns(lines.AsQueryable().BuildMockForAsync().Object);
        accounts ??= lines
            .Select(l => l.Account)
            .GroupBy(a => a.Id)
            .Select(g => g.First())
            .ToList();
        _contextMock.Setup(x => x.Accounts)
            .Returns(accounts.AsQueryable().BuildMockForAsync().Object);
    }

    private static Account AccountNode(
        int id,
        string code,
        string name,
        AccountGroup group,
        int? parentId,
        bool isPostable = true) =>
        new()
        {
            Id = id,
            Code = code,
            Name = name,
            AccountGroupId = group.Id,
            AccountGroup = group,
            ParentId = parentId,
            IsPostable = isPostable,
            IsActive = true,
        };

    private void SetupFiscalPeriods(List<FiscalPeriod> periods)
    {
        _contextMock.Setup(x => x.FiscalPeriods)
            .Returns(periods.AsQueryable().BuildMockForAsync().Object);
    }

    private static AccountGroup Group(int id, string code, string name, AccountGroupType type) =>
        new()
        {
            Id = id,
            Code = code,
            Name = name,
            Type = type,
            IsActive = true
        };

    private static JournalEntryLine Line(
        int accountId,
        string accountCode,
        string accountName,
        AccountGroup group,
        decimal debit = 0,
        decimal credit = 0,
        DateOnly? date = null,
        bool accountIsActive = true,
        bool accountIsPostable = true) =>
        new()
        {
            AccountId = accountId,
            Account = new Account
            {
                Id = accountId,
                Code = accountCode,
                Name = accountName,
                AccountGroupId = group.Id,
                AccountGroup = group,
                IsActive = accountIsActive,
                IsPostable = accountIsPostable
            },
            CurrencyId = 1,
            ExchangeRate = 1,
            Debit = debit,
            Credit = credit,
            JournalEntry = new JournalEntry
            {
                EntryStatus = EntryStatus.Posted,
                DocumentDate = date ?? new DateOnly(2026, 6, 30),
                PeriodId = 1,
                FiscalYearId = 1,
            }
        };
    [Test]
    public async Task Handle_NetIncome_IncludesPostedExpenseOnNonPostableParent_WithoutDoubleCounting()
    {
        // Real case: 3632 (non-postable parent expense) has a posted line 4,293,000;
        // 36322 (postable child expense) has 12,837,500. Both are direct posted lines and must
        // be counted once. The parent must not be double-counted via roll-up.
        var assetGroup = Group(18, "18", "Cash", AccountGroupType.Asset);
        var equityGroup = Group(21, "21", "Capital", AccountGroupType.Equity);
        var revenueGroup = Group(41, "41", "Revenue", AccountGroupType.Revenue);
        var expenseGroup = Group(36, "36", "Expenses", AccountGroupType.Expense);

        var lines = new List<JournalEntryLine>
        {
            // Opening/balancing: cash 11,000 / capital 11,000
            Line(18101, "18101", "Cash", assetGroup, debit: 11_000m),
            Line(21101, "21101", "Capital", equityGroup, credit: 11_000m),
            // Revenue 6,000
            Line(41001, "41001", "Revenue", revenueGroup, credit: 6_000m),
            Line(18101, "18101", "Cash", assetGroup, debit: 6_000m),
            // Expense posted to NON-POSTABLE parent 3632 (the bug case) = 4,293
            Line(3632, "3632", "Parent expense (non-postable)", expenseGroup, debit: 4_293m, accountIsPostable: false),
            Line(18101, "18101", "Cash", assetGroup, credit: 4_293m),
            // Expense posted to postable child 36322 = 1,000
            Line(36322, "36322", "Child expense", expenseGroup, debit: 1_000m),
            Line(18101, "18101", "Cash", assetGroup, credit: 1_000m),
        };
        // Fix account group on the 36xx lines (Group helper sets AccountGroup by arg; we need type Expense)
        // lines already use expenseGroup - ok.
        SetupJournalEntryLines(lines);

        var result = await _handler.Handle(
            new GetBalanceSheetQuery { AsOfDate = "2026-12-31" },
            CancellationToken.None);

        // Net income = 6,000 - (4,293 + 1,000) = 707
        var net = result.Equity.Sections.Single(x => x.Title == "صافي الدخل / الخسارة").Total;
        net.ShouldBe(707m);

        // Assets = 11,000 + 6,000 - 4,293 - 1,000 = 11,707
        result.Assets.Total.ShouldBe(11_707m);
        result.LiabilitiesAndEquity.ShouldBe(result.Assets.Total);
        result.Balanced.ShouldBeTrue();
    }

    [Test]
    public async Task Handle_NetIncome_MatchesIncomeStatement_ForSamePostedLines()
    {
        var cashGroup = Group(18, "18", "Cash", AccountGroupType.Asset);
        var equityGroup = Group(21, "21", "Capital", AccountGroupType.Equity);
        var revenueGroup = Group(41, "41", "Revenue", AccountGroupType.Revenue);
        var expenseGroup = Group(36, "36", "Expenses", AccountGroupType.Expense);

        var lines = new List<JournalEntryLine>
        {
            Line(18101, "18101", "Cash", cashGroup, debit: 5_000m),
            Line(21101, "21101", "Capital", equityGroup, credit: 5_000m),
            Line(41001, "41001", "Revenue", revenueGroup, credit: 1_500m),
            Line(18101, "18101", "Cash", cashGroup, debit: 1_500m),
            Line(3632, "3632", "Non-postable expense", expenseGroup, debit: 300m, accountIsPostable: false),
            Line(18101, "18101", "Cash", cashGroup, credit: 300m),
            Line(31001, "31001", "Salaries", Group(31, "31", "Salaries", AccountGroupType.Expense), debit: 200m),
            Line(18101, "18101", "Cash", cashGroup, credit: 200m),
        };
        SetupJournalEntryLines(lines);

        var bs = await _handler.Handle(
            new GetBalanceSheetQuery { AsOfDate = "2026-12-31" },
            CancellationToken.None);

        var incomeHandler = new ERP_Government.Application.Accounting.Reports.IncomeStatement.GetIncomeStatementQueryHandler(
            _contextMock.Object, _auditMock.Object);
        var income = await incomeHandler.Handle(
            new ERP_Government.Application.Accounting.Reports.IncomeStatement.GetIncomeStatementQuery
            {
                StartDate = "2026-01-01",
                EndDate = "2026-12-31",
                DisplayLevel = 3
            },
            CancellationToken.None);

        var bsNet = bs.Equity.Sections.Single(x => x.Title == "صافي الدخل / الخسارة").Total;
        bsNet.ShouldBe(income.NetIncome);
        bs.Balanced.ShouldBeTrue();
        // 1500 - (300 + 200) = 1000
        bsNet.ShouldBe(1000m);
    }
}
