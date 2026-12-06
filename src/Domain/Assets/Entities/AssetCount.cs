using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Common;
using ERP_Government.Domain.Inventory.Entities;
using ERP_Government.Domain.Organization.Entities;
using ERP_Government.Domain.Security.Entities;

namespace ERP_Government.Domain.Assets.Entities;

/// <summary>
/// The count header (FR-083, data-model §11.1). Its primary key <em>is</em> the
/// <see cref="AssetOperation"/> id, so the count and its operation are one record
/// rather than two that can drift apart.
/// </summary>
/// <remarks>
/// There is deliberately no status column: count progress is the operation's
/// <c>Status</c> plus these timestamps (FR-013, D7). The review that must precede
/// completion is the <see cref="ReviewedById"/>/<see cref="ReviewedAt"/> pair
/// (FR-039f, FR-084a).
/// </remarks>
public class AssetCount : BaseEntity<int>
{
    public int AssetOperationId { get; set; }

    public AssetCountType CountType { get; set; }

    /// <summary>Optional scope dimension; empty scope is rejected by the use case (FR-085).</summary>
    public int? LocationId { get; set; }

    /// <summary>Optional scope dimension; empty scope is rejected by the use case (FR-085).</summary>
    public int? DepartmentId { get; set; }

    /// <summary>The scope exactly as it stood when the count started (FR-039e).</summary>
    public string ResolvedScopeLabel { get; set; } = string.Empty;

    /// <summary>System-data freeze reference.</summary>
    public DateTimeOffset SnapshotAt { get; set; }

    public DateTimeOffset? StartedAt { get; set; }

    /// <summary>Set by completion, which requires the review first (FR-039f).</summary>
    public DateTimeOffset? CompletedAt { get; set; }

    /// <summary>Documented review; mandatory before completion (FR-084a).</summary>
    public int? ReviewedById { get; set; }

    /// <summary>Documented review; mandatory before completion (FR-084a).</summary>
    public DateTimeOffset? ReviewedAt { get; set; }

    public AssetOperation? AssetOperation { get; set; }
    public Location? Location { get; set; }
    public OrganizationalUnit? Department { get; set; }
    public User? ReviewedBy { get; set; }
}
