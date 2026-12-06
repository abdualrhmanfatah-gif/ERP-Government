using ERP_Government.Application.Assets.Receipts.Common;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;

namespace ERP_Government.Application.Assets.Receipts.Queries.GetReceiptById;

/// <summary>
/// The receipt header with its units. Lines are paged because a single delivery can
/// carry a large consignment of physical units.
/// </summary>
[Authorize(Policy = PermissionCodes.AssetReceiptsView)]
public record GetReceiptByIdQuery(
    int AssetOperationId,
    int LinePage = 1,
    int LinePageSize = 50) : IRequest<Result<PagedReceiptDetail>>;

public record PagedReceiptDetail(
    AssetReceiptDetailResponse Receipt,
    IReadOnlyList<AssetReceiptLineResponse> Lines,
    int TotalLineCount,
    int LinePage,
    int LinePageSize);

public class GetReceiptByIdQueryHandler(
    IApplicationDbContext context) : IRequestHandler<GetReceiptByIdQuery, Result<PagedReceiptDetail>>
{
    public async Task<Result<PagedReceiptDetail>> Handle(
        GetReceiptByIdQuery request,
        CancellationToken cancellationToken)
    {
        var receipt = await context.AssetReceipts
            .Include(r => r.Location)
            .Include(r => r.ReceivedByEmployee)
            .Include(r => r.SourcePurchaseOrder)
            .Include(r => r.SourceParty)
            .FirstOrDefaultAsync(r => r.AssetOperationId == request.AssetOperationId, cancellationToken);

        if (receipt is null)
            return Result<PagedReceiptDetail>.Failure(
                ErrorCodes.Assets.ReceiptSourceInvalid,
                ErrorCategory.NotFound,
                "أمر الاستلام غير موجود");

        var operation = await context.AssetOperations
            .FirstOrDefaultAsync(o => o.Id == request.AssetOperationId, cancellationToken);

        if (operation is null)
            return Result<PagedReceiptDetail>.Failure(
                ErrorCodes.Assets.ReceiptSourceInvalid,
                ErrorCategory.NotFound,
                "أمر الاستلام غير موجود");

        var lineQuery = context.AssetReceiptLines
            .Where(l => l.AssetOperationId == request.AssetOperationId)
            .OrderBy(l => l.LineNumber);

        var totalLineCount = await lineQuery.CountAsync(cancellationToken);

        var lines = await lineQuery
            .Skip((request.LinePage - 1) * request.LinePageSize)
            .Take(request.LinePageSize)
            .ToListAsync(cancellationToken);

        // A bound line shows the card it produced, so an operator can see what a
        // unit became after execution (FR-032).
        var assetIds = lines.Where(l => l.AssetId.HasValue).Select(l => l.AssetId!.Value).ToList();
        var assetCodes = assetIds.Count == 0
            ? []
            : await context.Assets
                .Where(a => assetIds.Contains(a.Id))
                .ToDictionaryAsync(a => a.Id, a => a.Code, cancellationToken);

        // The registration state a picker needs: which of these lines a live
        // registration already cites, so the UI can warn before a second pick.
        // Several drafts may cite one line, so the earliest live one wins the label.
        var lineIds = lines.Select(l => l.Id).ToList();
        var liveRegistrations = lineIds.Count == 0
            ? []
            : await (
                from l in context.AssetRegistrationLines
                join o in context.AssetOperations on l.AssetOperationId equals o.Id
                where lineIds.Contains(l.SourceAssetReceiptLineId!.Value)
                    && o.Status != AssetOperationStatus.Cancelled
                    && o.Status != AssetOperationStatus.Reversed
                orderby l.SourceAssetReceiptLineId, o.Id
                select new
                {
                    LineId = l.SourceAssetReceiptLineId!.Value,
                    OperationId = o.Id,
                    o.OperationNumber
                })
                .ToListAsync(cancellationToken);
        var registrationByLine = new Dictionary<int, (int OperationId, string OperationNumber)>();
        foreach (var registration in liveRegistrations)
        {
            registrationByLine.TryAdd(
                registration.LineId,
                (registration.OperationId, registration.OperationNumber));
        }

        var lineResponses = lines
            .Select(l => registrationByLine.TryGetValue(l.Id, out var registered)
                ? l.ToResponse(
                    l.AssetId.HasValue ? assetCodes.GetValueOrDefault(l.AssetId.Value) : null,
                    registered.OperationId,
                    registered.OperationNumber)
                : l.ToResponse(
                    l.AssetId.HasValue ? assetCodes.GetValueOrDefault(l.AssetId.Value) : null,
                    null,
                    null))
            .ToList();

        var detail = new AssetReceiptDetailResponse(
            receipt.AssetOperationId,
            operation.OperationNumber,
            operation.OperationType,
            operation.Status,
            operation.OperationDate,
            receipt.SourceType,
            receipt.SourcePurchaseOrderId,
            receipt.SourcePurchaseOrder?.PONumber,
            receipt.SourcePartyId,
            receipt.SourceParty?.NameAr,
            receipt.LocationId,
            receipt.Location?.Name,
            receipt.ReceivedByEmployeeId,
            receipt.ReceivedByEmployee?.Name,
            receipt.ReceivedAt,
            receipt.HandoverReference,
            operation.Notes,
            lineResponses,
            operation.RowVersion);

        return Result<PagedReceiptDetail>.Success(
            new PagedReceiptDetail(detail, lineResponses, totalLineCount, request.LinePage, request.LinePageSize));
    }
}
