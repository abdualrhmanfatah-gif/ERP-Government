using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.FinancialSettings.Common.Services;
using ERP_Government.Application.Parties.Common;
using ERP_Government.Domain.Budgeting.Entities;
using ERP_Government.Domain.Budgeting.Enums;
using ERP_Government.Domain.Inventory.Entities;
using ERP_Government.Domain.Procurement.Enums;

namespace ERP_Government.Application.Procurement.Commands.GoodsReceiptNotes.ConfirmGRN;

public class ConfirmGRNCommandHandler(
    IApplicationDbContext context,
    IDocumentStatusLogger statusLogger,
    IUser user,
    IDocumentSequenceService documentSequenceService) : IRequestHandler<ConfirmGRNCommand, Result>
{
    public async Task<Result> Handle(ConfirmGRNCommand request, CancellationToken cancellationToken)
    {
        if (user.Id is not int userId)
            return Result.Failure(["User identity is required for this operation."]);

        var entity = await context.GoodsReceiptNotes
            .Include(g => g.Details)
            .FirstOrDefaultAsync(g => g.Id == request.Id, cancellationToken);
        if (entity is null)
            return Result.Failure(["Goods receipt note not found."]);

        if (entity.Status != GRNStatus.Draft)
            return Result.Failure(["Only draft GRNs can be confirmed."]);

        var poDetailIds = entity.Details.Select(d => d.PurchaseOrderDetailId).Distinct().ToList();
        var poDetails = await context.PurchaseOrderDetails
            .Where(d => poDetailIds.Contains(d.Id))
            .ToListAsync(cancellationToken);
        var poDetailById = poDetails.ToDictionary(d => d.Id);

        // FR-035a/FR-035b: a non-stock-managed item (a building) has no inventory
        // movement, so it is received on the asset side by direct acquisition. If it
        // were also allowed through a goods receipt it would be counted twice, so the
        // stock path refuses it here.
        var nonStockManagedItemIds = await context.Items
            .Where(i => entity.Details.Select(d => d.ItemId).Contains(i.Id) && !i.IsStockManaged)
            .Select(i => i.Id)
            .ToListAsync(cancellationToken);

        var acceptedByLine = new Dictionary<int, decimal>();

        foreach (var grnDetail in entity.Details)
        {
            if (nonStockManagedItemIds.Contains(grnDetail.ItemId))
                return Result.Failure(
                    ErrorCodes.Assets.ItemIsStockManaged,
                    ErrorCategory.BusinessRule,
                    "الصنف غير مخزني؛ يجب استلامه في الأصول بالاكتساب المباشر");

            if (!poDetailById.TryGetValue(grnDetail.PurchaseOrderDetailId, out var poDetail))
                return Result.Failure(["بند أمر الشراء المرتبط بالإشعار غير موجود."]);

            var accepted = grnDetail.AcceptedQuantity
                ?? (grnDetail.ReceivedQuantity - (grnDetail.RejectedQuantity ?? 0m));
            if (accepted < 0)
                return Result.Failure(["مجموع الكمية المقبولة والمرفوضة يجب أن يساوي الكمية المستلمة."]);

            acceptedByLine[grnDetail.Id] = accepted;

            if (grnDetail.ReceivedQuantity > poDetail.RemainingQuantity)
                return Result.Failure(["الكمية المستلمة تتجاوز الكمية المتبقية"]);
        }

        foreach (var grnDetail in entity.Details)
        {
            var poDetail = poDetailById[grnDetail.PurchaseOrderDetailId];
            var accepted = acceptedByLine[grnDetail.Id];

            poDetail.ReceivedQuantity += accepted;
            poDetail.RemainingQuantity = poDetail.OrderedQuantity - poDetail.ReceivedQuantity;
            poDetail.LastModified = DateTimeOffset.UtcNow;

            poDetail.Status = poDetail.RemainingQuantity <= 0
                ? PurchaseOrderDetailStatus.Received
                : PurchaseOrderDetailStatus.PartiallyReceived;
        }

        var po = await context.PurchaseOrders
            .Include(p => p.Details)
            .FirstOrDefaultAsync(p => p.Id == entity.PurchaseOrderId, cancellationToken);

        if (po is not null)
        {
            var allDetails = po.Details.ToList();
            var allReceived = allDetails.All(d => d.RemainingQuantity <= 0);
            var anyReceived = allDetails.Any(d => d.ReceivedQuantity > 0);

            po.Status = allReceived
                ? PurchaseOrderStatus.Received
                : anyReceived
                    ? PurchaseOrderStatus.PartiallyReceived
                    : po.Status;

            po.LastModified = DateTimeOffset.UtcNow;
        }

        foreach (var grnDetail in entity.Details)
        {
            var accepted = acceptedByLine[grnDetail.Id];
            if (accepted <= 0)
                continue;

            var transactionNumber = await documentSequenceService.GenerateNextNumberAsync("StockTransaction", cancellationToken);

            context.StockTransactions.Add(new StockTransaction
            {
                TransactionNumber = transactionNumber,
                TransactionType = "Receipt",
                TransactionDate = entity.GRNDate,
                ReferenceType = "GoodsReceiptNote",
                ReferenceId = entity.Id,
                ReferenceNumber = entity.GRNNumber,
                WarehouseId = entity.WarehouseId,
                LocationId = entity.LocationId,
                ItemId = grnDetail.ItemId,
                UnitId = grnDetail.UnitId,
                Quantity = accepted,
                UnitCost = grnDetail.UnitCost,
                TotalCost = grnDetail.UnitCost is decimal unitCost ? accepted * unitCost : null,
                Notes = grnDetail.BatchNumber is null ? null : $"Batch: {grnDetail.BatchNumber}",
                CreatedBy = userId.ToString(),
                Created = DateTimeOffset.UtcNow
            });
        }

        await LiquidateEncumbranceAsync(entity.PurchaseOrderId, entity.Details, acceptedByLine, cancellationToken);

        var previousStatus = entity.Status;
        entity.Status = GRNStatus.Confirmed;
        entity.LastModified = DateTimeOffset.UtcNow;

        await statusLogger.LogAsync(
            "goodsreceiptnotes",
            entity.Id,
            previousStatus.ToString(),
            GRNStatus.Confirmed.ToString(),
            userId,
            null,
            cancellationToken);

        await context.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }

    private async Task LiquidateEncumbranceAsync(
        int purchaseOrderId,
        IEnumerable<Domain.Procurement.Entities.GoodsReceiptNoteDetail> details,
        IReadOnlyDictionary<int, decimal> acceptedByLine,
        CancellationToken cancellationToken)
    {
        var encumbrance = await context.Encumbrances
            .FirstOrDefaultAsync(e => e.PurchaseOrderId == purchaseOrderId, cancellationToken);
        if (encumbrance is null)
            return;

        var liquidationTotal = details.Sum(d => acceptedByLine[d.Id] * (d.UnitCost ?? 0m));
        if (liquidationTotal <= 0)
            return;

        var lines = await context.EncumbranceLines
            .Where(l => l.EncumbranceId == encumbrance.Id)
            .OrderBy(l => l.Id)
            .ToListAsync(cancellationToken);
        if (lines.Count == 0)
            return;

        Liquidate(liquidationTotal, lines);

        if (encumbrance.Status is EncumbranceStatus.Active or EncumbranceStatus.PartiallyLiquidated)
        {
            var remainingCapacity = lines.Sum(l => l.Amount - l.LiquidatedAmount);
            encumbrance.Status = remainingCapacity <= 0
                ? EncumbranceStatus.FullyLiquidated
                : EncumbranceStatus.PartiallyLiquidated;
        }

        encumbrance.LastModified = DateTimeOffset.UtcNow;
    }

    private static void Liquidate(decimal amount, List<EncumbranceLine> lines)
    {
        var capacities = lines.Select(l => Math.Max(0m, l.Amount - l.LiquidatedAmount)).ToList();
        var totalCapacity = capacities.Sum();
        var toLiquidate = Math.Min(amount, totalCapacity);
        if (toLiquidate <= 0)
            return;

        var distributed = 0m;
        for (var i = 0; i < lines.Count; i++)
        {
            if (capacities[i] <= 0)
                continue;

            var share = Math.Min(toLiquidate * capacities[i] / totalCapacity, capacities[i]);
            lines[i].LiquidatedAmount += share;
            distributed += share;
        }

        var leftover = toLiquidate - distributed;
        for (var i = 0; leftover > 0 && i < lines.Count; i++)
        {
            var capacity = Math.Max(0m, lines[i].Amount - lines[i].LiquidatedAmount);
            var addition = Math.Min(capacity, leftover);
            lines[i].LiquidatedAmount += addition;
            leftover -= addition;
        }
    }
}
