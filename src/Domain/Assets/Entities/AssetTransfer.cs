using ERP_Government.Domain.Common;

namespace ERP_Government.Domain.Assets.Entities;

/// <summary>
/// The transfer header (FR-051, data-model §6.1): the operation key and nothing
/// else. The reason and the notes belong to <see cref="AssetOperation"/> and are
/// deliberately not repeated here, and there is no custody dimension on the
/// header — a transfer moves dimensions per line (FR-052).
/// </summary>
public class AssetTransfer : BaseEntity<int>
{
    public int AssetOperationId { get; set; }

    public AssetOperation? AssetOperation { get; set; }

    public ICollection<AssetTransferLine> Lines { get; set; } = [];
}
