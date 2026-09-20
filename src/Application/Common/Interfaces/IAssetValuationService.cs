namespace ERP_Government.Application.Common.Interfaces;

public interface IAssetValuationService
{
    Task<AssetValuation> GetValueAsync(int assetId, DateOnly? asOfDate = null, CancellationToken ct = default);
    Task<IReadOnlyDictionary<int, AssetValuation>> GetValuesAsync(IReadOnlyList<int> assetIds, DateOnly? asOfDate = null, CancellationToken ct = default);
}

public record AssetValuation(
    decimal AccumulatedDepreciation,
    decimal CurrentValue,
    bool IsFullyDepreciated);
