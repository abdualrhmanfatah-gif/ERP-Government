using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Common;

namespace ERP_Government.Domain.Assets.Entities;

/// <summary>
/// The impairment header (FR-070, data-model §9.1): the movement — recognising a
/// loss or recovering one — decides the direction of every line, and the
/// assessment report's details are mandatory.
/// </summary>
public class AssetImpairment : BaseEntity<int>
{
    public int AssetOperationId { get; set; }

    /// <summary>Recognise a loss or recover one; one operation does one (FR-070).</summary>
    public AssetImpairmentAction ImpairmentAction { get; set; }

    /// <summary>How recoverable amount was assessed (FR-070).</summary>
    public AssetImpairmentAssessmentBasis AssessmentBasis { get; set; }

    /// <summary>The assessor who signed the report (FR-070).</summary>
    public string AssessorName { get; set; } = string.Empty;

    /// <summary>The external report number (FR-070).</summary>
    public string ReportNumber { get; set; } = string.Empty;

    public DateOnly ReportDate { get; set; }

    public AssetOperation? AssetOperation { get; set; }

    public ICollection<AssetImpairmentLine> Lines { get; set; } = [];
}
