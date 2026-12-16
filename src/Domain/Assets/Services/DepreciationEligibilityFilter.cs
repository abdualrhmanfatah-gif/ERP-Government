using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Common;

namespace ERP_Government.Domain.Assets.Services;

public static class DepreciationEligibilityFilter
{
    public static bool IsEligible(Asset asset, AssetValuation valuation)
    {
        if (asset.Status != AssetAssetStatus.Active) return false;
        if (!asset.IsActive) return false;
        if (asset.AssetGroup is null || !asset.AssetGroup.IsActive || !asset.AssetGroup.IsDepreciable) return false;
        var usefulLife = asset.UsefulLifeYears ?? asset.AssetGroup.DefaultUsefulLifeYears;
        if (usefulLife is null or <= 0) return false;
        if (valuation.GrossRegistrationAmount + valuation.NetCostAddition <= 0) return false;
        return !DepreciationCalculator.IsFullyDepreciated(asset, valuation);
    }

    /// <summary>
    /// The window the asset is actually depreciated inside the run's period: from
    /// the later of the period start and the policy start (which itself never sits
    /// before the ready-for-use date), to the earlier of the period end and the
    /// policy stop date (FR-079). <see langword="null"/> means the asset is skipped
    /// for this run instead of failing it (FR-083).
    /// </summary>
    public static (DateOnly From, DateOnly To)? EffectiveWindow(
        Asset asset, DateOnly periodFrom, DateOnly periodTo)
    {
        if (asset.AvailableForUseDate is not { } ready)
            return null;

        var lifeYears = asset.UsefulLifeYears ?? asset.AssetGroup?.DefaultUsefulLifeYears;
        if (lifeYears is null or <= 0)
            return null;

        var start = asset.DepreciationStartDate ?? ready;
        var stop = DepreciationCalculator.StopDate(start, lifeYears.Value);

        var from = periodFrom > start ? periodFrom : start;
        var to = periodTo < stop ? periodTo : stop;

        return from <= to ? (From: from, To: to) : null;
    }

    /// <summary>Two effective windows overlap when they share at least one day (FR-080).</summary>
    public static bool Overlaps(DateOnly aFrom, DateOnly aTo, DateOnly bFrom, DateOnly bTo) =>
        aFrom <= bTo && bFrom <= aTo;
}
