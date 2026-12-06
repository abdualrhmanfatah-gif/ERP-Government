using ERP_Government.Domain.Common;

namespace ERP_Government.Domain.Assets.Entities;

/// <summary>
/// One asset's before/after snapshot inside a revaluation (FR-066, data-model
/// §8.2): both identities hold — <c>Book = Gross − AccumDep − AccumImp</c> before
/// and after, and <c>RevaluationAmount = New − Old</c> — while the reserve and
/// surplus/deficit split records the approved policy's effect (FR-067, FR-068).
/// Historical depreciation is never recomputed from the new value (FR-069).
/// </summary>
public class AssetRevaluationLine : BaseEntity<int>
{
    public int AssetOperationId { get; set; }

    /// <summary>Unique with the operation.</summary>
    public int LineNumber { get; set; }

    public int AssetId { get; set; }

    public decimal OldGrossAmount { get; set; }

    public decimal OldAccumulatedDepreciation { get; set; }

    public decimal OldAccumulatedImpairment { get; set; }

    public decimal OldBookValue { get; set; }

    public decimal NewGrossAmount { get; set; }

    public decimal NewAccumulatedDepreciation { get; set; }

    public decimal NewAccumulatedImpairment { get; set; }

    public decimal NewBookValue { get; set; }

    /// <summary>Signed: <c>NewBookValue − OldBookValue</c> (FR-067).</summary>
    public decimal RevaluationAmount { get; set; }

    /// <summary>Signed effect on the revaluation reserve (FR-068).</summary>
    public decimal ReserveImpact { get; set; }

    /// <summary>Signed effect on surplus or deficit (FR-068).</summary>
    public decimal SurplusDeficitImpact { get; set; }

    public string? Notes { get; set; }

    public byte[] RowVersion { get; set; } = [];

    public AssetRevaluation? AssetRevaluation { get; set; }

    public Asset? Asset { get; set; }
}
