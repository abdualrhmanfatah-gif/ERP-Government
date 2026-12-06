namespace ERP_Government.Application.Assets.Receipts.Common;

/// <summary>
/// Literals shared by the receipt use cases (data-model §4).
/// </summary>
public static class ReceiptSourceTypes
{
    /// <summary>The document-sequence key for the unified operation number (one number for all eight types).</summary>
    public const string AssetOperationDocumentType = "AssetOperation";

    /// <summary>
    /// A stock issue is "asset-directed" when it was raised for an asset receipt
    /// (FR-027). A stock movement raised for any other purpose — maintenance,
    /// consumption, loss — may not back a receipt line.
    /// </summary>
    public const string AssetDirectedReferenceType = "AssetReceipt";
}
