using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Common;
using ERP_Government.Domain.Inventory.Entities;
using ERP_Government.Domain.Organization.Entities;
using ERP_Government.Domain.Parties.Entities;
using ERP_Government.Domain.Procurement.Entities;

namespace ERP_Government.Domain.Assets.Entities;

/// <summary>
/// The receipt header (FR-023). Its primary key <em>is</em> the
/// <see cref="AssetOperation"/> id, so the operation row and the header cannot
/// drift apart (data-model §4.1).
/// </summary>
/// <remarks>
/// The header, not the line, is the auditable record; it therefore carries no
/// <c>RowVersion</c> of its own beyond the operation's.
/// </remarks>
public class AssetReceipt : BaseEntity<int>
{
    public int AssetOperationId { get; set; }

    /// <summary>Where the units came from: an inventory issue or a direct acquisition.</summary>
    public AssetReceiptSource SourceType { get; set; }

    /// <summary>Mandatory when <see cref="SourceType"/> is <c>DirectAcquisition</c> (FR-024).</summary>
    public int? SourcePurchaseOrderId { get; set; }

    public int? SourcePartyId { get; set; }

    /// <summary>Mandatory (FR-024).</summary>
    public int LocationId { get; set; }

    /// <summary>Mandatory (FR-024).</summary>
    public int ReceivedByEmployeeId { get; set; }

    /// <summary>Stamped at execution, not at prepare time.</summary>
    public DateTimeOffset? ReceivedAt { get; set; }

    public string? HandoverReference { get; set; }

    public AssetOperation? AssetOperation { get; set; }
    public PurchaseOrder? SourcePurchaseOrder { get; set; }
    public Party? SourceParty { get; set; }
    public Location? Location { get; set; }
    public Employee? ReceivedByEmployee { get; set; }
}
