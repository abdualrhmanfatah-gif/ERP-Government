using ERP_Government.Domain.Assets.Enums;

namespace ERP_Government.Domain.Assets.Services;

/// <summary>
/// The outcome of one depreciation calculation: the snapshot the line persists
/// (FR-078, FR-082), the approved <see cref="Amount"/>, and whether that amount
/// would pass the depreciable balance (FR-081).
/// </summary>
/// <param name="DepreciableBalance">
/// The carrying amount net of residual the charge is capped by
/// (<c>max(0, CarryingAmountBefore − ResidualValue)</c>).
/// </param>
/// <param name="Amount">The computed charge, rounded to two decimals, never negative.</param>
/// <param name="ExceedsBalance">
/// <see langword="true"/> when the computed amount is greater than
/// <see cref="DepreciableBalance"/>; the run refuses the line instead of clamping it
/// (FR-081, <c>Assets.DepreciationExceedsBalance</c>).
/// </param>
public record DepreciationCalculationResult(
    AssetDepreciationMethod Method,
    DateOnly CalculationFrom,
    DateOnly CalculationTo,
    decimal CarryingAmountBefore,
    decimal AccumulatedDepreciationBefore,
    decimal ResidualValue,
    decimal? RemainingLifeMonths,
    decimal? DepreciationRate,
    decimal? UnitsUsed,
    decimal? RemainingUnitsBefore,
    AssetProrationConvention ProrationConvention,
    decimal DepreciableBalance,
    decimal Amount,
    bool ExceedsBalance);
