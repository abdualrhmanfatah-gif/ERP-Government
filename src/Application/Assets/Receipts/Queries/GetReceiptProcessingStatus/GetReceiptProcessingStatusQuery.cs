using ERP_Government.Application.Assets.Receipts.Common;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Assets.Enums;

namespace ERP_Government.Application.Assets.Receipts.Queries.GetReceiptProcessingStatus;

/// <summary>
/// FR-036: whether a receipt may be executed right now, derived from its lines.
/// </summary>
/// <remarks>
/// This mirrors <c>ExecuteReceiptCommandHandler</c>'s guards so the UI can enable or
/// disable the execute action with the same rule the server will apply. The
/// operation-level posting indicator (outbox failures, journal attempts) belongs to
/// <c>GetProcessingStatusQuery</c> in T042 and is not duplicated here.
/// </remarks>
[Authorize(Policy = PermissionCodes.AssetReceiptsView)]
public record GetReceiptProcessingStatusQuery(int AssetOperationId)
    : IRequest<Result<ReceiptProcessingStatusResponse>>;

public class GetReceiptProcessingStatusQueryHandler(
    IApplicationDbContext context)
    : IRequestHandler<GetReceiptProcessingStatusQuery, Result<ReceiptProcessingStatusResponse>>
{
    public async Task<Result<ReceiptProcessingStatusResponse>> Handle(
        GetReceiptProcessingStatusQuery request,
        CancellationToken cancellationToken)
    {
        var operation = await context.AssetOperations
            .FirstOrDefaultAsync(o => o.Id == request.AssetOperationId, cancellationToken);

        if (operation is null || operation.OperationType != AssetOperationType.Receipt)
            return Result<ReceiptProcessingStatusResponse>.Failure(
                ErrorCodes.Assets.ReceiptSourceInvalid,
                ErrorCategory.NotFound,
                "أمر الاستلام غير موجود");

        var receipt = await context.AssetReceipts
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.AssetOperationId == request.AssetOperationId, cancellationToken);

        if (receipt is null)
            return Result<ReceiptProcessingStatusResponse>.Failure(
                ErrorCodes.Assets.ReceiptSourceInvalid,
                ErrorCategory.NotFound,
                "أمر الاستلام غير موجود");

        var lines = await context.AssetReceiptLines
            .AsNoTracking()
            .Where(l => l.AssetOperationId == request.AssetOperationId)
            .ToListAsync(cancellationToken);

        var pending = lines.Count(l => l.InspectionStatus == AssetInspectionStatus.PendingInspection);
        var accepted = lines.Count(l => l.InspectionStatus == AssetInspectionStatus.Accepted);
        var rejected = lines.Count(l => l.InspectionStatus == AssetInspectionStatus.Rejected);
        var bound = lines.Count(l => l.AssetId.HasValue);

        var isTerminal = operation.Status is AssetOperationStatus.Completed
            or AssetOperationStatus.Cancelled
            or AssetOperationStatus.Reversed;

        // The same preconditions ExecuteReceipt enforces: units present, every line
        // decided, nothing already bound, and a non-terminal operation.
        var isExecutionReady = !isTerminal
            && lines.Count > 0
            && pending == 0
            && bound == 0;

        return Result<ReceiptProcessingStatusResponse>.Success(
            new ReceiptProcessingStatusResponse(
                operation.Id,
                operation.OperationNumber,
                operation.Status,
                lines.Count,
                pending,
                accepted,
                rejected,
                bound,
                isExecutionReady,
                receipt.ReceivedAt));
    }
}
