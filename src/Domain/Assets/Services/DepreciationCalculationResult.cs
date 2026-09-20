namespace ERP_Government.Domain.Assets.Services;

public record DepreciationCalculationResult(
    string Method,
    decimal Rate,
    int PeriodNumber,
    int? TotalPeriods,
    decimal DepreciationBase,
    decimal ResidualValue,
    decimal OpeningBookValue,
    decimal OpeningAccumulatedDepreciation,
    decimal Amount,
    decimal ClosingAccumulatedDepreciation,
    decimal ClosingBookValue);
