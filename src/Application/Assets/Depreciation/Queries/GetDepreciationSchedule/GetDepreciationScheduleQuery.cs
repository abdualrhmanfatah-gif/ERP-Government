using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Assets.Services;

namespace ERP_Government.Application.Assets.Depreciation.Queries.GetDepreciationSchedule;

/// <summary>
/// The per-asset depreciation schedule as of a date (T119): the policy in force,
/// the valuation the schedule continues from, and one period per policy month
/// until the stop date. Nothing here is persisted — a schedule is a projection,
/// never a ledger fact (FR-005, research D14).
/// </summary>
[Authorize(Policy = PermissionCodes.AssetDepreciationView)]
public record GetDepreciationScheduleQuery(
    int AssetId,
    DateOnly? AsOfDate = null) : IRequest<Result<DepreciationScheduleResponse>>;

public record DepreciationScheduleResponse(
    int AssetId,
    string AssetCode,
    string AssetName,
    DateOnly AsOfDate,
    AssetDepreciationMethod Method,
    int? UsefulLifeYears,
    DateOnly? PolicyStart,
    DateOnly? PolicyStop,
    decimal ResidualValue,
    decimal CarryingAmountAsOf,
    decimal AccumulatedDepreciationAsOf,
    bool IsFullyDepreciated,
    IReadOnlyList<DepreciationSchedulePeriod> Periods);

/// <summary>
/// One projected month. <see cref="Amount"/> is <see langword="null"/> when the
/// method's inputs for that month are unknown at query time (units of production,
/// or a declining-balance group without a rate) — a fabricated figure would be
/// indistinguishable from a real projection (research D14).
/// </summary>
public record DepreciationSchedulePeriod(
    DateOnly PeriodFrom,
    DateOnly PeriodTo,
    decimal? Amount);

public class GetDepreciationScheduleQueryHandler(
    IApplicationDbContext context,
    IAssetValuationService valuations) : IRequestHandler<GetDepreciationScheduleQuery, Result<DepreciationScheduleResponse>>
{
    /// <summary>Generous cap on projected months; a 100-year life needs 1200.</summary>
    private const int MaxPeriods = 1300;

    public async Task<Result<DepreciationScheduleResponse>> Handle(
        GetDepreciationScheduleQuery request, CancellationToken cancellationToken)
    {
        var asset = await context.Assets
            .Include(a => a.AssetGroup)
            .FirstOrDefaultAsync(a => a.Id == request.AssetId, cancellationToken);

        if (asset is null)
            return Result<DepreciationScheduleResponse>.Failure(
                ErrorCodes.Assets.AssetNotFound, ErrorCategory.NotFound,
                "الأصل غير موجود.");

        var asOf = request.AsOfDate ?? DateOnly.FromDateTime(DateTime.UtcNow);
        var valuation = await valuations.GetValueAsync(asset.Id, asOf, cancellationToken);

        var lifeYears = asset.UsefulLifeYears ?? asset.AssetGroup?.DefaultUsefulLifeYears;
        var policyStart = asset.DepreciationStartDate ?? asset.AvailableForUseDate;
        var policyStop = policyStart is { } start && lifeYears is > 0
            ? DepreciationCalculator.StopDate(start, lifeYears.Value)
            : (DateOnly?)null;
        var residual = DepreciationCalculator.CalculateResidualValue(
            asset, valuation.GrossRegistrationAmount + valuation.NetCostAddition);
        var method = asset.AssetGroup?.DepreciationMethod ?? AssetDepreciationMethod.StraightLine;

        var periods = BuildPeriods(asset, method, asOf, policyStart, policyStop, residual, valuation);

        return Result<DepreciationScheduleResponse>.Success(new DepreciationScheduleResponse(
            AssetId: asset.Id,
            AssetCode: asset.Code,
            AssetName: asset.Name,
            AsOfDate: asOf,
            Method: method,
            UsefulLifeYears: lifeYears,
            PolicyStart: policyStart,
            PolicyStop: policyStop,
            ResidualValue: residual,
            CarryingAmountAsOf: valuation.CurrentValue,
            AccumulatedDepreciationAsOf: valuation.AccumulatedDepreciation,
            IsFullyDepreciated: DepreciationCalculator.IsFullyDepreciated(asset, valuation),
            Periods: periods));
    }

    private static IReadOnlyList<DepreciationSchedulePeriod> BuildPeriods(
        Asset asset,
        AssetDepreciationMethod method,
        DateOnly asOf,
        DateOnly? policyStart,
        DateOnly? policyStop,
        decimal residual,
        AssetValuation valuation)
    {
        if (policyStart is not { } start || policyStop is not { } stop || asOf > stop)
            return [];

        var cursor = asOf > start ? asOf : start;
        var carrying = valuation.CurrentValue;
        var periods = new List<DepreciationSchedulePeriod>();

        while (cursor <= stop && periods.Count < MaxPeriods)
        {
            var periodTo = cursor.AddMonths(1).AddDays(-1);
            if (periodTo > stop)
                periodTo = stop;

            var balance = carrying - residual;
            if (balance <= 0m)
                break;

            decimal? amount = method switch
            {
                AssetDepreciationMethod.StraightLine => StraightLineAmount(asset, cursor, periodTo, balance),
                AssetDepreciationMethod.DecliningBalance => DecliningBalanceAmount(
                    asset, cursor, periodTo, carrying, balance),
                _ => null
            };

            periods.Add(new DepreciationSchedulePeriod(cursor, periodTo, amount));

            if (amount is { } charge)
                carrying -= charge;

            cursor = periodTo.AddDays(1);
        }

        return periods;
    }

    private static decimal? StraightLineAmount(
        Asset asset, DateOnly from, DateOnly to, decimal balance)
    {
        var remaining = DepreciationCalculator.RemainingLifeMonths(asset, from);
        if (remaining is null or <= 0m)
            return null;

        var charge = Math.Round(
            balance * DepreciationCalculator.MonthsBetween(from, to) / remaining.Value,
            2, MidpointRounding.AwayFromZero);
        return Math.Min(charge, balance);
    }

    private static decimal? DecliningBalanceAmount(
        Asset asset, DateOnly from, DateOnly to, decimal carrying, decimal balance)
    {
        var rate = asset.AssetGroup?.DepreciationRate;
        if (rate is null)
            return null;

        var charge = Math.Round(
            carrying * rate.Value * DepreciationCalculator.MonthsBetween(from, to) / 12m,
            2, MidpointRounding.AwayFromZero);
        return Math.Min(charge, balance);
    }
}
