using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Security;
using ERP_Government.Application.Payments.Common.Services;
using ERP_Government.Application.Reporting.BudgetExecution.GetBudgetExecutionReport;
using ERP_Government.Domain.Accounting.Enums;
using ERP_Government.Domain.Budgeting.Enums;
using ERP_Government.Domain.FinancialSettings.Entities;
using ERP_Government.Domain.FinancialSettings.Enums;
using ERP_Government.Domain.Payments.Enums;
using ERP_Government.Domain.Revenue.Enums;

namespace ERP_Government.Application.Dashboard.GetFinanceDashboard;

/// <summary>
/// Aggregates the finance dashboard in one request.
///
/// Period semantics: when <see cref="GetFinanceDashboardQuery.FiscalPeriodId"/> is
/// set, flow metrics are year-to-date through the end of the selected period
/// (DocumentDate family: VoucherDate, PaymentOrderDate and JournalEntry.DocumentDate).
/// Stock metrics (cash balance, outstanding encumbrances) are current values, and
/// the budget execution report keeps annual appropriations so AvailableAmount stays
/// a true annual remaining allowance.
///
/// Every section carries an explicit <see cref="DashboardDataState"/> so clients can
/// distinguish zero from empty, not-permitted and not-configured data.
/// </summary>
public class GetFinanceDashboardQueryHandler(
    IApplicationDbContext dbContext,
    IIdentityService identityService,
    IUser user,
    ISender sender,
    IBankAccountBalanceService balanceService)
    : IRequestHandler<GetFinanceDashboardQuery, Result<FinanceDashboardResponse>>
{
    private static readonly EntryStatus[] UnpostedEntryStatuses =
    [
        EntryStatus.Draft,
        EntryStatus.Submitted,
        EntryStatus.Approved,
    ];

    private static readonly PaymentOrderStatus[] ExecutedPaymentStatuses =
    [
        PaymentOrderStatus.Approved,
        PaymentOrderStatus.SentToTreasury,
        PaymentOrderStatus.Paid,
    ];

    private static readonly EncumbranceStatus[] OpenEncumbranceStatuses =
    [
        EncumbranceStatus.Active,
        EncumbranceStatus.PartiallyReleased,
        EncumbranceStatus.PartiallyLiquidated,
    ];

    public async Task<Result<FinanceDashboardResponse>> Handle(
        GetFinanceDashboardQuery request,
        CancellationToken cancellationToken)
    {
        var fiscalYears = await dbContext.FiscalYears
            .AsNoTracking()
            .OrderByDescending(fy => fy.YearNumber)
            .ToListAsync(cancellationToken);

        FiscalYear? fiscalYear;
        if (request.FiscalYearId.HasValue)
        {
            fiscalYear = fiscalYears.FirstOrDefault(fy => fy.Id == request.FiscalYearId.Value);
        }
        else
        {
            fiscalYear = fiscalYears.FirstOrDefault(fy => fy.Status == FiscalYearStatus.Open)
                ?? fiscalYears.FirstOrDefault(fy => !fy.IsClosed)
                ?? fiscalYears.FirstOrDefault();
        }

        if (fiscalYear is null)
        {
            return Result<FinanceDashboardResponse>.Failure(
                ErrorCodes.Request.NotFound,
                ErrorCategory.NotFound,
                "لا توجد سنة مالية متاحة لعرض اللوحة");
        }

        var periods = await dbContext.FiscalPeriods
            .AsNoTracking()
            .Where(p => p.FiscalYearId == fiscalYear.Id)
            .OrderBy(p => p.PeriodNumber)
            .ToListAsync(cancellationToken);

        FiscalPeriod? selectedPeriod = null;
        if (request.FiscalPeriodId.HasValue)
        {
            selectedPeriod = periods.FirstOrDefault(p => p.Id == request.FiscalPeriodId.Value);
            if (selectedPeriod is null)
            {
                return Result<FinanceDashboardResponse>.Failure(
                    ErrorCodes.Request.NotFound,
                    ErrorCategory.NotFound,
                    "الفترة المحددة غير موجودة في السنة المالية");
            }
        }

        // Year-to-date as-of date: end of the selected period, or end of the fiscal year.
        var asOfDate = selectedPeriod?.EndDate ?? fiscalYear.EndDate;

        var canViewCash = await HasAsync(PermissionCodes.BankAccountsView);
        var canViewRevenue = await HasAsync(PermissionCodes.ReportingViewRevenueCollections);
        var canViewBudget = await HasAsync(PermissionCodes.ReportingViewBudgetExecution);
        var canViewJournalEntries = await HasAsync(PermissionCodes.JournalEntriesRead);
        var canViewPaymentOrders = await HasAsync(PermissionCodes.PaymentOrdersView);
        var canViewDisbursementRequests = await HasAsync(PermissionCodes.DisbursementRequestsView);
        var canViewReceiptVouchers = await HasAsync(PermissionCodes.ReceiptVouchersView);
        var canViewBudgets = await HasAsync(PermissionCodes.BudgetsView);

        // ── Financial KPIs ────────────────────────────────────────────
        DashboardMetricDto cashBalance;
        if (!canViewCash)
        {
            cashBalance = DashboardMetricDto.NotPermitted();
        }
        else
        {
            var activeAccountIds = await dbContext.BankAccounts
                .AsNoTracking()
                .Where(a => a.IsActive)
                .Select(a => a.Id)
                .ToListAsync(cancellationToken);

            var balances = await balanceService.GetBalancesAsync(activeAccountIds, cancellationToken);

            cashBalance = balances.Count == 0
                ? DashboardMetricDto.NotConfigured()
                : DashboardMetricDto.Ok(balances.Values.Sum(b => b.Current));
        }

        var approvedRevenueLines = dbContext.ReceiptVoucherLines
            .AsNoTracking()
            .Where(l => l.ReceiptVoucher.Status == ReceiptVoucherStatus.Approved
                     && l.ReceiptVoucher.VoucherDate >= fiscalYear.StartDate
                     && l.ReceiptVoucher.VoucherDate <= asOfDate);

        DashboardMetricDto revenueCollected;
        if (!canViewRevenue)
        {
            revenueCollected = DashboardMetricDto.NotPermitted();
        }
        else if (!await approvedRevenueLines.AnyAsync(cancellationToken))
        {
            revenueCollected = DashboardMetricDto.Empty();
        }
        else
        {
            revenueCollected = DashboardMetricDto.Ok(
                await approvedRevenueLines.SumAsync(l => l.Amount, cancellationToken));
        }

        // Reuse the budget execution report so dashboard totals always tie to the
        // detailed report. The report query carries its own permission attribute,
        // so it is only sent when the caller holds Reporting.ViewBudgetExecution.
        BudgetExecutionReportDto? budgetExecution = null;
        if (canViewBudget)
        {
            budgetExecution = await sender.Send(
                new GetBudgetExecutionReportQuery
                {
                    FiscalYearId = fiscalYear.Id,
                    FiscalPeriodId = selectedPeriod?.Id,
                },
                cancellationToken);
        }

        DashboardMetricDto appropriatedAmount;
        DashboardMetricDto encumberedAmount;
        DashboardMetricDto paidAmount;
        DashboardMetricDto availableAmount;
        DashboardMetricDto executionPercent;

        if (budgetExecution is null)
        {
            appropriatedAmount = DashboardMetricDto.NotPermitted();
            encumberedAmount = DashboardMetricDto.NotPermitted();
            paidAmount = DashboardMetricDto.NotPermitted();
            availableAmount = DashboardMetricDto.NotPermitted();
            executionPercent = DashboardMetricDto.NotPermitted();
        }
        else if (budgetExecution.Totals.AppropriatedAmount <= 0m)
        {
            appropriatedAmount = DashboardMetricDto.NotConfigured();
            encumberedAmount = DashboardMetricDto.NotConfigured();
            paidAmount = DashboardMetricDto.NotConfigured();
            availableAmount = DashboardMetricDto.NotConfigured();
            executionPercent = DashboardMetricDto.NotConfigured();
        }
        else
        {
            var totals = budgetExecution.Totals;
            appropriatedAmount = DashboardMetricDto.Ok(totals.AppropriatedAmount);
            encumberedAmount = DashboardMetricDto.Ok(totals.EncumberedAmount);
            paidAmount = DashboardMetricDto.Ok(totals.PaidAmount);
            availableAmount = DashboardMetricDto.Ok(totals.AvailableAmount);
            executionPercent = DashboardMetricDto.Ok(
                Math.Round(totals.PaidAmount / totals.AppropriatedAmount * 100m, 1));
        }

        // ── Action center ─────────────────────────────────────────────
        var actions = new List<DashboardActionDto>();

        var unpostedEntries = canViewJournalEntries
            ? await dbContext.JournalEntries
                .AsNoTracking()
                .Where(e => e.FiscalYearId == fiscalYear.Id && UnpostedEntryStatuses.Contains(e.EntryStatus))
                .Select(e => new { e.Id, e.DocumentDate })
                .ToListAsync(cancellationToken)
            : [];

        async Task<List<(int JournalEntryId, decimal Debit, decimal Credit)>> LoadEntryLineTotalsAsync()
        {
            if (unpostedEntries.Count == 0)
                return [];

            var entryIds = unpostedEntries.Select(e => e.Id).ToList();
            var lines = await dbContext.JournalEntryLines
                .AsNoTracking()
                .Where(l => entryIds.Contains(l.JournalEntryId))
                .GroupBy(l => l.JournalEntryId)
                .Select(g => new { JournalEntryId = g.Key, Debit = g.Sum(l => l.Debit), Credit = g.Sum(l => l.Credit) })
                .ToListAsync(cancellationToken);

            return lines.Select(x => (x.JournalEntryId, x.Debit, x.Credit)).ToList();
        }

        var entryLineTotals = await LoadEntryLineTotalsAsync();

        if (canViewJournalEntries)
        {
            actions.Add(new DashboardActionDto(
                "unpostedJournalEntries",
                unpostedEntries.Count,
                entryLineTotals.Sum(x => x.Debit),
                unpostedEntries.Count == 0 ? null : unpostedEntries.Min(e => e.DocumentDate)));
        }

        if (canViewPaymentOrders)
        {
            var paymentOrders = await dbContext.PaymentOrders
                .AsNoTracking()
                .Where(po => po.FiscalYearId == fiscalYear.Id
                          && (po.Status == PaymentOrderStatus.Submitted || po.Status == PaymentOrderStatus.Rejected))
                .Select(po => new { po.Status, po.AmountGross, po.PaymentOrderDate })
                .ToListAsync(cancellationToken);

            var pending = paymentOrders.Where(po => po.Status == PaymentOrderStatus.Submitted).ToList();
            actions.Add(new DashboardActionDto(
                "pendingPaymentOrders",
                pending.Count,
                pending.Sum(po => po.AmountGross),
                pending.Count == 0 ? null : pending.Min(po => po.PaymentOrderDate)));

            var rejected = paymentOrders.Where(po => po.Status == PaymentOrderStatus.Rejected).ToList();
            actions.Add(new DashboardActionDto(
                "rejectedPaymentOrders",
                rejected.Count,
                rejected.Sum(po => po.AmountGross),
                null));
        }

        if (canViewDisbursementRequests)
        {
            var requests = await dbContext.DisbursementRequests
                .AsNoTracking()
                .Where(r => r.FinancialYearId == fiscalYear.Id
                         && (r.Status == DisbursementRequestStatus.PendingApproval || r.Status == DisbursementRequestStatus.Rejected))
                .Select(r => new { r.Status, r.RequestedAmount, r.RequestDate })
                .ToListAsync(cancellationToken);

            var pending = requests.Where(r => r.Status == DisbursementRequestStatus.PendingApproval).ToList();
            actions.Add(new DashboardActionDto(
                "pendingDisbursementRequests",
                pending.Count,
                pending.Sum(r => r.RequestedAmount),
                pending.Count == 0 ? null : pending.Min(r => r.RequestDate)));

            var rejected = requests.Where(r => r.Status == DisbursementRequestStatus.Rejected).ToList();
            actions.Add(new DashboardActionDto(
                "rejectedDisbursementRequests",
                rejected.Count,
                rejected.Sum(r => r.RequestedAmount),
                null));
        }

        if (canViewReceiptVouchers)
        {
            var drafts = await dbContext.ReceiptVouchers
                .AsNoTracking()
                .Where(v => v.VoucherDate >= fiscalYear.StartDate
                         && v.VoucherDate <= fiscalYear.EndDate
                         && v.Status == ReceiptVoucherStatus.Draft)
                .Select(v => new { v.VoucherDate, Amount = v.Lines.Sum(l => l.Amount) })
                .ToListAsync(cancellationToken);

            actions.Add(new DashboardActionDto(
                "draftReceiptVouchers",
                drafts.Count,
                drafts.Sum(v => v.Amount),
                drafts.Count == 0 ? null : drafts.Min(v => v.VoucherDate)));
        }

        var canViewAnyAction = canViewJournalEntries
            || canViewPaymentOrders
            || canViewDisbursementRequests
            || canViewReceiptVouchers;

        // ── Financial control alerts ──────────────────────────────────
        var alerts = new List<DashboardAlertDto>();

        if (canViewJournalEntries)
        {
            var unbalanced = entryLineTotals.Where(x => x.Debit != x.Credit).ToList();
            alerts.Add(new DashboardAlertDto(
                "unbalancedJournalEntries",
                "review",
                unbalanced.Count,
                unbalanced.Sum(x => Math.Abs(x.Debit - x.Credit))));
        }

        if (canViewBudgets)
        {
            var overBudget = await ComputeOverBudgetAsync(fiscalYear, cancellationToken);
            alerts.Add(new DashboardAlertDto(
                "overBudgetAllocations",
                "critical",
                overBudget.Count,
                overBudget.Amount));
        }

        var canViewAnyAlert = canViewJournalEntries || canViewBudgets;

        // ── Charts ────────────────────────────────────────────────────
        DashboardMonthlyFlowSectionDto monthlyFlow;
        if (!canViewRevenue && !canViewBudget)
        {
            monthlyFlow = new DashboardMonthlyFlowSectionDto(DashboardDataState.NotPermitted, []);
        }
        else
        {
            var revenueByMonth = canViewRevenue
                ? await approvedRevenueLines
                    .GroupBy(l => l.ReceiptVoucher.VoucherDate.Month)
                    .Select(g => new { Month = g.Key, Amount = g.Sum(l => l.Amount) })
                    .ToDictionaryAsync(x => x.Month, x => x.Amount, cancellationToken)
                : null;

            var expenseByMonth = canViewBudget
                ? await dbContext.PaymentOrders
                    .AsNoTracking()
                    .Where(po => po.FiscalYearId == fiscalYear.Id
                              && ExecutedPaymentStatuses.Contains(po.Status)
                              && po.PaymentOrderDate <= asOfDate)
                    .GroupBy(po => po.PaymentOrderDate.Month)
                    .Select(g => new { Month = g.Key, Amount = g.Sum(po => po.AmountGross) })
                    .ToDictionaryAsync(x => x.Month, x => x.Amount, cancellationToken)
                : null;

            var points = Enumerable.Range(1, 12)
                .Select(month => new DashboardMonthlyFlowPointDto(
                    month,
                    revenueByMonth?.GetValueOrDefault(month),
                    expenseByMonth?.GetValueOrDefault(month)))
                .ToList();

            var hasFlow = points.Any(p => (p.Revenue ?? 0m) != 0m || (p.Expense ?? 0m) != 0m);
            monthlyFlow = new DashboardMonthlyFlowSectionDto(
                hasFlow ? DashboardDataState.Ok : DashboardDataState.Empty,
                points);
        }

        DashboardBudgetCategoriesSectionDto topBudgetCategories;
        if (budgetExecution is null)
        {
            topBudgetCategories = new DashboardBudgetCategoriesSectionDto(DashboardDataState.NotPermitted, []);
        }
        else if (budgetExecution.Totals.AppropriatedAmount <= 0m)
        {
            topBudgetCategories = new DashboardBudgetCategoriesSectionDto(DashboardDataState.NotConfigured, []);
        }
        else
        {
            var topItems = budgetExecution.Lines
                .Where(l => l.AppropriatedAmount > 0m)
                .OrderByDescending(l => l.AppropriatedAmount)
                .ThenBy(l => l.ItemCode)
                .Take(5)
                .Select(l => new DashboardBudgetCategoryDto(l.ItemCode, l.ItemName, l.AppropriatedAmount, l.PaidAmount))
                .ToList();

            topBudgetCategories = new DashboardBudgetCategoriesSectionDto(
                topItems.Count == 0 ? DashboardDataState.Empty : DashboardDataState.Ok,
                topItems);
        }

        // ── Recent operations ─────────────────────────────────────────
        DashboardRecentOperationsSectionDto recentOperations;
        if (!canViewJournalEntries)
        {
            recentOperations = new DashboardRecentOperationsSectionDto(DashboardDataState.NotPermitted, []);
        }
        else
        {
            var recent = await dbContext.JournalEntries
                .AsNoTracking()
                .Where(e => e.FiscalYearId == fiscalYear.Id && e.DocumentDate <= asOfDate)
                .OrderByDescending(e => e.DocumentDate)
                .ThenByDescending(e => e.Id)
                .Take(10)
                .Select(e => new { e.Id, e.EntryNumber, e.DocumentDate, e.Narration, e.EntryStatus })
                .ToListAsync(cancellationToken);

            var recentIds = recent.Select(e => e.Id).ToList();
            var recentTotals = recentIds.Count == 0
                ? new Dictionary<int, decimal>()
                : await dbContext.JournalEntryLines
                    .AsNoTracking()
                    .Where(l => recentIds.Contains(l.JournalEntryId))
                    .GroupBy(l => l.JournalEntryId)
                    .Select(g => new { JournalEntryId = g.Key, Debit = g.Sum(l => l.Debit) })
                    .ToDictionaryAsync(x => x.JournalEntryId, x => x.Debit, cancellationToken);

            var items = recent
                .Select(e => new DashboardRecentOperationDto(
                    e.Id,
                    e.EntryNumber,
                    e.DocumentDate,
                    e.Narration ?? string.Empty,
                    recentTotals.GetValueOrDefault(e.Id),
                    e.EntryStatus.ToString()))
                .ToList();

            recentOperations = new DashboardRecentOperationsSectionDto(
                items.Count == 0 ? DashboardDataState.Empty : DashboardDataState.Ok,
                items);
        }

        var baseCurrency = await dbContext.Currencies
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.IsBase, cancellationToken);

        var response = new FinanceDashboardResponse(
            new DashboardContextDto(
                fiscalYear.Id,
                string.IsNullOrWhiteSpace(fiscalYear.Name) ? fiscalYear.YearNumber.ToString() : fiscalYear.Name,
                fiscalYear.Status.ToString(),
                fiscalYear.IsClosed,
                selectedPeriod?.Id,
                selectedPeriod?.Name,
                asOfDate,
                baseCurrency?.Code ?? string.Empty,
                baseCurrency?.Symbol ?? string.Empty,
                DateTimeOffset.UtcNow,
                fiscalYears
                    .Select(fy => new DashboardFiscalYearOptionDto(
                        fy.Id,
                        string.IsNullOrWhiteSpace(fy.Name) ? fy.YearNumber.ToString() : fy.Name,
                        fy.YearNumber,
                        fy.Status.ToString(),
                        fy.IsClosed))
                    .ToList(),
                periods
                    .Select(p => new DashboardFiscalPeriodOptionDto(
                        p.Id,
                        p.PeriodNumber,
                        p.Name,
                        p.StartDate,
                        p.EndDate,
                        p.IsLockedForPosting))
                    .ToList()),
            new DashboardFinancialDto(
                cashBalance,
                revenueCollected,
                appropriatedAmount,
                encumberedAmount,
                paidAmount,
                availableAmount,
                executionPercent),
            new DashboardActionsSectionDto(
                !canViewAnyAction
                    ? DashboardDataState.NotPermitted
                    : actions.Any(a => a.Count > 0) ? DashboardDataState.Ok : DashboardDataState.Empty,
                actions),
            new DashboardAlertsSectionDto(
                !canViewAnyAlert
                    ? DashboardDataState.NotPermitted
                    : alerts.Any(a => a.Count > 0) ? DashboardDataState.Ok : DashboardDataState.Empty,
                alerts),
            monthlyFlow,
            topBudgetCategories,
            recentOperations);

        return Result<FinanceDashboardResponse>.Success(response);
    }

    private async Task<(int Count, decimal Amount)> ComputeOverBudgetAsync(
        FiscalYear fiscalYear,
        CancellationToken cancellationToken)
    {
        var allocations = await dbContext.BudgetItemAllocations
            .AsNoTracking()
            .Where(a => a.Budget.FiscalYearId == fiscalYear.Id
                     && a.Budget.Status != BudgetStatus.Cancelled
                     && a.ApprovedAmount.HasValue)
            .Select(a => new
            {
                ApprovedAmount = a.ApprovedAmount!.Value,
                AccountId = a.BudgetItem.AccountId,
                a.BudgetItemId,
                ItemAllowOverrun = a.BudgetItem.AllowOverrun,
                BudgetAllowOverrun = a.Budget.AllowOverrun,
                TypeAllowOverrun = a.Budget.BudgetType.AllowOverrun,
            })
            .ToListAsync(cancellationToken);

        if (allocations.Count == 0)
            return (0, 0m);

        var accountIds = allocations
            .Where(a => a.AccountId.HasValue)
            .Select(a => a.AccountId!.Value)
            .Distinct()
            .ToList();

        var actualByAccount = accountIds.Count == 0
            ? []
            : await dbContext.JournalEntryLines
                .AsNoTracking()
                .Where(l => accountIds.Contains(l.AccountId)
                         && l.JournalEntry.FiscalYearId == fiscalYear.Id
                         && l.JournalEntry.EntryStatus == EntryStatus.Posted
                         && l.JournalEntry.ReversalOfId == null)
                .GroupBy(l => l.AccountId)
                .Select(g => new { AccountId = g.Key, Amount = g.Sum(l => l.Debit - l.Credit) })
                .ToListAsync(cancellationToken);

        var actualLookup = actualByAccount.ToDictionary(x => x.AccountId, x => x.Amount);

        var budgetItemIds = allocations.Select(a => a.BudgetItemId).Distinct().ToList();

        var encumbranceByItem = await dbContext.EncumbranceLines
            .AsNoTracking()
            .Where(l => budgetItemIds.Contains(l.BudgetItemId)
                     && OpenEncumbranceStatuses.Contains(l.Encumbrance.Status)
                     && l.Encumbrance.ReversalOfId == null)
            .GroupBy(l => l.BudgetItemId)
            .Select(g => new { BudgetItemId = g.Key, Amount = g.Sum(l => l.Amount - l.LiquidatedAmount - l.CancelledAmount) })
            .ToListAsync(cancellationToken);

        var encumbranceLookup = encumbranceByItem.ToDictionary(x => x.BudgetItemId, x => x.Amount);

        var count = 0;
        var amount = 0m;

        foreach (var allocation in allocations)
        {
            var actualExpenditure = allocation.AccountId.HasValue
                ? actualLookup.GetValueOrDefault(allocation.AccountId.Value)
                : 0m;
            var outstandingEncumbrance = encumbranceLookup.GetValueOrDefault(allocation.BudgetItemId);
            var available = allocation.ApprovedAmount - actualExpenditure - outstandingEncumbrance;

            var allowOverrun = allocation.ItemAllowOverrun
                ?? allocation.BudgetAllowOverrun
                ?? allocation.TypeAllowOverrun;

            if (available < 0 && !allowOverrun)
            {
                count++;
                amount += -available;
            }
        }

        return (count, amount);
    }

    private async Task<bool> HasAsync(string permission)
        => user.Id is int userId && await identityService.AuthorizeAsync(userId, permission);
}
