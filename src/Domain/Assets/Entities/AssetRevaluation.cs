using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Common;

namespace ERP_Government.Domain.Assets.Entities;

/// <summary>
/// The revaluation header (FR-064, data-model §8.1). Its primary key
/// <em>is</em> the <see cref="AssetOperation"/> id: number, status, and fiscal
/// period live on the operation and are deliberately not repeated here.
/// </summary>
public class AssetRevaluation : BaseEntity<int>
{
    public int AssetOperationId { get; set; }

    /// <summary>The one group this revaluation may touch (FR-065).</summary>
    public int AssetGroupId { get; set; }

    /// <summary>The measurement basis of the report (FR-064).</summary>
    public AssetRevaluationMeasurementBasis MeasurementBasis { get; set; }

    /// <summary>How accumulated amounts are treated by the report (FR-064).</summary>
    public AssetAccumulatedAmountsTreatment AccumulatedAmountsTreatment { get; set; }

    /// <summary>The appraiser who signed the report (FR-064).</summary>
    public string AppraiserName { get; set; } = string.Empty;

    /// <summary>The external report number (FR-064).</summary>
    public string ReportNumber { get; set; } = string.Empty;

    public DateOnly ReportDate { get; set; }

    public AssetOperation? AssetOperation { get; set; }

    public AssetGroup? AssetGroup { get; set; }

    public ICollection<AssetRevaluationLine> Lines { get; set; } = [];
}
