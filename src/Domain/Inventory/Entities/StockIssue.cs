using ERP_Government.Domain.Common;

namespace ERP_Government.Domain.Inventory.Entities;

public class StockIssue : BaseAuditableEntity<int>
{
    public string IssueNumber { get; set; } = string.Empty;
    public DateTime IssueDate { get; set; }
    public int WarehouseId { get; set; }
    public int? LocationId { get; set; }
    public string? Notes { get; set; }
    public byte[] RowVersion { get; set; } = [];

    public Warehouse? Warehouse { get; set; }
    public Location? Location { get; set; }
}