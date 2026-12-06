using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;

namespace ERP_Government.Application.Assets.Receipts.Common;

public record AssetReceiptListResponse(
    int AssetOperationId,
    string OperationNumber,
    AssetOperationType OperationType,
    AssetOperationStatus Status,
    DateOnly OperationDate,
    AssetReceiptSource SourceType,
    int? SourcePurchaseOrderId,
    int LocationId,
    string? LocationName,
    int ReceivedByEmployeeId,
    string? ReceivedByEmployeeName,
    string? HandoverReference,
    DateTimeOffset? ReceivedAt,
    int LineCount,
    int AcceptedLineCount,
    int RejectedLineCount,
    int PendingInspectionLineCount);

public record AssetReceiptDetailResponse(
    int AssetOperationId,
    string OperationNumber,
    AssetOperationType OperationType,
    AssetOperationStatus Status,
    DateOnly OperationDate,
    AssetReceiptSource SourceType,
    int? SourcePurchaseOrderId,
    string? SourcePurchaseOrderNumber,
    int? SourcePartyId,
    string? SourcePartyName,
    int LocationId,
    string? LocationName,
    int ReceivedByEmployeeId,
    string? ReceivedByEmployeeName,
    DateTimeOffset? ReceivedAt,
    string? HandoverReference,
    string? Notes,
    IReadOnlyList<AssetReceiptLineResponse> Lines,
    byte[] RowVersion);

public record AssetReceiptLineResponse(
    int Id,
    int LineNumber,
    int? SourceStockTransactionId,
    int? SourcePurchaseOrderDetailId,
    int? AssetId,
    string? AssetCode,
    string Description,
    string? SerialNumber,
    AssetCondition? Condition,
    AssetInspectionStatus InspectionStatus,
    string? RejectionReason,
    string? Notes,
    /// <summary>The live registration already citing this line, so a picker can warn before a second pick.</summary>
    int? RegisteredByOperationId,
    string? RegisteredByOperationNumber);

/// <summary>
/// The receipt's own processing state, derived entirely from the receipt and its
/// lines. The operation-level posting indicator (outbox failures, journal attempts)
/// is <c>GetProcessingStatusQuery</c>'s job in T042 and is deliberately not
/// duplicated here.
/// </summary>
public record ReceiptProcessingStatusResponse(
    int AssetOperationId,
    string OperationNumber,
    AssetOperationStatus Status,
    int TotalLines,
    int PendingInspectionLines,
    int AcceptedLines,
    int RejectedLines,
    int BoundAssetLines,
    bool IsExecutionReady,
    DateTimeOffset? ReceivedAt);

public static class AssetReceiptResponseMapping
{
    public static AssetReceiptListResponse ToListResponse(
        this AssetReceipt receipt,
        string operationNumber,
        AssetOperationType operationType,
        AssetOperationStatus status,
        DateOnly operationDate,
        string? locationName,
        string? receivedByEmployeeName,
        IReadOnlyCollection<AssetReceiptLine> lines) =>
        new(
            receipt.AssetOperationId,
            operationNumber,
            operationType,
            status,
            operationDate,
            receipt.SourceType,
            receipt.SourcePurchaseOrderId,
            receipt.LocationId,
            locationName,
            receipt.ReceivedByEmployeeId,
            receivedByEmployeeName,
            receipt.HandoverReference,
            receipt.ReceivedAt,
            lines.Count,
            lines.Count(l => l.InspectionStatus == AssetInspectionStatus.Accepted),
            lines.Count(l => l.InspectionStatus == AssetInspectionStatus.Rejected),
            lines.Count(l => l.InspectionStatus == AssetInspectionStatus.PendingInspection));

    public static AssetReceiptLineResponse ToResponse(
        this AssetReceiptLine line,
        string? assetCode,
        int? registeredByOperationId,
        string? registeredByOperationNumber) =>
        new(
            line.Id,
            line.LineNumber,
            line.SourceStockTransactionId,
            line.SourcePurchaseOrderDetailId,
            line.AssetId,
            assetCode,
            line.Description,
            line.SerialNumber,
            line.Condition,
            line.InspectionStatus,
            line.RejectionReason,
            line.Notes,
            registeredByOperationId,
            registeredByOperationNumber);
}
