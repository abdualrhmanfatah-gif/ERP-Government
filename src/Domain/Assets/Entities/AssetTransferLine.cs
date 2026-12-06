using ERP_Government.Domain.Common;

namespace ERP_Government.Domain.Assets.Entities;

/// <summary>
/// One asset's custody dimensions before and after a transfer (FR-052,
/// data-model §6.2). The three <c>To</c> columns hold the destination as it was
/// stored: a value equal to its <c>From</c> counterpart means the caller omitted
/// the destination (leave unchanged), <c>null</c> means an explicit clearing
/// request, and a different value is a move — the handler materialises all three
/// from the card at execution time, so the stored pair always shows before and
/// after. There is no amount and no currency anywhere on this table (FR-055).
/// </summary>
public class AssetTransferLine : BaseEntity<int>
{
    public int AssetOperationId { get; set; }

    /// <summary>Unique with the operation.</summary>
    public int LineNumber { get; set; }

    public int AssetId { get; set; }

    public int? FromLocationId { get; set; }

    public int? ToLocationId { get; set; }

    public int? FromEmployeeId { get; set; }

    public int? ToEmployeeId { get; set; }

    public int? FromDepartmentId { get; set; }

    public int? ToDepartmentId { get; set; }

    /// <summary>Set when the transfer executes; empty while it is a draft.</summary>
    public DateTimeOffset? OccurredAt { get; set; }

    public string? Notes { get; set; }

    public byte[] RowVersion { get; set; } = [];

    public AssetTransfer? AssetTransfer { get; set; }

    public Asset? Asset { get; set; }
}
