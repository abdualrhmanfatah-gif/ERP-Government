using ERP_Government.Domain.Common;

namespace ERP_Government.Application.Common.Interfaces;

public interface IAssetValuationService
{
    Task<AssetValuation> GetValueAsync(int assetId, DateOnly? asOfDate = null, CancellationToken ct = default);
    Task<IReadOnlyDictionary<int, AssetValuation>> GetValuesAsync(IReadOnlyList<int> assetIds, DateOnly? asOfDate = null, CancellationToken ct = default);

    /// <summary>
    /// The recovery ceiling derived from the asset's recorded history: the
    /// carrying value the asset holds without the accumulated impairment —
    /// <c>Gross + NetRevaluation − AccumulatedDepreciation</c>. A recovered value
    /// may never reach past it (FR-073, FR-075a, D22); the derivation lives
    /// server-side, never on the caller's stated ceiling (R23).
    /// </summary>
    Task<decimal> GetRecoveryCeilingAsync(int assetId, DateOnly? asOfDate = null, CancellationToken ct = default);
}
