using ERP_Government.Application.Common.Security;

namespace ERP_Government.Application.Dashboard.GetFinanceDashboard;

[Authorize(Policy = PermissionCodes.DashboardView)]
public record GetFinanceDashboardQuery : IRequest<Result<FinanceDashboardResponse>>
{
    public int? FiscalYearId { get; init; }
    public int? FiscalPeriodId { get; init; }
}

/// <summary>
/// Explicit state of every dashboard section. A null value never means "zero";
/// clients render each state differently (value, empty hint, permission hint,
/// configuration hint).
/// </summary>
public enum DashboardDataState
{
    Ok = 0,
    Empty = 1,
    NotPermitted = 2,
    NotConfigured = 3,
}

public record FinanceDashboardResponse(
    DashboardContextDto Context,
    DashboardFinancialDto Financial,
    DashboardActionsSectionDto Actions,
    DashboardAlertsSectionDto Alerts,
    DashboardMonthlyFlowSectionDto MonthlyFlow,
    DashboardBudgetCategoriesSectionDto TopBudgetCategories,
    DashboardRecentOperationsSectionDto RecentOperations);

public record DashboardContextDto(
    int FiscalYearId,
    string FiscalYearName,
    string FiscalYearStatus,
    bool IsClosed,
    int? FiscalPeriodId,
    string? FiscalPeriodName,
    DateOnly AsOfDate,
    string BaseCurrencyCode,
    string BaseCurrencySymbol,
    DateTimeOffset GeneratedAt,
    IReadOnlyList<DashboardFiscalYearOptionDto> FiscalYears,
    IReadOnlyList<DashboardFiscalPeriodOptionDto> FiscalPeriods);

public record DashboardFiscalYearOptionDto(
    int Id,
    string Name,
    int YearNumber,
    string Status,
    bool IsClosed);

public record DashboardFiscalPeriodOptionDto(
    int Id,
    int PeriodNumber,
    string Name,
    DateOnly StartDate,
    DateOnly EndDate,
    bool IsLockedForPosting);

public record DashboardMetricDto(decimal? Value, DashboardDataState State)
{
    public static DashboardMetricDto Ok(decimal value) => new(value, DashboardDataState.Ok);

    public static DashboardMetricDto Empty(decimal value = 0m) => new(value, DashboardDataState.Empty);

    public static DashboardMetricDto NotPermitted() => new(null, DashboardDataState.NotPermitted);

    public static DashboardMetricDto NotConfigured() => new(null, DashboardDataState.NotConfigured);
}

// ─── Financial KPIs ─────────────────────────────────────────────────
// Metric definitions:
// - CashBalance: sum of active bank accounts' live balances (opening balance +
//   net posted JournalEntryLines of their GL accounts; point in time).
// - RevenueCollected: approved receipt voucher lines with VoucherDate between
//   the fiscal year start and the selected period end (year-to-date).
// - Appropriated/Encumbered/Paid/Available/ExecutionPercent: budget execution
//   report totals (single source of truth). When a period is selected, Paid is
//   year-to-date through the period end while appropriations and outstanding
//   encumbrances remain annual stock values, so Available stays a true annual
//   remaining allowance.
public record DashboardFinancialDto(
    DashboardMetricDto CashBalance,
    DashboardMetricDto RevenueCollected,
    DashboardMetricDto AppropriatedAmount,
    DashboardMetricDto EncumberedAmount,
    DashboardMetricDto PaidAmount,
    DashboardMetricDto AvailableAmount,
    DashboardMetricDto ExecutionPercent);

public record DashboardActionsSectionDto(
    DashboardDataState State,
    IReadOnlyList<DashboardActionDto> Items);

public record DashboardAlertsSectionDto(
    DashboardDataState State,
    IReadOnlyList<DashboardAlertDto> Items);

public record DashboardMonthlyFlowSectionDto(
    DashboardDataState State,
    IReadOnlyList<DashboardMonthlyFlowPointDto> Points);

public record DashboardBudgetCategoriesSectionDto(
    DashboardDataState State,
    IReadOnlyList<DashboardBudgetCategoryDto> Items);

public record DashboardRecentOperationsSectionDto(
    DashboardDataState State,
    IReadOnlyList<DashboardRecentOperationDto> Items);

public record DashboardActionDto(
    string Key,
    int Count,
    decimal? Amount,
    DateOnly? OldestDate);

public record DashboardAlertDto(
    string Key,
    string Severity,
    int Count,
    decimal? Amount);

public record DashboardMonthlyFlowPointDto(
    int Month,
    decimal? Revenue,
    decimal? Expense);

public record DashboardBudgetCategoryDto(
    string ItemCode,
    string ItemName,
    decimal AppropriatedAmount,
    decimal PaidAmount);

public record DashboardRecentOperationDto(
    int Id,
    string EntryNumber,
    DateOnly DocumentDate,
    string Description,
    decimal Amount,
    string Status);
