using ERP_Government.Application.Common.Errors;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Assets.Services;

namespace ERP_Government.Application.Assets.Depreciation.Common;

/// <summary>
/// The units-of-production operands a caller supplies per asset for one run (FR-078).
/// </summary>
public sealed record DepreciationUnitsInput(
    int AssetId,
    decimal UnitsUsed,
    decimal RemainingUnitsBefore);

/// <summary>
/// One asset's fully evaluated charge: the effective window and the calculation
/// whose snapshots <c>RunDepreciation</c> persists as a line (FR-078…FR-083).
/// </summary>
internal sealed record DepreciationPlannedLine(
    Asset Asset,
    DateOnly CalculationFrom,
    DateOnly CalculationTo,
    DepreciationCalculationResult Calculation,
    decimal ResidualValue);

/// <summary>
/// The whole run's evaluation before anything is written: <see cref="SkippedCount"/>
/// assets that are out of scope of the charge, and the planned-but-unwritten lines.
/// A failure here means nothing may be persisted (plan-before-create).
/// </summary>
internal sealed record DepreciationPlan(
    int SkippedCount,
    IReadOnlyList<DepreciationPlannedLine> Planned);

/// <summary>
/// The single evaluation path shared by <c>RunDepreciation</c>,
/// <c>PreviewDepreciation</c>, and <c>PostDepreciation</c>: scope resolution,
/// eligibility and effective windows, the overlap refusal (FR-080), method inputs
/// (FR-078), and the depreciable-balance cap (FR-081) — all decided before the
/// caller creates or writes anything.
/// </summary>
internal static class DepreciationRunPlanner
{
    /// <param name="periodFrom">Inclusive start of the run's period window.</param>
    /// <param name="periodTo">Inclusive end of the run's period window.</param>
    /// <param name="scopeAssetGroupIds">
    /// Restrict the scope to these groups; <see langword="null"/> means every asset
    /// (the whole-estate run of FR-116).
    /// </param>
    /// <param name="excludeAssetOperationId">
    /// The run being extended: its own lines neither block it (FR-080) nor count as
    /// remaining work (FR-117). <see langword="null"/> for a new run.
    /// </param>
    public static async Task<Result<DepreciationPlan>> PlanAsync(
        IApplicationDbContext context,
        IAssetValuationService valuations,
        DateOnly periodFrom,
        DateOnly periodTo,
        IReadOnlyList<int>? scopeAssetGroupIds,
        int? excludeAssetOperationId,
        IReadOnlyList<DepreciationUnitsInput>? units,
        CancellationToken ct)
    {
        if (periodTo < periodFrom)
            return Result<DepreciationPlan>.Failure(
                ErrorCodes.Assets.DepreciationPeriodInvalid, ErrorCategory.BusinessRule,
                "تاريخ نهاية فترة الإهلاك يسبق تاريخ بدايتها.");

        var scopeQuery = context.Assets
            .Include(a => a.AssetGroup)
            .AsQueryable();

        if (scopeAssetGroupIds is { Count: > 0 })
            scopeQuery = scopeQuery.Where(a => scopeAssetGroupIds.Contains(a.AssetGroupId));

        var scope = await scopeQuery.OrderBy(a => a.Id).ToListAsync(ct);
        var scopeIds = scope.Select(a => a.Id).ToList();

        // FR-080: every other run's line for the same asset whose window shares a
        // day with this candidate's window. Cancelled and reversed runs block
        // nothing; the run being extended is excluded.
        var overlapRows = await context.AssetDepreciationLines
            .Where(l => (excludeAssetOperationId == null || l.AssetOperationId != excludeAssetOperationId)
                && l.AssetDepreciationRun!.AssetOperation!.Status != AssetOperationStatus.Cancelled
                && l.AssetDepreciationRun!.AssetOperation!.Status != AssetOperationStatus.Reversed)
            .Select(l => new { l.AssetId, l.CalculationFrom, l.CalculationTo })
            .ToListAsync(ct);
        var overlapByAsset = overlapRows
            .Where(r => scopeIds.Contains(r.AssetId))
            .GroupBy(r => r.AssetId)
            .ToDictionary(g => g.Key, g => g.ToList());

        // FR-117: the lines this run already carries are finished work — never
        // re-evaluated, never counted as skipped or remaining.
        var processed = excludeAssetOperationId is { } currentOperationId
            ? await context.AssetDepreciationLines
                .Where(l => l.AssetOperationId == currentOperationId)
                .Select(l => l.AssetId)
                .ToListAsync(ct)
            : [];
        var processedSet = processed.ToHashSet();

        var unitsByAsset = (units ?? [])
            .GroupBy(u => u.AssetId)
            .ToDictionary(g => g.Key, g => g.Last());

        var valuationsById = await valuations.GetValuesAsync(scopeIds, periodTo, ct);

        var planned = new List<DepreciationPlannedLine>();
        var skipped = 0;

        foreach (var asset in scope)
        {
            var valuation = valuationsById[asset.Id];

            // FR-083: ineligible or outside its own window means skip, never fail.
            if (!DepreciationEligibilityFilter.IsEligible(asset, valuation))
            {
                skipped++;
                continue;
            }

            var window = DepreciationEligibilityFilter.EffectiveWindow(asset, periodFrom, periodTo);
            if (window is null)
            {
                skipped++;
                continue;
            }

            if (processedSet.Contains(asset.Id))
                continue;

            if (overlapByAsset.TryGetValue(asset.Id, out var existing)
                && existing.Any(r => DepreciationEligibilityFilter.Overlaps(
                    window.Value.From, window.Value.To, r.CalculationFrom, r.CalculationTo)))
                return Result<DepreciationPlan>.Failure(
                    ErrorCodes.Assets.DepreciationOverlappingPeriod, ErrorCategory.BusinessRule,
                    $"يوجد إهلاك مسجل للأصل {asset.Code} خلال فترة متداخلة مع الفترة المحددة.",
                    nameof(AssetDepreciationLine.AssetId));

            var method = asset.AssetGroup!.DepreciationMethod;
            var inputs = BuildInputs(asset, window.Value.From, method, unitsByAsset);
            if (!DepreciationCalculator.HasRequiredInputs(method, inputs))
                return Result<DepreciationPlan>.Failure(
                    ErrorCodes.Assets.DepreciationMethodInputMissing, ErrorCategory.BusinessRule,
                    $"مدخلات طريقة {method} المختارة غير مكتملة للأصل {asset.Code}.",
                    nameof(AssetDepreciationLine.AssetId));

            var residual = DepreciationCalculator.CalculateResidualValue(
                asset, valuation.GrossRegistrationAmount + valuation.NetCostAddition);

            var calculation = DepreciationCalculator.Calculate(new DepreciationCalculationRequest(
                Method: method,
                CalculationFrom: window.Value.From,
                CalculationTo: window.Value.To,
                CarryingAmountBefore: valuation.CurrentValue,
                AccumulatedDepreciationBefore: valuation.AccumulatedDepreciation,
                ResidualValue: residual,
                Inputs: inputs));

            // FR-081: refuse the whole run rather than clamp the charge.
            if (calculation.ExceedsBalance)
                return Result<DepreciationPlan>.Failure(
                    ErrorCodes.Assets.DepreciationExceedsBalance, ErrorCategory.BusinessRule,
                    $"مبلغ الإهلاك المحسوب للأصل {asset.Code} يتجاوز الرصيد القابل للاهلاك.",
                    nameof(AssetDepreciationLine.Amount));

            planned.Add(new DepreciationPlannedLine(
                asset, window.Value.From, window.Value.To, calculation, residual));
        }

        return Result<DepreciationPlan>.Success(new DepreciationPlan(skipped, planned));
    }

    /// <summary>
    /// The operands of the selected method only — a missing units row or a missing
    /// group rate surfaces through <c>HasRequiredInputs</c>, never as a guess.
    /// </summary>
    private static DepreciationMethodInputs BuildInputs(
        Asset asset,
        DateOnly from,
        AssetDepreciationMethod method,
        IReadOnlyDictionary<int, DepreciationUnitsInput> unitsByAsset) =>
        method switch
        {
            AssetDepreciationMethod.StraightLine =>
                new DepreciationMethodInputs(
                    RemainingLifeMonths: DepreciationCalculator.RemainingLifeMonths(asset, from)),

            AssetDepreciationMethod.DecliningBalance =>
                new DepreciationMethodInputs(
                    DepreciationRate: asset.AssetGroup?.DepreciationRate),

            AssetDepreciationMethod.UnitsOfProduction when unitsByAsset.TryGetValue(asset.Id, out var input) =>
                new DepreciationMethodInputs(
                    UnitsUsed: input.UnitsUsed,
                    RemainingUnitsBefore: input.RemainingUnitsBefore),

            _ => new DepreciationMethodInputs()
        };
}
