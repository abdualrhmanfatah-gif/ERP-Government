using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Common;

namespace ERP_Government.Domain.Assets.Entities;

/// <summary>
/// The depreciation run header (FR-077, data-model §10.1). Its primary key
/// <em>is</em> the <see cref="AssetOperation"/> id: number, status, and fiscal
/// period live on the operation and are deliberately not repeated here.
/// </summary>
public class AssetDepreciationRun : BaseEntity<int>
{
    public int AssetOperationId { get; set; }

    /// <summary>The inclusive start of the run's period window.</summary>
    public DateOnly PeriodFrom { get; set; }

    /// <summary>The inclusive end of the run's period window.</summary>
    public DateOnly PeriodTo { get; set; }

    /// <summary>Optional policy for periods an asset missed (FR-077).</summary>
    public MissedPeriodsPolicy? MissedPeriodsPolicy { get; set; }

    public AssetOperation? AssetOperation { get; set; }
}
