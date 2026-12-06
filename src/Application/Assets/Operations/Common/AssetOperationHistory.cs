namespace ERP_Government.Application.Assets.Operations.Common;

using ERP_Government.Domain.Events.Assets;

/// <summary>
/// Literals shared by the asset-operation lifecycle (data-model §15).
/// </summary>
public static class AssetOperationHistory
{
    /// <summary>
    /// The <c>ApprovalHistory.DocumentType</c> discriminator. It is a string column
    /// shared with every other module, so it is declared once here rather than
    /// spelled at each call site.
    /// </summary>
    public const string DocumentType = "AssetOperation";

    /// <summary>The outbox <c>TypeName</c> suffix identifying the posting request.</summary>
    public const string PostingRequestEventName = "AssetOperationPostingRequested";

    /// <summary>The ledger source type on produced entries (FR-091).</summary>
    public const string LedgerSourceType = AssetOperationLedgerSource.SourceType;
}