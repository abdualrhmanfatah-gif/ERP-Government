using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Reporting.TrialBalance.GetTrialBalanceReport;
using ERP_Government.Application.UnitTests.Accounting;
using ERP_Government.Domain.Accounting.Entities;
using ERP_Government.Domain.Accounting.Enums;
using ERP_Government.Domain.FinancialSettings.Entities;
using Moq;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.UnitTests.Reporting.TrialBalanceReport;

[TestFixture]
public class GetTrialBalanceReportQueryHandlerTests
{
    private Mock<IApplicationDbContext> _contextMock = null!;
    private GetTrialBalanceReportQueryHandler _handler = null!;

    private static readonly FiscalYear Fy2025 = new()
    {
        Id = 1,
        YearNumber = 2025,
        Name = "2025",
        StartDate = new DateOnly(2025, 1, 1),
        EndDate = new DateOnly(2025, 12, 31)
    };

    [SetUp]
    public void Setup()
    {
        _contextMock = new Mock<IApplicationDbContext>();
        _contextMock.Setup(x => x.FiscalYears)
            .Returns(new List<FiscalYear> { Fy2025 }.AsQueryable().BuildMockForAsync().Object);
        _contextMock.Setup(x => x.FiscalPeriods)
            .Returns(new List<FiscalPeriod>().AsQueryable().BuildMockForAsync().Object);
        _handler = new GetTrialBalanceReportQueryHandler(_contextMock.Object);
    }

    [Test]
    public async Task Handle_OpeningEntry_IsCountedOnce_AndExcludedFromMovementColumns()
    {
        // Synthetic opening (bank Dr 1,000 / capital Cr 1,000)
        // + activity (bank Dr 100 / revenue Cr 100). Opening must NOT be double-counted.
        var cash = Account(1, "18211", "Bank", AccountGroupType.Asset);
        var capital = Account(2, "2111", "Capital", AccountGroupType.Equity);
        var revenue = Account(3, "41421", "Revenue", AccountGroupType.Revenue);

        SetupLines(
        [
            Line(1, cash, 1000m, 0m, MoveEntryType.Opening, new DateOnly(2025, 1, 1)),
            Line(1, capital, 0m, 1000m, MoveEntryType.Opening, new DateOnly(2025, 1, 1)),
            Line(2, cash, 100m, 0m, MoveEntryType.Standard, new DateOnly(2025, 6, 15)),
            Line(2, revenue, 0m, 100m, MoveEntryType.Standard, new DateOnly(2025, 6, 15)),
        ]);

        var result = await _handler.Handle(new GetTrialBalanceReportQuery { FiscalYearId = 1 }, CancellationToken.None);

        var bank = result.Lines.Single(l => l.AccountCode == "18211");
        bank.OpeningDebit.ShouldBe(1000m);
        bank.OpeningCredit.ShouldBe(0m);
        bank.OpeningBalance.ShouldBe(1000m);
        bank.DebitTotal.ShouldBe(100m);      // movement only — opening excluded
        bank.CreditTotal.ShouldBe(0m);
        bank.ClosingBalance.ShouldBe(1100m);
        bank.ClosingBalance.ShouldBe(bank.OpeningBalance + bank.DebitTotal - bank.CreditTotal);

        var cap = result.Lines.Single(l => l.AccountCode == "2111");
        cap.OpeningDebit.ShouldBe(0m);
        cap.OpeningCredit.ShouldBe(1000m);
        cap.OpeningBalance.ShouldBe(-1000m);
        cap.DebitTotal.ShouldBe(0m);
        cap.CreditTotal.ShouldBe(0m);        // no movement
        cap.ClosingBalance.ShouldBe(-1000m);

        // totals reflect movement only (balanced)
        result.Totals.TotalDebits.ShouldBe(100m);
        result.Totals.TotalCredits.ShouldBe(100m);
    }

    [Test]
    public async Task Handle_MovementColumns_ExcludeOpening_EvenWhenDateInRange()
    {
        var cash = Account(1, "18211", "Bank", AccountGroupType.Asset);
        var capital = Account(2, "2111", "Capital", AccountGroupType.Equity);

        SetupLines(
        [
            Line(1, cash, 500m, 0m, MoveEntryType.Opening, new DateOnly(2025, 1, 1)),
            Line(1, capital, 0m, 500m, MoveEntryType.Opening, new DateOnly(2025, 1, 1)),
        ]);

        var result = await _handler.Handle(new GetTrialBalanceReportQuery { FiscalYearId = 1 }, CancellationToken.None);

        var bank = result.Lines.Single(l => l.AccountCode == "18211");
        bank.OpeningBalance.ShouldBe(500m);
        bank.DebitTotal.ShouldBe(0m);   // opening must NOT leak into movement
        bank.CreditTotal.ShouldBe(0m);
        bank.ClosingBalance.ShouldBe(500m); // not 1000
    }

    [Test]
    public async Task Handle_ClosingEqualsOpeningPlusMovementMinusMovement_ForEachLine()
    {
        var cash = Account(1, "18211", "Bank", AccountGroupType.Asset);
        var capital = Account(2, "2111", "Capital", AccountGroupType.Equity);
        var expense = Account(3, "3111", "Salaries", AccountGroupType.Expense);

        SetupLines(
        [
            Line(1, cash, 1000m, 0m, MoveEntryType.Opening, new DateOnly(2025, 1, 1)),
            Line(1, capital, 0m, 1000m, MoveEntryType.Opening, new DateOnly(2025, 1, 1)),
            Line(2, expense, 200m, 0m, MoveEntryType.Standard, new DateOnly(2025, 3, 1)),
            Line(2, cash, 0m, 200m, MoveEntryType.Standard, new DateOnly(2025, 3, 1)),
        ]);

        var result = await _handler.Handle(new GetTrialBalanceReportQuery { FiscalYearId = 1 }, CancellationToken.None);

        foreach (var line in result.Lines)
        {
            line.ClosingBalance.ShouldBe(line.OpeningBalance + line.DebitTotal - line.CreditTotal,
                $"Account {line.AccountCode}");
        }

        result.Totals.TotalDebits.ShouldBe(result.Lines.Sum(l => l.DebitTotal));
        result.Totals.TotalCredits.ShouldBe(result.Lines.Sum(l => l.CreditTotal));
        result.Totals.TotalOpeningBalance.ShouldBe(result.Lines.Sum(l => l.OpeningBalance));
        result.Totals.TotalClosingBalance.ShouldBe(result.Lines.Sum(l => l.ClosingBalance));
        result.Totals.TotalDebits.ShouldBe(result.Totals.TotalCredits);
    }

    [Test]
    public async Task Handle_PeriodFilter_LimitsMovementButKeepsOpening()
    {
        var cash = Account(1, "18211", "Bank", AccountGroupType.Asset);
        var capital = Account(2, "2111", "Capital", AccountGroupType.Equity);

        _contextMock.Setup(x => x.FiscalPeriods)
            .Returns(new List<FiscalPeriod>
            {
                new() { Id = 10, FiscalYearId = 1, Name = "P1", StartDate = new DateOnly(2025, 1, 1), EndDate = new DateOnly(2025, 1, 31) }
            }.AsQueryable().BuildMockForAsync().Object);

        SetupLines(
        [
            Line(1, cash, 1000m, 0m, MoveEntryType.Opening, new DateOnly(2025, 1, 1)),
            Line(1, capital, 0m, 1000m, MoveEntryType.Opening, new DateOnly(2025, 1, 1)),
            Line(2, cash, 50m, 0m, MoveEntryType.Standard, new DateOnly(2025, 1, 15)),   // in period
            Line(2, capital, 0m, 50m, MoveEntryType.Standard, new DateOnly(2025, 1, 15)),
            Line(3, cash, 70m, 0m, MoveEntryType.Standard, new DateOnly(2025, 2, 10)),   // after period
            Line(3, capital, 0m, 70m, MoveEntryType.Standard, new DateOnly(2025, 2, 10)),
        ]);

        var result = await _handler.Handle(
            new GetTrialBalanceReportQuery { FiscalYearId = 1, FiscalPeriodId = 10 },
            CancellationToken.None);

        var bank = result.Lines.Single(l => l.AccountCode == "18211");
        bank.OpeningBalance.ShouldBe(1000m);
        bank.DebitTotal.ShouldBe(50m);  // only Jan movement, opening excluded, Feb excluded by date
        bank.ClosingBalance.ShouldBe(1050m);
    }

    [Test]
    public async Task Handle_OfficialOpening_ReplacesHistoricalBalanceAndAddsOnlyCurrentYearMovement()
    {
        var cash = Account(1, "18211", "Bank", AccountGroupType.Asset);
        var capital = Account(2, "2111", "Capital", AccountGroupType.Equity);
        var revenue = Account(3, "41421", "Revenue", AccountGroupType.Revenue);
        var expense = Account(4, "3111", "Expense", AccountGroupType.Expense);
        var fiscalYear2026 = new FiscalYear
        {
            Id = 2,
            YearNumber = 2026,
            Name = "2026",
            StartDate = new DateOnly(2026, 1, 1),
            EndDate = new DateOnly(2026, 12, 31)
        };
        _contextMock.Setup(x => x.FiscalYears)
            .Returns(new List<FiscalYear> { Fy2025, fiscalYear2026 }.AsQueryable().BuildMockForAsync().Object);

        SetupLines(
        [
            Line(1, cash, 800m, 0m, MoveEntryType.Opening, new DateOnly(2025, 1, 1)),
            Line(1, capital, 0m, 800m, MoveEntryType.Opening, new DateOnly(2025, 1, 1)),
            Line(2, cash, 200m, 0m, MoveEntryType.Standard, new DateOnly(2025, 8, 1)),
            Line(2, revenue, 0m, 200m, MoveEntryType.Standard, new DateOnly(2025, 8, 1)),
            Line(3, cash, 1000m, 0m, MoveEntryType.Opening, new DateOnly(2026, 1, 1), fiscalYearId: 2),
            Line(3, capital, 0m, 1000m, MoveEntryType.Opening, new DateOnly(2026, 1, 1), fiscalYearId: 2),
            Line(4, cash, 25m, 0m, MoveEntryType.Standard, new DateOnly(2026, 2, 1), fiscalYearId: 2),
            Line(4, expense, 0m, 25m, MoveEntryType.Standard, new DateOnly(2026, 2, 1), fiscalYearId: 2),
        ]);

        var result = await _handler.Handle(new GetTrialBalanceReportQuery { FiscalYearId = 2 }, CancellationToken.None);

        var bank = result.Lines.Single(line => line.AccountCode == "18211");
        bank.OpeningBalance.ShouldBe(1000m);
        bank.DebitTotal.ShouldBe(25m);
        bank.ClosingBalance.ShouldBe(1025m);
        result.Lines.Single(line => line.AccountCode == "2111").OpeningBalance.ShouldBe(-1000m);
        result.Totals.TotalDebits.ShouldBe(25m);
        result.Totals.TotalCredits.ShouldBe(25m);
    }

    private void SetupLines(List<JournalEntryLine> lines)
    {
        _contextMock.Setup(x => x.JournalEntryLines)
            .Returns(lines.AsQueryable().BuildMockForAsync().Object);

        var accounts = lines
            .Select(l => l.Account)
            .GroupBy(a => a.Id)
            .Select(g => g.First())
            .ToList();
        _contextMock.Setup(x => x.Accounts)
            .Returns(accounts.AsQueryable().BuildMockForAsync().Object);
    }

    private static Account Account(int id, string code, string name, AccountGroupType type) =>
        new()
        {
            Id = id,
            Code = code,
            Name = name,
            IsPostable = true,
            AccountGroupId = 1,
            AccountGroup = new AccountGroup
            {
                Id = 1,
                Code = code[..2],
                Name = type.ToString(),
                Type = type,
                NormalBalance = type is AccountGroupType.Asset or AccountGroupType.Expense
                    ? NormalBalanceType.Debit
                    : NormalBalanceType.Credit
            }
        };

    private static JournalEntryLine Line(
        int entryId,
        Account account,
        decimal debit,
        decimal credit,
        MoveEntryType entryType,
        DateOnly date,
        int fiscalYearId = 1) =>
        new()
        {
            JournalEntryId = entryId,
            AccountId = account.Id,
            Account = account,
            Debit = debit,
            Credit = credit,
            JournalEntry = new JournalEntry
            {
                Id = entryId,
                FiscalYearId = fiscalYearId,
                PeriodId = 1,
                EntryStatus = EntryStatus.Posted,
                EntryType = entryType,
                DocumentDate = date,
                SourceType = entryType == MoveEntryType.Opening ? "YearOpening" : null,
                SourceId = entryType == MoveEntryType.Opening ? fiscalYearId : null,
                SourceOperation = entryType == MoveEntryType.Opening ? "Create" : null
            }
        };
}
