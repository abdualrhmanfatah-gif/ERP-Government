using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Common;
using ERP_Government.Domain.Inventory.Entities;
using ERP_Government.Domain.Procurement.Entities;
using ERP_Government.Domain.Security.Entities;

namespace ERP_Government.Domain.Assets.Entities;

/// <summary>
/// One receipt line = one physical unit (FR-025, data-model §4.2).
/// </summary>
/// <remarks>
/// There is deliberately <strong>no</strong> <c>Quantity</c> column: a line is a
/// unit, not an amount. FR-030's cap is therefore evaluated as a count of accepted
/// lines citing each source, compared with the source's issuable quantity. The line
/// still carries a concurrency token because each accepted line reserves one unit.
/// </remarks>
public class AssetReceiptLine : BaseEntity<int>
{
    public int AssetOperationId { get; set; }
    public int LineNumber { get; set; }

    /// <summary>Set only when the header's source type is <c>InventoryIssue</c> (FR-026).</summary>
    public int? SourceStockTransactionId { get; set; }

    /// <summary>Set only when the header's source type is <c>DirectAcquisition</c> (FR-026).</summary>
    public int? SourcePurchaseOrderDetailId { get; set; }

    /// <summary>Bound to exactly one asset at execution, and only for accepted lines (FR-032).</summary>
    public int? AssetId { get; set; }

    public string Description { get; set; } = string.Empty;
    public string? SerialNumber { get; set; }

    public AssetCondition? Condition { get; set; }

    public AssetInspectionStatus InspectionStatus { get; set; } = AssetInspectionStatus.PendingInspection;

    /// <summary>Mandatory when <see cref="InspectionStatus"/> is <c>Rejected</c>.</summary>
    public string? RejectionReason { get; set; }

    public int? InspectedById { get; set; }
    public DateTimeOffset? InspectedAt { get; set; }
    public string? Notes { get; set; }

    public byte[] RowVersion { get; set; } = [];

    public AssetReceipt? AssetReceipt { get; set; }
    public Asset? Asset { get; set; }
    public StockTransaction? SourceStockTransaction { get; set; }
    public PurchaseOrderDetail? SourcePurchaseOrderDetail { get; set; }
    public User? InspectedBy { get; set; }
}
