using ERP_Government.Application.Common.Interfaces;

namespace ERP_Government.Application.Procurement.Queries.GoodsReceiptNotes.GetGRNById;

public class GetGRNByIdQueryHandler(
    IApplicationDbContext context) : IRequestHandler<GetGRNByIdQuery, Result<GRNDetailResponse>>
{
    public async Task<Result<GRNDetailResponse>> Handle(GetGRNByIdQuery request, CancellationToken cancellationToken)
    {
        var entity = await context.GoodsReceiptNotes
            .Include(g => g.PurchaseOrder)
            .Include(g => g.Details)
            .FirstOrDefaultAsync(g => g.Id == request.Id, cancellationToken);

        if (entity is null)
            return Result<GRNDetailResponse>.Failure(["GRN not found."]);

        var supplierName = await context.Parties
            .Where(p => p.Id == entity.SupplierPartyId)
            .Select(p => p.NameAr)
            .FirstOrDefaultAsync(cancellationToken);

        var warehouseName = await context.Warehouses
            .Where(w => w.Id == entity.WarehouseId)
            .Select(w => w.Name)
            .FirstOrDefaultAsync(cancellationToken);

        var locationName = await context.Locations
            .Where(l => l.Id == entity.LocationId)
            .Select(l => l.Name)
            .FirstOrDefaultAsync(cancellationToken);

        var receivedByName = entity.ReceivedBy.HasValue
            ? await context.Users
                .Where(u => u.Id == entity.ReceivedBy.Value)
                .Select(u => u.Login)
                .FirstOrDefaultAsync(cancellationToken)
            : null;

        var itemIds = entity.Details.Select(d => d.ItemId).Distinct().ToList();
        var unitIds = entity.Details.Select(d => d.UnitId).Distinct().ToList();

        var itemNames = await context.Items
            .Where(i => itemIds.Contains(i.Id))
            .Select(i => new { i.Id, i.Name })
            .ToDictionaryAsync(x => x.Id, x => x.Name, cancellationToken);

        var unitNames = await context.Units
            .Where(u => unitIds.Contains(u.Id))
            .Select(u => new { u.Id, u.Name })
            .ToDictionaryAsync(x => x.Id, x => x.Name, cancellationToken);

        var response = new GRNDetailResponse(
            entity.Id,
            entity.GRNNumber,
            entity.PurchaseOrderId,
            entity.PurchaseOrder?.PONumber,
            entity.SupplierPartyId,
            supplierName,
            entity.WarehouseId,
            warehouseName,
            entity.LocationId,
            locationName,
            entity.ReceivedBy,
            receivedByName,
            entity.Status,
            entity.GRNDate,
            entity.Notes,
            entity.Created,
            entity.Details.Select(d => new GRNDetailLineResponse(
                d.Id,
                d.PurchaseOrderDetailId,
                d.ItemId,
                itemNames.TryGetValue(d.ItemId, out var itemName) ? itemName : null,
                d.UnitId,
                unitNames.TryGetValue(d.UnitId, out var unitName) ? unitName : null,
                d.OrderedQuantity,
                d.ReceivedQuantity,
                d.AcceptedQuantity,
                d.RejectedQuantity,
                d.RemainingQuantity,
                d.UnitCost,
                d.TotalCost,
                d.BatchNumber,
                d.ExpiryDate,
                d.Notes)).ToList());

        return Result<GRNDetailResponse>.Success(response);
    }
}
