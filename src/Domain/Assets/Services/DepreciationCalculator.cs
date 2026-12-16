using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Common;

namespace ERP_Government.Domain.Assets.Services;

/// <summary>
/// The arithmetic of one depreciation charge: the three methods, the proration
/// convention, the depreciable-balance cap, and the date helpers the effective
/// window is built from (FR-078…FR-081).
/// </summary>
public static class DepreciationCalculator
{
    /// <summary>
    /// Whether the inputs the selected method needs are present and sane (FR-078);
    /// members of the other methods are never consulted.
    /// </summary>
    public static bool HasRequiredInputs(AssetDepreciationMethod method, DepreciationMethodInputs inputs) =>
        method switch
        {
            AssetDepreciationMethod.StraightLine => inputs.RemainingLifeMonths is > 0m,
            AssetDepreciationMethod.DecliningBalance => inputs.DepreciationRate is >= 0m,
            AssetDepreciationMethod.UnitsOfProduction =>
                inputs.UnitsUsed is >= 0m && inputs.RemainingUnitsBefore is > 0m,
            _ => false
        };

    /// <summary>
    /// Computes one charge. Throws when the method's inputs are missing rather than
    /// inventing a value, and never returns a negative amount.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// The inputs of <paramref name="request"/>'s method are not present (FR-078).
    /// </exception>
    /// <exception cref="ArgumentException">
    /// The calculation window ends before it starts.
    /// </exception>
    public static DepreciationCalculationResult Calculate(DepreciationCalculationRequest request)
    {
        if (request.CalculationTo < request.CalculationFrom)
            throw new ArgumentException(
                "The calculation window ends before it starts.",
                nameof(request));

        if (!HasRequiredInputs(request.Method, request.Inputs))
            throw new InvalidOperationException(
                $"{request.Method} requires its own method inputs.");

        var balance = DepreciableBalance(request.CarryingAmountBefore, request.ResidualValue);
        var raw = ComputeRawAmount(request);
        var amount = Math.Max(0m, Math.Round(raw, 2, MidpointRounding.AwayFromZero));
        var exceeds = amount > Math.Round(balance, 2, MidpointRounding.AwayFromZero);

        return new DepreciationCalculationResult(
            Method: request.Method,
            CalculationFrom: request.CalculationFrom,
            CalculationTo: request.CalculationTo,
            CarryingAmountBefore: request.CarryingAmountBefore,
            AccumulatedDepreciationBefore: request.AccumulatedDepreciationBefore,
            ResidualValue: request.ResidualValue,
            RemainingLifeMonths: request.Inputs.RemainingLifeMonths,
            DepreciationRate: request.Inputs.DepreciationRate,
            UnitsUsed: request.Inputs.UnitsUsed,
            RemainingUnitsBefore: request.Inputs.RemainingUnitsBefore,
            ProrationConvention: request.ProrationConvention,
            DepreciableBalance: balance,
            Amount: amount,
            ExceedsBalance: exceeds);
    }

    /// <summary>The carrying amount net of residual value the charge is capped by (FR-081).</summary>
    public static decimal DepreciableBalance(decimal carryingAmountBefore, decimal residualValue) =>
        Math.Max(0m, carryingAmountBefore - residualValue);

    /// <summary>
    /// The months a window covers: month-anniversaries plus a partial trailing
    /// month, counting any non-empty window as at least one month.
    /// </summary>
    public static int MonthsBetween(DateOnly from, DateOnly to)
    {
        if (to < from)
            return 0;

        var complete = (to.Year - from.Year) * 12 + (to.Month - from.Month);
        var anniversary = from.AddMonths(complete);
        if (anniversary > to)
        {
            complete--;
            anniversary = from.AddMonths(complete);
        }

        var months = complete + (to > anniversary ? 1 : 0);
        return Math.Max(months, 1);
    }

    /// <summary>
    /// The policy stop date: the day before the useful life ends, so a window that
    /// spans the whole life counts exactly <c>lifeYears × 12</c> months (FR-079).
    /// </summary>
    public static DateOnly StopDate(DateOnly start, int lifeYears) =>
        lifeYears <= 0
            ? start.AddDays(-1)
            : start.AddMonths(lifeYears * 12).AddDays(-1);

    /// <summary>
    /// The straight-line input: months of life left from the window start (clamped
    /// to the policy start) to the stop date, or <see langword="null"/> when no
    /// useful life is configured (FR-079).
    /// </summary>
    public static decimal? RemainingLifeMonths(Asset asset, DateOnly from)
    {
        var lifeYears = asset.UsefulLifeYears ?? asset.AssetGroup?.DefaultUsefulLifeYears;
        if (lifeYears is null or <= 0)
            return null;

        var start = asset.DepreciationStartDate ?? asset.AvailableForUseDate;
        if (start is null)
            return null;

        var effectiveFrom = from > start.Value ? from : start.Value;
        var stop = StopDate(start.Value, lifeYears.Value);
        if (effectiveFrom > stop)
            return 0m;

        return MonthsBetween(effectiveFrom, stop);
    }

    public static decimal CalculateResidualValue(Asset asset, decimal grossRegistrationAmount)
    {
        var residualPercentage = asset.AssetGroup?.ResidualValuePercentage ?? 0;
        return Math.Round(grossRegistrationAmount * residualPercentage / 100, 2);
    }

    public static bool IsFullyDepreciated(Asset asset, AssetValuation valuation)
    {
        // DEP-043: إضافات التكلفة ترفع القاعدة القابلة للإهلاك مثل تكلفة الإثبات.
        var gross = valuation.GrossRegistrationAmount + valuation.NetCostAddition;
        var residualValue = CalculateResidualValue(asset, gross);
        return valuation.AccumulatedDepreciation >= gross - residualValue;
    }

    private static decimal ComputeRawAmount(DepreciationCalculationRequest request) =>
        request.Method switch
        {
            AssetDepreciationMethod.StraightLine =>
                (request.CarryingAmountBefore - request.ResidualValue)
                * ProrationFactor(request, request.Inputs.RemainingLifeMonths!.Value),

            AssetDepreciationMethod.DecliningBalance =>
                request.CarryingAmountBefore
                * request.Inputs.DepreciationRate!.Value
                * ProrationFactor(request, 12m),

            AssetDepreciationMethod.UnitsOfProduction =>
                (request.CarryingAmountBefore - request.ResidualValue)
                * request.Inputs.UnitsUsed!.Value
                / request.Inputs.RemainingUnitsBefore!.Value,

            _ => 0m
        };

    /// <summary>
    /// The share of the window inside one full period: months over the remaining
    /// life (straight line) or over a year (declining balance).
    /// <see cref="AssetProrationConvention.None"/> charges the whole period at once;
    /// units of production prorate by units and take no time factor.
    /// </summary>
    private static decimal ProrationFactor(DepreciationCalculationRequest request, decimal denominator)
    {
        var numerator = request.ProrationConvention switch
        {
            AssetProrationConvention.None => denominator,
            AssetProrationConvention.Daily =>
                (request.CalculationTo.DayNumber - request.CalculationFrom.DayNumber + 1) * 12m / 365.25m,
            _ => MonthsBetween(request.CalculationFrom, request.CalculationTo)
        };

        return numerator / denominator;
    }
}
