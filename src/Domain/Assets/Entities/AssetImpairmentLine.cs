using ERP_Government.Domain.Common;

namespace ERP_Government.Domain.Assets.Entities;

/// <summary>
/// One asset's loss or recovery inside an impairment operation (FR-071,
/// data-model §9.2). The carrying amount never goes negative, a recovery always
/// carries its ceiling, and the ceiling bounds the value <em>after</em> the
/// recovery (FR-073, FR-075, research D22). A recovery is a new event, never a
/// cancellation of executed history (FR-072), and the reason is mandatory
/// (FR-076).
/// </summary>
public class AssetImpairmentLine : BaseEntity<int>
{
    public int AssetOperationId { get; set; }

    /// <summary>Unique with the operation.</summary>
    public int LineNumber { get; set; }

    public int AssetId { get; set; }

    /// <summary>Snapshot: carrying amount before this movement.</summary>
    public decimal CarryingAmountBefore { get; set; }

    /// <summary>Snapshot: accumulated impairment before this movement.</summary>
    public decimal AccumulatedImpairmentBefore { get; set; }

    /// <summary>The assessed recoverable amount of the asset.</summary>
    public decimal RecoverableAmount { get; set; }

    /// <summary>The recognised loss or recovery; always positive — the direction
    /// comes from the header's <see cref="AssetImpairment.ImpairmentAction"/>.</summary>
    public decimal Amount { get; set; }

    public decimal CarryingAmountAfter { get; set; }

    /// <summary>Mandatory on every recovery line; never on a recognition (FR-075).</summary>
    public decimal? RecoveryCeiling { get; set; }

    /// <summary>Signed effect on the revaluation reserve (FR-074).</summary>
    public decimal ReserveImpact { get; set; }

    /// <summary>Signed effect on surplus or deficit (FR-074).</summary>
    public decimal SurplusDeficitImpact { get; set; }

    /// <summary>Nonblank on every line (FR-076).</summary>
    public string Reason { get; set; } = string.Empty;

    public string? Notes { get; set; }

    public byte[] RowVersion { get; set; } = [];

    public AssetImpairment? AssetImpairment { get; set; }

    public Asset? Asset { get; set; }
}
