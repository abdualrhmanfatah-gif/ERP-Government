using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Common;

namespace ERP_Government.Domain.Assets.Entities;

/// <summary>
/// One approved depreciation charge for one asset (FR-078, data-model §10.2):
/// the method actually applied, its inputs, the before-snapshots, and the amount —
/// historical facts that are never rewritten when settings change (FR-082).
/// </summary>
public class AssetDepreciationLine : BaseEntity<int>
{
    public int AssetOperationId { get; set; }

    /// <summary>Unique with the operation.</summary>
    public int LineNumber { get; set; }

    public int AssetId { get; set; }

    /// <summary>The method actually applied to this asset.</summary>
    public AssetDepreciationMethod Method { get; set; }

    /// <summary>The effective per-asset window inside the run's period (FR-079).</summary>
    public DateOnly CalculationFrom { get; set; }

    public DateOnly CalculationTo { get; set; }

    /// <summary>Snapshot: carrying amount before this charge.</summary>
    public decimal CarryingAmountBefore { get; set; }

    /// <summary>Snapshot: accumulated depreciation before this charge.</summary>
    public decimal AccumulatedDepreciationBefore { get; set; }

    /// <summary>Snapshot: the residual value estimate in force for the charge.</summary>
    public decimal ResidualValue { get; set; }

    /// <summary>Straight line only (FR-078).</summary>
    public decimal? RemainingLifeMonths { get; set; }

    /// <summary>Declining balance only (FR-078).</summary>
    public decimal? DepreciationRate { get; set; }

    /// <summary>Units of production only (FR-078).</summary>
    public decimal? UnitsUsed { get; set; }

    /// <summary>Units of production only (FR-078).</summary>
    public decimal? RemainingUnitsBefore { get; set; }

    /// <summary>The approved proration convention of the charge.</summary>
    public AssetProrationConvention ProrationConvention { get; set; }

    /// <summary>The approved financial fact, never negative (FR-081).</summary>
    public decimal Amount { get; set; }

    public string? Notes { get; set; }

    public byte[] RowVersion { get; set; } = [];

    public AssetDepreciationRun? AssetDepreciationRun { get; set; }
    public Asset? Asset { get; set; }
}
