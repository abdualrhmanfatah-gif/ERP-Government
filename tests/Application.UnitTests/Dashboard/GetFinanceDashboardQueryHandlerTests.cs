using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Security;
using ERP_Government.Application.Dashboard.GetFinanceDashboard;
using ERP_Government.Application.Reporting.BudgetExecution.GetBudgetExecutionReport;
using ERP_Government.Domain.Accounting.Entities;
using ERP_Government.Domain.Accounting.Enums;
using ERP_Government.Domain.Budgeting.Entities;
using ERP_Government.Domain.Budgeting.Enums;
using ERP_Government.Domain.FinancialSettings.Entities;
using ERP_Government.Domain.FinancialSettings.Enums;
using ERP_Government.Domain.Payments.Entities;
using ERP_Government.Domain.Payments.Enums;
using ERP_Government.Domain.Revenue.Entities;
using ERP_Government.Domain.Revenue.Enums;
using ERP_Government.Infrastructure.Data;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Moq;
using NUnit.Framework;
using Shouldly;
using RevenuePaymentMethod = ERP_Government.Domain.Revenue.Enums.PaymentMethod;

namespace ERP_Government.Application.UnitTests.Dashboard;

[TestFixture]
public class GetFinanceDashboardQueryHandlerTests
{
    private const int FiscalYearId = 2026;
    private const int FebruaryPeriodId = 202602;

    private ApplicationDbContext _context = null!;
    private Mock<IIdentityService> _identity = null!;
    private Mock<IUser> _user = null!;
    private Mock<ISender> _sender = null!;
    private HashSet<string> _permissions = null!;
    private BudgetExecutionReportDto _report = null!;

    [SetUp]
    public void Setup()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        _context = new ApplicationDbContext(options);

        _permissions = new HashSet<string>(StringComparer.Ordinal);

        _identity = new Mock<IIdentityService>();
        _identity
            .Setup(i => i.AuthorizeAsync(It.IsAny<int>(), It.IsAny<string>()))
            .ReturnsAsync((int _, string permission) => _permissions.Contains(permission));

        _user = new Mock<IUser>();
        _user.SetupGet(u => u.Id).Returns(1);

        _report = new BudgetExecutionReportDto();
        _sender = new Mock<ISender>();
        _sender
            .Setup(s => s.Send(It.IsAny<GetBudgetExecutionReportQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => _report);

        SeedFiscalYear(FiscalYearId, 2026, FiscalYearStatus.Open, isClosed: false);
        _context.SaveChanges();
    }

    [TearDown]
    public void Teardown() => _context.Dispose();

    // ── Fiscal year and period resolution ─────────────────────────────

    [Test]
    public async Task Handle_NoFiscalYears_ReturnsNotFoundFailure()
    {
        _context.FiscalYears.RemoveRange(_context.FiscalYears);
        await _context.SaveChangesAsync();

        var result = await Handler().Handle(new GetFinanceDashboardQuery(), CancellationToken.None);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe("Request.NotFound");
    }

    [Test]
    public async Task Handle_NoFiscalYearId_PrefersOpenFiscalYear()
    {
        SeedFiscalYear(2025, 2025, FiscalYearStatus.HardClosed, isClosed: true);
        await _context.SaveChangesAsync();

        var result = await Handler().Handle(new GetFinanceDashboardQuery(), CancellationToken.None);

        result.Succeeded.ShouldBeTrue();
        result.Value!.Context.FiscalYearId.ShouldBe(FiscalYearId);
    }

    [Test]
    public async Task Handle_UnknownFiscalYearId_ReturnsNotFoundFailure()
    {
        var result = await Handler().Handle(new GetFinanceDashboardQuery { FiscalYearId = 999 }, CancellationToken.None);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe("Request.NotFound");
    }

    [Test]
    public async Task Handle_UnknownFiscalPeriodId_ReturnsNotFoundFailure()
    {
        SeedPeriod(FebruaryPeriodId, FiscalYearId, 2, new DateOnly(2026, 2, 1), new DateOnly(2026, 2, 28));
        await _context.SaveChangesAsync();

        var result = await Handler().Handle(
            new GetFinanceDashboardQuery { FiscalYearId = FiscalYearId, FiscalPeriodId = 999 },
            CancellationToken.None);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe("Request.NotFound");
    }

    [Test]
    public async Task Handle_PeriodOptions_ReturnPeriodsOfSelectedYear()
    {
        SeedPeriod(FebruaryPeriodId, FiscalYearId, 2, new DateOnly(2026, 2, 1), new DateOnly(2026, 2, 28));
        SeedPeriod(202601, FiscalYearId, 1, new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 31));
        await _context.SaveChangesAsync();

        var result = await Handler().Handle(new GetFinanceDashboardQuery(), CancellationToken.None);

        var context = result.Value!.Context;
        context.FiscalYears.ShouldContain(fy => fy.Id == FiscalYearId);
        context.FiscalPeriods.Count.ShouldBe(2);
        context.FiscalPeriods[0].PeriodNumber.ShouldBe(1);
        context.FiscalPeriods[1].PeriodNumber.ShouldBe(2);
    }

    // ── Permission gating ─────────────────────────────────────────────

    [Test]
    public async Task Handle_WithoutPermissions_HidesFinancialsActionsAlertsAndCharts()
    {
        SeedBankAccountWithBalance(1, 500m);
        await _context.SaveChangesAsync();

        var result = await Handler().Handle(new GetFinanceDashboardQuery(), CancellationToken.None);

        result.Succeeded.ShouldBeTrue();
        var value = result.Value!;
        value.Financial.CashBalance.State.ShouldBe(DashboardDataState.NotPermitted);
        value.Financial.CashBalance.Value.ShouldBeNull();
        value.Financial.RevenueCollected.State.ShouldBe(DashboardDataState.NotPermitted);
        value.Financial.AppropriatedAmount.State.ShouldBe(DashboardDataState.NotPermitted);
        value.Financial.PaidAmount.State.ShouldBe(DashboardDataState.NotPermitted);
        value.Financial.ExecutionPercent.State.ShouldBe(DashboardDataState.NotPermitted);
        value.Actions.State.ShouldBe(DashboardDataState.NotPermitted);
        value.Actions.Items.ShouldBeEmpty();
        value.Alerts.State.ShouldBe(DashboardDataState.NotPermitted);
        value.Alerts.Items.ShouldBeEmpty();
        value.MonthlyFlow.State.ShouldBe(DashboardDataState.NotPermitted);
        value.MonthlyFlow.Points.ShouldBeEmpty();
        value.TopBudgetCategories.State.ShouldBe(DashboardDataState.NotPermitted);
        value.TopBudgetCategories.Items.ShouldBeEmpty();
        value.RecentOperations.State.ShouldBe(DashboardDataState.NotPermitted);
        value.RecentOperations.Items.ShouldBeEmpty();
        _sender.Verify(
            s => s.Send(It.IsAny<GetBudgetExecutionReportQuery>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    // ── Cash and revenue ──────────────────────────────────────────────

    [Test]
    public async Task Handle_CashBalance_SumsOnlyActiveBankAccounts()
    {
        Allow(PermissionCodes.BankAccountsView);
        SeedBankAccountWithBalance(1, 500m);
        SeedBankAccountWithBalance(2, 250m, isActive: false);
        await _context.SaveChangesAsync();

        var result = await Handler().Handle(new GetFinanceDashboardQuery(), CancellationToken.None);

        var cash = result.Value!.Financial.CashBalance;
        cash.State.ShouldBe(DashboardDataState.Ok);
        cash.Value.ShouldBe(500m);
    }

    [Test]
    public async Task Handle_NoActiveBankAccounts_ReportsNotConfigured()
    {
        Allow(PermissionCodes.BankAccountsView);
        SeedBankAccountWithBalance(1, 500m, isActive: false);
        await _context.SaveChangesAsync();

        var result = await Handler().Handle(new GetFinanceDashboardQuery(), CancellationToken.None);

        var cash = result.Value!.Financial.CashBalance;
        cash.State.ShouldBe(DashboardDataState.NotConfigured);
        cash.Value.ShouldBeNull();
    }

    [Test]
    public async Task Handle_Revenue_CountsOnlyApprovedVouchersInsideFiscalYear()
    {
        Allow(PermissionCodes.ReportingViewRevenueCollections);
        _context.ReceiptVouchers.AddRange(
            Voucher(1, new DateOnly(2026, 2, 10), ReceiptVoucherStatus.Approved, 120m, 80m),
            Voucher(2, new DateOnly(2026, 3, 10), ReceiptVoucherStatus.Draft, 50m),
            Voucher(3, new DateOnly(2025, 12, 31), ReceiptVoucherStatus.Approved, 999m),
            Voucher(4, new DateOnly(2026, 4, 10), ReceiptVoucherStatus.Cancelled, 777m));
        await _context.SaveChangesAsync();

        var result = await Handler().Handle(new GetFinanceDashboardQuery(), CancellationToken.None);

        var revenue = result.Value!.Financial.RevenueCollected;
        revenue.State.ShouldBe(DashboardDataState.Ok);
        revenue.Value.ShouldBe(200m);
    }

    [Test]
    public async Task Handle_NoApprovedRevenue_ReportsEmptyState()
    {
        Allow(PermissionCodes.ReportingViewRevenueCollections);
        _context.ReceiptVouchers.Add(Voucher(1, new DateOnly(2026, 2, 10), ReceiptVoucherStatus.Draft, 120m));
        await _context.SaveChangesAsync();

        var result = await Handler().Handle(new GetFinanceDashboardQuery(), CancellationToken.None);

        var revenue = result.Value!.Financial.RevenueCollected;
        revenue.State.ShouldBe(DashboardDataState.Empty);
        revenue.Value.ShouldBe(0m);
    }

    // ── Period filtering (year-to-date through selected period) ───────

    [Test]
    public async Task Handle_SelectedPeriod_LimitsFlowsToPeriodEnd()
    {
        Allow(PermissionCodes.ReportingViewRevenueCollections);
        Allow(PermissionCodes.ReportingViewBudgetExecution);
        SeedPeriod(FebruaryPeriodId, FiscalYearId, 2, new DateOnly(2026, 2, 1), new DateOnly(2026, 2, 28));
        await _context.SaveChangesAsync();

        _context.ReceiptVouchers.AddRange(
            Voucher(1, new DateOnly(2026, 1, 15), ReceiptVoucherStatus.Approved, 100m),
            Voucher(2, new DateOnly(2026, 2, 15), ReceiptVoucherStatus.Approved, 50m),
            Voucher(3, new DateOnly(2026, 3, 15), ReceiptVoucherStatus.Approved, 999m));
        _context.PaymentOrders.AddRange(
            Payment(1, FiscalYearId, PaymentOrderStatus.Paid, new DateOnly(2026, 1, 20), 300m),
            Payment(2, FiscalYearId, PaymentOrderStatus.Paid, new DateOnly(2026, 3, 20), 700m));
        await _context.SaveChangesAsync();

        var result = await Handler().Handle(
            new GetFinanceDashboardQuery { FiscalYearId = FiscalYearId, FiscalPeriodId = FebruaryPeriodId },
            CancellationToken.None);

        var value = result.Value!;
        value.Context.FiscalPeriodId.ShouldBe(FebruaryPeriodId);
        value.Context.AsOfDate.ShouldBe(new DateOnly(2026, 2, 28));
        value.Financial.RevenueCollected.Value.ShouldBe(150m);

        var flow = value.MonthlyFlow.Points;
        flow.Count.ShouldBe(12);
        flow.Single(p => p.Month == 1).Revenue.ShouldBe(100m);
        flow.Single(p => p.Month == 2).Revenue.ShouldBe(50m);
        flow.Single(p => p.Month == 3).Revenue.ShouldBe(0m);
        flow.Single(p => p.Month == 1).Expense.ShouldBe(300m);
        flow.Single(p => p.Month == 3).Expense.ShouldBe(0m);

        _sender.Verify(
            s => s.Send(
                It.Is<GetBudgetExecutionReportQuery>(q =>
                    q.FiscalYearId == FiscalYearId && q.FiscalPeriodId == FebruaryPeriodId),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Test]
    public async Task Handle_SelectedPeriod_LimitsRecentOperationsToPeriodEnd()
    {
        Allow(PermissionCodes.JournalEntriesRead);
        SeedPeriod(FebruaryPeriodId, FiscalYearId, 2, new DateOnly(2026, 2, 1), new DateOnly(2026, 2, 28));
        await _context.SaveChangesAsync();

        _context.JournalEntries.AddRange(
            Entry(1, FiscalYearId, EntryStatus.Posted, new DateOnly(2026, 2, 20), debit: 10m, credit: 10m),
            Entry(2, FiscalYearId, EntryStatus.Posted, new DateOnly(2026, 3, 20), debit: 20m, credit: 20m));
        await _context.SaveChangesAsync();

        var result = await Handler().Handle(
            new GetFinanceDashboardQuery { FiscalYearId = FiscalYearId, FiscalPeriodId = FebruaryPeriodId },
            CancellationToken.None);

        var recent = result.Value!.RecentOperations.Items;
        recent.ShouldHaveSingleItem().Id.ShouldBe(1);
    }

    // ── Action center ─────────────────────────────────────────────────

    [Test]
    public async Task Handle_Actions_AreScopedToFiscalYearAndStatuses()
    {
        Allow(PermissionCodes.JournalEntriesRead);
        Allow(PermissionCodes.PaymentOrdersView);
        Allow(PermissionCodes.DisbursementRequestsView);
        Allow(PermissionCodes.ReceiptVouchersView);

        _context.JournalEntries.AddRange(
            Entry(1, FiscalYearId, EntryStatus.Draft, new DateOnly(2026, 1, 5), debit: 300m, credit: 300m),
            Entry(2, FiscalYearId, EntryStatus.Posted, new DateOnly(2026, 1, 6), debit: 999m, credit: 999m),
            Entry(3, 2025, EntryStatus.Draft, new DateOnly(2025, 5, 5), debit: 111m, credit: 111m));

        _context.PaymentOrders.AddRange(
            Payment(1, FiscalYearId, PaymentOrderStatus.Submitted, new DateOnly(2026, 2, 1), 400m),
            Payment(2, FiscalYearId, PaymentOrderStatus.Rejected, new DateOnly(2026, 2, 2), 100m),
            Payment(3, FiscalYearId, PaymentOrderStatus.Paid, new DateOnly(2026, 2, 3), 700m));

        _context.DisbursementRequests.AddRange(
            Request(1, FiscalYearId, DisbursementRequestStatus.PendingApproval, new DateOnly(2026, 3, 1), 250m),
            Request(2, FiscalYearId, DisbursementRequestStatus.Rejected, new DateOnly(2026, 3, 2), 60m));

        _context.ReceiptVouchers.Add(
            Voucher(1, new DateOnly(2026, 4, 1), ReceiptVoucherStatus.Draft, 90m));
        await _context.SaveChangesAsync();

        var result = await Handler().Handle(new GetFinanceDashboardQuery(), CancellationToken.None);

        var section = result.Value!.Actions;
        section.State.ShouldBe(DashboardDataState.Ok);
        var actions = section.Items.ToDictionary(a => a.Key);
        actions["unpostedJournalEntries"].Count.ShouldBe(1);
        actions["unpostedJournalEntries"].Amount.ShouldBe(300m);
        actions["unpostedJournalEntries"].OldestDate.ShouldBe(new DateOnly(2026, 1, 5));
        actions["pendingPaymentOrders"].Count.ShouldBe(1);
        actions["pendingPaymentOrders"].Amount.ShouldBe(400m);
        actions["rejectedPaymentOrders"].Count.ShouldBe(1);
        actions["rejectedPaymentOrders"].Amount.ShouldBe(100m);
        actions["pendingDisbursementRequests"].Count.ShouldBe(1);
        actions["pendingDisbursementRequests"].Amount.ShouldBe(250m);
        actions["rejectedDisbursementRequests"].Count.ShouldBe(1);
        actions["draftReceiptVouchers"].Count.ShouldBe(1);
        actions["draftReceiptVouchers"].Amount.ShouldBe(90m);
    }

    [Test]
    public async Task Handle_NoPendingDocuments_ReportsEmptyActionCenter()
    {
        Allow(PermissionCodes.JournalEntriesRead);

        var result = await Handler().Handle(new GetFinanceDashboardQuery(), CancellationToken.None);

        result.Value!.Actions.State.ShouldBe(DashboardDataState.Empty);
    }

    // ── Alerts ────────────────────────────────────────────────────────

    [Test]
    public async Task Handle_UnbalancedUnpostedEntries_RaiseReviewAlert()
    {
        Allow(PermissionCodes.JournalEntriesRead);
        _context.JournalEntries.AddRange(
            Entry(1, FiscalYearId, EntryStatus.Draft, new DateOnly(2026, 1, 5), debit: 100m, credit: 80m),
            Entry(2, FiscalYearId, EntryStatus.Approved, new DateOnly(2026, 1, 6), debit: 50m, credit: 50m),
            Entry(3, FiscalYearId, EntryStatus.Posted, new DateOnly(2026, 1, 7), debit: 200m, credit: 150m));
        await _context.SaveChangesAsync();

        var result = await Handler().Handle(new GetFinanceDashboardQuery(), CancellationToken.None);

        var alert = result.Value!.Alerts.Items.ShouldHaveSingleItem();
        alert.Key.ShouldBe("unbalancedJournalEntries");
        alert.Count.ShouldBe(1);
        alert.Amount.ShouldBe(20m);
        result.Value!.Alerts.State.ShouldBe(DashboardDataState.Ok);
    }

    [Test]
    public async Task Handle_OverBudgetAllocation_RaisesCriticalAlertUnlessOverrunAllowed()
    {
        Allow(PermissionCodes.BudgetsView);
        SeedBudgeting();
        await _context.SaveChangesAsync();

        var result = await Handler().Handle(new GetFinanceDashboardQuery(), CancellationToken.None);

        var alert = result.Value!.Alerts.Items.ShouldHaveSingleItem();
        alert.Key.ShouldBe("overBudgetAllocations");
        alert.Severity.ShouldBe("critical");
        alert.Count.ShouldBe(1);
        alert.Amount.ShouldBe(50m);
    }

    // ── Budget KPIs and charts ────────────────────────────────────────

    [Test]
    public async Task Handle_BudgetBlock_UsesExecutionTotals()
    {
        Allow(PermissionCodes.ReportingViewBudgetExecution);
        _report = new BudgetExecutionReportDto
        {
            FiscalYearId = FiscalYearId,
            Lines =
            [
                Line("10", "الرواتب", budget: 100m, paid: 40m),
                Line("20", "السلع", budget: 300m, paid: 10m),
                Line("30", "الأصول", budget: 200m, paid: 0m),
            ],
            Totals = new BudgetExecutionTotalDto
            {
                AppropriatedAmount = 600m,
                EncumberedAmount = 100m,
                PaidAmount = 150m,
                AvailableAmount = 350m,
            },
        };

        var result = await Handler().Handle(new GetFinanceDashboardQuery(), CancellationToken.None);

        var financial = result.Value!.Financial;
        financial.AppropriatedAmount.State.ShouldBe(DashboardDataState.Ok);
        financial.AppropriatedAmount.Value.ShouldBe(600m);
        financial.EncumberedAmount.Value.ShouldBe(100m);
        financial.PaidAmount.Value.ShouldBe(150m);
        financial.AvailableAmount.Value.ShouldBe(350m);
        financial.ExecutionPercent.Value.ShouldBe(25m);

        var top = result.Value!.TopBudgetCategories;
        top.State.ShouldBe(DashboardDataState.Ok);
        top.Items.Count.ShouldBe(3);
        top.Items[0].ItemName.ShouldBe("السلع");
        top.Items[1].ItemName.ShouldBe("الأصول");
        top.Items[2].ItemName.ShouldBe("الرواتب");
    }

    [Test]
    public async Task Handle_WithoutApprovedBudget_ReportsNotConfiguredStates()
    {
        Allow(PermissionCodes.ReportingViewBudgetExecution);
        _report = new BudgetExecutionReportDto
        {
            Totals = new BudgetExecutionTotalDto { AppropriatedAmount = 0m },
        };

        var result = await Handler().Handle(new GetFinanceDashboardQuery(), CancellationToken.None);

        result.Value!.Financial.AppropriatedAmount.State.ShouldBe(DashboardDataState.NotConfigured);
        result.Value!.Financial.ExecutionPercent.State.ShouldBe(DashboardDataState.NotConfigured);
        result.Value!.Financial.ExecutionPercent.Value.ShouldBeNull();
        result.Value!.TopBudgetCategories.State.ShouldBe(DashboardDataState.NotConfigured);
    }

    [Test]
    public async Task Handle_MonthlyFlow_UsesVoucherAndPaymentOrderDates()
    {
        Allow(PermissionCodes.ReportingViewRevenueCollections);
        Allow(PermissionCodes.ReportingViewBudgetExecution);

        _context.ReceiptVouchers.Add(Voucher(1, new DateOnly(2026, 2, 10), ReceiptVoucherStatus.Approved, 200m));
        _context.PaymentOrders.AddRange(
            Payment(1, FiscalYearId, PaymentOrderStatus.Paid, new DateOnly(2026, 3, 10), 300m),
            Payment(2, FiscalYearId, PaymentOrderStatus.Submitted, new DateOnly(2026, 3, 11), 500m));
        await _context.SaveChangesAsync();

        var result = await Handler().Handle(new GetFinanceDashboardQuery(), CancellationToken.None);

        var section = result.Value!.MonthlyFlow;
        section.State.ShouldBe(DashboardDataState.Ok);
        var flow = section.Points;
        flow.Count.ShouldBe(12);
        flow.Single(p => p.Month == 2).Revenue.ShouldBe(200m);
        flow.Single(p => p.Month == 3).Expense.ShouldBe(300m);
        flow.Single(p => p.Month == 1).Revenue.ShouldBe(0m);
    }

    [Test]
    public async Task Handle_NoFlowData_ReportsEmptyMonthlyFlow()
    {
        Allow(PermissionCodes.ReportingViewRevenueCollections);

        var result = await Handler().Handle(new GetFinanceDashboardQuery(), CancellationToken.None);

        var section = result.Value!.MonthlyFlow;
        section.State.ShouldBe(DashboardDataState.Empty);
        section.Points.Count.ShouldBe(12);
    }

    [Test]
    public async Task Handle_RecentOperations_ReturnLatestTenInsideFiscalYear()
    {
        Allow(PermissionCodes.JournalEntriesRead);
        for (var day = 1; day <= 11; day++)
        {
            _context.JournalEntries.Add(
                Entry(day, FiscalYearId, EntryStatus.Posted, new DateOnly(2026, 1, day), debit: day * 10m, credit: day * 10m));
        }
        _context.JournalEntries.Add(
            Entry(99, 2025, EntryStatus.Posted, new DateOnly(2025, 12, 31), debit: 1m, credit: 1m));
        await _context.SaveChangesAsync();

        var result = await Handler().Handle(new GetFinanceDashboardQuery(), CancellationToken.None);

        var section = result.Value!.RecentOperations;
        section.State.ShouldBe(DashboardDataState.Ok);
        var recent = section.Items;
        recent.Count.ShouldBe(10);
        recent[0].Id.ShouldBe(11);
        recent.ShouldNotContain(r => r.Id == 99);
        recent[0].Amount.ShouldBe(110m);
        recent[0].Status.ShouldBe(nameof(EntryStatus.Posted));
    }

    // ── Helpers ───────────────────────────────────────────────────────

    private GetFinanceDashboardQueryHandler Handler() =>
        new(_context, _identity.Object, _user.Object, _sender.Object,
            new ERP_Government.Application.Payments.Common.Services.BankAccountBalanceService(_context));

    private void Allow(string permission) => _permissions.Add(permission);

    private void SeedFiscalYear(int id, int yearNumber, FiscalYearStatus status, bool isClosed)
    {
        _context.FiscalYears.Add(new FiscalYear
        {
            Id = id,
            Name = $"السنة المالية {yearNumber}",
            YearNumber = yearNumber,
            StartDate = new DateOnly(yearNumber, 1, 1),
            EndDate = new DateOnly(yearNumber, 12, 31),
            Status = status,
            IsClosed = isClosed,
        });
    }

    private void SeedPeriod(int id, int fiscalYearId, int periodNumber, DateOnly start, DateOnly end)
    {
        _context.FiscalPeriods.Add(new FiscalPeriod
        {
            Id = id,
            FiscalYearId = fiscalYearId,
            PeriodNumber = periodNumber,
            Name = $"الفترة {periodNumber}",
            StartDate = start,
            EndDate = end,
            IsActive = true,
        });
    }

    private void SeedBankAccountWithBalance(int id, decimal balance, bool isActive = true)
    {
        var glAccountId = 900 + id;
        _context.BankAccounts.Add(new BankAccount
        {
            Id = id,
            Name = $"حساب {id}",
            BankName = "البنك",
            AccountNumber = $"ACC-{id}",
            CurrencyId = 1,
            GlAccountId = glAccountId,
            IsActive = isActive,
        });

        var entryId = id * 1000;
        _context.JournalEntries.Add(new JournalEntry
        {
            Id = entryId,
            EntryNumber = $"JE-BANK-{id}",
            DocumentDate = new DateOnly(2026, 1, 15),
            EntryStatus = EntryStatus.Posted,
            FiscalYearId = FiscalYearId,
            PeriodId = 1,
            Lines =
            [
                new JournalEntryLine
                {
                    Id = entryId + 1,
                    JournalEntryId = entryId,
                    Sequence = 1,
                    AccountId = glAccountId,
                    CurrencyId = 1,
                    Debit = balance,
                    Credit = 0m,
                },
                new JournalEntryLine
                {
                    Id = entryId + 2,
                    JournalEntryId = entryId,
                    Sequence = 2,
                    AccountId = 2,
                    CurrencyId = 1,
                    Debit = 0m,
                    Credit = balance,
                },
            ],
        });
    }

    private static ReceiptVoucher Voucher(
        int id,
        DateOnly date,
        ReceiptVoucherStatus status,
        params decimal[] lineAmounts) => new()
    {
        Id = id,
        CollectionOrderId = 1,
        VoucherNumber = $"RV-{id}",
        VoucherDate = date,
        PartyId = 1,
        PaymentMethod = RevenuePaymentMethod.Cash,
        Status = status,
        Lines = lineAmounts
            .Select((amount, index) => new ReceiptVoucherLine
            {
                Id = id * 100 + index,
                RevenueAccountId = 1,
                Amount = amount,
            })
            .ToList(),
    };

    private static JournalEntry Entry(
        int id,
        int fiscalYearId,
        EntryStatus status,
        DateOnly date,
        decimal debit,
        decimal credit) => new()
    {
        Id = id,
        EntryNumber = $"JE-{id}",
        DocumentDate = date,
        EntryStatus = status,
        PeriodId = 1,
        FiscalYearId = fiscalYearId,
        Narration = $"قيد {id}",
        Lines =
        [
            new JournalEntryLine
            {
                Id = id * 10 + 1,
                Sequence = 1,
                AccountId = 1,
                CurrencyId = 1,
                Debit = debit,
                Credit = 0m,
            },
            new JournalEntryLine
            {
                Id = id * 10 + 2,
                Sequence = 2,
                AccountId = 2,
                CurrencyId = 1,
                Debit = 0m,
                Credit = credit,
            },
        ],
    };

    private static PaymentOrder Payment(
        int id,
        int fiscalYearId,
        PaymentOrderStatus status,
        DateOnly date,
        decimal amount) => new()
    {
        Id = id,
        PaymentOrderNumber = $"PO-{id}",
        PaymentOrderDate = date,
        FundId = 1,
        FiscalYearId = fiscalYearId,
        CurrencyId = 1,
        AmountGross = amount,
        Status = status,
        BeneficiaryName = "مستفيد",
    };

    private static DisbursementRequest Request(
        int id,
        int fiscalYearId,
        DisbursementRequestStatus status,
        DateOnly date,
        decimal amount) => new()
    {
        Id = id,
        RequestNumber = $"DR-{id}",
        RequestedById = 1,
        RequestedByName = "موظف",
        BeneficiaryName = "مستفيد",
        RequestedAmount = amount,
        CurrencyId = 1,
        Purpose = "غرض",
        FinancialYearId = fiscalYearId,
        RequestDate = date,
        Status = status,
    };

    private static BudgetExecutionLineDto Line(string code, string name, decimal budget, decimal paid) => new()
    {
        BudgetItemId = int.Parse(code),
        ItemCode = code,
        ItemName = name,
        AppropriatedAmount = budget,
        PaidAmount = paid,
        AvailableAmount = budget - paid,
    };

    private void SeedBudgeting()
    {
        _context.BudgetTypes.Add(new BudgetType
        {
            Id = 1,
            Code = "BT-1",
            Name = "نوع",
            ControlMethod = BudgetControlMethod.Blocking,
            AllowOverrun = false,
        });
        _context.Budgets.Add(new Budget
        {
            Id = 1,
            BudgetNumber = "B-1",
            BudgetName = "موازنة",
            BudgetTypeId = 1,
            FiscalYearId = FiscalYearId,
            FundId = 1,
            Status = BudgetStatus.Active,
            AllowOverrun = null,
        });
        _context.BudgetItems.AddRange(
            new BudgetItem { Id = 11, ItemCode = "11", ItemName = "بند متجاوز", BudgetId = 1, AccountId = 500 },
            // Item 22 allows overrun at item level; item 11 inherits the blocking budget type.
            new BudgetItem { Id = 22, ItemCode = "22", ItemName = "بند مسموح", BudgetId = 1, AccountId = 501, AllowOverrun = true });
        _context.BudgetItemAllocations.AddRange(
            new BudgetItemAllocation { Id = 1, BudgetId = 1, BudgetItemId = 11, ProposedAmount = 100m, ApprovedAmount = 100m },
            new BudgetItemAllocation { Id = 2, BudgetId = 1, BudgetItemId = 22, ProposedAmount = 100m, ApprovedAmount = 100m });

        _context.JournalEntries.Add(new JournalEntry
        {
            Id = 900,
            EntryNumber = "JE-900",
            DocumentDate = new DateOnly(2026, 6, 1),
            EntryStatus = EntryStatus.Posted,
            PeriodId = 1,
            FiscalYearId = FiscalYearId,
            Lines =
            [
                new JournalEntryLine { Id = 9001, Sequence = 1, AccountId = 500, CurrencyId = 1, Debit = 150m },
                new JournalEntryLine { Id = 9002, Sequence = 2, AccountId = 501, CurrencyId = 1, Debit = 250m },
            ],
        });
    }
}
