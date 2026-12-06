using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Common;
using ERP_Government.Domain.Inventory.Entities;

namespace ERP_Government.Domain.Assets.Entities;

/// <summary>
/// One counted line: the system snapshot beside the physical observation
/// (FR-086…FR-090, data-model §11.2).
/// </summary>
/// <remarks>
/// <see cref="AssetId"/> is nullable and is populated <em>only</em> for an
/// unregistered found item — the line never invents a registered asset
/// (FR-087). A registration that settles such a line creates the asset card and
/// leaves this line without one (FR-039b). The count observes; it never changes
/// value or custody (FR-090).
/// </remarks>
public class AssetCountLine : BaseEntity<int>
{
    public int AssetOperationId { get; set; }

    /// <summary>Unique with the operation (data-model §11.2).</summary>
    public int LineNumber { get; set; }

    public int? AssetId { get; set; }

    /// <summary>Mandatory when <see cref="AssetId"/> is null (FR-087).</summary>
    public string? UnregisteredDescription { get; set; }

    public string? ObservedSerialNumber { get; set; }

    public int? SystemLocationId { get; set; }
    public int? PhysicalLocationId { get; set; }

    public int? SystemEmployeeId { get; set; }
    public int? PhysicalEmployeeId { get; set; }

    public int? SystemDepartmentId { get; set; }
    public int? PhysicalDepartmentId { get; set; }

    public AssetCondition? SystemCondition { get; set; }
    public AssetCondition? PhysicalCondition { get; set; }

    public AssetCountFoundState FoundState { get; set; }

    /// <summary>Computed: whether the observation matched the snapshot.</summary>
    public bool? IsMatch { get; set; }

    public int? CountedById { get; set; }
    public DateTimeOffset? CountedAt { get; set; }

    public string? DiscrepancyNotes { get; set; }

    /// <summary>
    /// The registration operation that has reserved this line for registration
    /// (FR-039c). Claimed atomically at add-line time and released when that
    /// operation is cancelled, so an abandoned settlement does not burn the line.
    /// Null from the moment the asset-naming path — which creates no card — is used.
    /// </summary>
    public int? AssetRegistrationOperationId { get; set; }

    /// <summary>Protects concurrent counters (data-model §11.2).</summary>
    public byte[] RowVersion { get; set; } = [];

    public AssetCount? AssetCount { get; set; }
    public Asset? Asset { get; set; }
    public Location? SystemLocation { get; set; }
    public Location? PhysicalLocation { get; set; }
}
