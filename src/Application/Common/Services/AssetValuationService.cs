using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Domain.Assets.Enums;
using Microsoft.EntityFrameworkCore;

namespace ERP_Government.Application.Common.Services;

public class AssetValuationService(IApplicationDbContext context) : IAssetValuationService
{
    public async Task<AssetValuation> GetValueAsync(int assetId, DateOnly? asOfDate = null, CancellationToken ct = default)
    {
        var values = await GetValuesAsync([assetId], asOfDate, ct);
        return values.TryGetValue(assetId, out var v) ? v : new AssetValuation(0, 0, false);
    }

    public async Task<IReadOnlyDictionary<int, AssetValuation>> GetValuesAsync(
        IReadOnlyList<int> assetIds, DateOnly? asOfDate = null, CancellationToken ct = default)
    {
        if (assetIds.Count == 0)
            return new Dictionary<int, AssetValuation>();

        var assets = await context.Assets
            .Include(a => a.AssetGroup)
            .Where(a => assetIds.Contains(a.Id))
            .ToDictionaryAsync(a => a.Id, ct);

        var accumulatedByAsset = await context.DepreciationScheduleLines
            .Where(s => assetIds.Contains(s.AssetId)
                && s.DepreciationRun!.Status == AssetDepreciationRunStatus.Posted
                && (asOfDate == null || s.DepreciationDate <= asOfDate.Value))
            .GroupBy(s => s.AssetId)
            .Select(g => new { AssetId = g.Key, Total = g.Sum(s => s.Amount) })
            .ToDictionaryAsync(x => x.AssetId, x => x.Total, ct);

        var revaluationByAsset = await context.AssetRevaluationDetails
            .Where(d => assetIds.Contains(d.AssetTransaction!.AssetId)
                && d.AssetTransaction.Status == AssetTransactionStatus.Posted
                && (asOfDate == null || d.AssetTransaction.TransactionDate <= asOfDate.Value))
            .GroupBy(d => d.AssetTransaction!.AssetId)
            .Select(g => new { AssetId = g.Key, Total = g.Sum(d => d.RevaluationAmount) ?? 0m })
            .ToDictionaryAsync(x => x.AssetId, x => x.Total, ct);

        var impairmentByAsset = await context.AssetImpairmentDetails
            .Where(d => assetIds.Contains(d.AssetTransaction!.AssetId)
                && d.AssetTransaction.Status == AssetTransactionStatus.Posted
                && (asOfDate == null || d.AssetTransaction.TransactionDate <= asOfDate.Value))
            .GroupBy(d => d.AssetTransaction!.AssetId)
            .Select(g => new { AssetId = g.Key, Total = g.Sum(d => d.LossAmount) })
            .ToDictionaryAsync(x => x.AssetId, x => x.Total, ct);

        var result = new Dictionary<int, AssetValuation>();
        foreach (var assetId in assetIds)
        {
            if (!assets.TryGetValue(assetId, out var asset))
                continue;

            var accumulatedDepreciation = accumulatedByAsset.GetValueOrDefault(assetId);
            var netRevaluation = revaluationByAsset.GetValueOrDefault(assetId);
            var netImpairment = impairmentByAsset.GetValueOrDefault(assetId);

            var currentValue = asset.OriginalValue + netRevaluation - netImpairment - accumulatedDepreciation;
            var residualPercentage = asset.AssetGroup?.ResidualValuePercentage ?? 0;
            var residualValue = Math.Round(asset.OriginalValue * residualPercentage / 100, 2);
            var isFullyDepreciated = accumulatedDepreciation >= (asset.OriginalValue - residualValue);

            result[assetId] = new AssetValuation(accumulatedDepreciation, currentValue, isFullyDepreciated);
        }

        return result;
    }
}
