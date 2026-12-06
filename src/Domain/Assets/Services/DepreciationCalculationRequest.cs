using ERP_Government.Domain.Assets.Enums;

namespace ERP_Government.Domain.Assets.Services;

/// <summary>
/// The inputs of one depreciation calculation (FR-078): only the members belonging
/// to the selected method are read, and <see cref="DepreciationCalculator.HasRequiredInputs"/>
/// decides whether they are present.
/// </summary>
/// <param name="RemainingLifeMonths">Straight line: months of life left at the window start.</param>
/// <param name="DepreciationRate">Declining balance: the rate per year.</param>
/// <param name="UnitsUsed">Units of production: units consumed inside this window.</param>
/// <param name="RemainingUnitsBefore">
/// Units of production: units still to consume before this window, this window's
/// usage included.
/// </param>
public sealed record DepreciationMethodInputs(
    decimal? RemainingLifeMonths = null,
    decimal? DepreciationRate = null,
    decimal? UnitsUsed = null,
    decimal? RemainingUnitsBefore = null);

/// <summary>
/// One depreciation calculation: the effective per-asset window, the snapshots it
/// is computed from, and the method inputs of the run (FR-078).
/// </summary>
public sealed record DepreciationCalculationRequest(
    AssetDepreciationMethod Method,
    DateOnly CalculationFrom,
    DateOnly CalculationTo,
    decimal CarryingAmountBefore,
    decimal AccumulatedDepreciationBefore,
    decimal ResidualValue,
    DepreciationMethodInputs Inputs,
    AssetProrationConvention ProrationConvention = AssetProrationConvention.Monthly);
