using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.FinancialSettings.Common.Services;
using ERP_Government.Domain.Procurement.Entities;
using ERP_Government.Domain.Procurement.Enums;

namespace ERP_Government.Application.Procurement.Commands.GoodsReceiptNotes.CreateGRN;

public class CreateGRNCommandHandler(
    IApplicationDbContext context,
    IDocumentSequenceService documentSequenceService,
    IUser user) : IRequestHandler<CreateGRNCommand, Result<int>>
{
    public async Task<Result<int>> Handle(CreateGRNCommand request, CancellationToken cancellationToken)
    {
        var po = await context.PurchaseOrders.FindAsync(request.PurchaseOrderId, cancellationToken);
        if (po is null)
            return Result<int>.Failure(["Purchase order not found."]);

        if (po.Status != PurchaseOrderStatus.Issued && po.Status != PurchaseOrderStatus.PartiallyReceived)
            return Result<int>.Failure(["Purchase order must be Issued or Partially Received."]);

        if (request.Details is null || request.Details.Count == 0)
            return Result<int>.Failure(["At least one line item is required."]);

        var requestedDetailIds = request.Details.Select(d => d.PurchaseOrderDetailId).Distinct().ToList();
        var poDetails = await context.PurchaseOrderDetails
            .Where(d => requestedDetailIds.Contains(d.Id) && d.PurchaseOrderId == request.PurchaseOrderId)
            .ToListAsync(cancellationToken);

        if (poDetails.Count != requestedDetailIds.Count)
            return Result<int>.Failure(["بند أمر الشراء غير موجود أو لا يتبع أمر الشراء المحدد."]);

        var poDetailById = poDetails.ToDictionary(d => d.Id);

        foreach (var group in request.Details.GroupBy(d => d.PurchaseOrderDetailId))
        {
            var receivedForDetail = group.Sum(d => d.ReceivedQuantity);
            if (receivedForDetail > poDetailById[group.Key].RemainingQuantity)
                return Result<int>.Failure(["الكمية المستلمة تتجاوز الكمية المتبقية"]);
        }

        var normalizedLines = new List<(CreateGRNDetailDto Source, decimal Accepted, decimal Rejected, PurchaseOrderDetail PoDetail)>();
        foreach (var d in request.Details)
        {
            var (accepted, rejected, error) = NormalizeQuantities(d);
            if (error is not null)
                return Result<int>.Failure([error]);

            normalizedLines.Add((d, accepted, rejected, poDetailById[d.PurchaseOrderDetailId]));
        }

        var grnNumber = await documentSequenceService.GenerateNextNumberAsync("GoodsReceiptNote", cancellationToken);
        var userId = user.Id;

        var entity = new GoodsReceiptNote
        {
            GRNNumber = grnNumber,
            GRNDate = request.GRNDate,
            SupplierPartyId = po.SupplierPartyId,
            PurchaseOrderId = request.PurchaseOrderId,
            WarehouseId = request.WarehouseId,
            LocationId = request.LocationId,
            ReceivedBy = request.ReceivedBy ?? userId,
            Status = GRNStatus.Draft,
            Notes = request.Notes,
            CreatedBy = userId?.ToString(),
            Created = DateTimeOffset.UtcNow
        };

        foreach (var (source, accepted, rejected, poDetail) in normalizedLines)
        {
            var unitCost = poDetail.NetUnitPrice ?? poDetail.UnitPrice;

            entity.Details.Add(new GoodsReceiptNoteDetail
            {
                PurchaseOrderDetailId = source.PurchaseOrderDetailId,
                ItemId = source.ItemId,
                UnitId = source.UnitId,
                OrderedQuantity = poDetail.OrderedQuantity,
                ReceivedQuantity = source.ReceivedQuantity,
                AcceptedQuantity = accepted,
                RejectedQuantity = rejected,
                RemainingQuantity = poDetail.RemainingQuantity,
                UnitCost = unitCost,
                TotalCost = accepted * unitCost,
                BatchNumber = source.BatchNumber,
                ExpiryDate = source.ExpiryDate,
                Notes = source.Notes,
                CreatedBy = userId?.ToString(),
                Created = DateTimeOffset.UtcNow
            });
        }

        context.GoodsReceiptNotes.Add(entity);
        await context.SaveChangesAsync(cancellationToken);

        return Result<int>.Success(entity.Id);
    }

    private static (decimal Accepted, decimal Rejected, string? Error) NormalizeQuantities(CreateGRNDetailDto detail)
    {
        var received = detail.ReceivedQuantity;
        if (received <= 0)
            return (0m, 0m, "الكمية المستلمة يجب أن تكون أكبر من صفر.");

        var accepted = detail.AcceptedQuantity
            ?? (detail.RejectedQuantity is decimal rejectedOnly ? received - rejectedOnly : received);
        var rejected = detail.RejectedQuantity
            ?? (detail.AcceptedQuantity is decimal acceptedOnly ? received - acceptedOnly : 0m);

        if (accepted < 0 || rejected < 0 || accepted + rejected != received)
            return (0m, 0m, "مجموع الكمية المقبولة والمرفوضة يجب أن يساوي الكمية المستلمة.");

        return (accepted, rejected, null);
    }
}
