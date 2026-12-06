using ERP_Government.Domain.Common;

namespace ERP_Government.Domain.Assets.Entities;

/// <summary>
/// The disposal header (FR-056, data-model §7.1): the operation key plus the
/// mandatory decision reference the disposal is authorised under.
/// </summary>
public class AssetDisposal : BaseEntity<int>
{
    public int AssetOperationId { get; set; }

    /// <summary>The decision, resolution, or permit the disposal is made under (FR-056).</summary>
    public string DecisionReference { get; set; } = string.Empty;

    public AssetOperation? AssetOperation { get; set; }

    public ICollection<AssetDisposalLine> Lines { get; set; } = [];
}
