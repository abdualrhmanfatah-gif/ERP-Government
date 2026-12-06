using ERP_Government.Application.Assets.Receipts.Common;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Application.FinancialSettings.Common.Services;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Inventory.Entities;
using ERP_Government.Domain.Procurement.Enums;
using FluentValidation;
using MediatR;

namespace ERP_Government.Application.Assets.Receipts.Commands.ExecuteReceipt;

/// <summary>
/// FR-030…FR-035b: the receipt's terminal step. Every accepted line becomes
/// exactly one asset card; a rejected line becomes nothing (FR-032).
/// </summary>
/// <param name="AssetGroupId">
/// The classification the received units are registered under. The reviewed
/// 23-table model puts no group column on the receipt header or line (§4.1, §4.2),
/// so the group is supplied at execution — the one moment a card is born — instead
/// of widening the approved schema.
/// </param>
[Authorize(Policy = PermissionCodes.AssetReceiptsExecute)]
public record ExecuteReceiptCommand(
    int AssetOperationId,
    int AssetGroupId) : IRequest<Result>;

public class ExecuteReceiptCommandHandler(
    IApplicationDbContext context,
    IDocumentSequenceService sequenceService) : IRequestHandler<ExecuteReceiptCommand, Result>
{
    public async Task<Result> Handle(ExecuteReceiptCommand request, CancellationToken ct)
    {
        // FR-030/FR-033: each source's remaining quantity is claimed by an atomic
        // conditional update (below), and the completion itself flips via a
        // compare-and-set — so a concurrent execution either takes the units or
        // leaves the state untouched, under any isolation configuration (R08).
        await using var transaction = await context.Database.BeginTransactionAsync(ct);

        var operation = await context.AssetOperations
            .FirstOrDefaultAsync(o => o.Id == request.AssetOperationId, ct);

        if (operation is null)
            return Result.Failure(
                ErrorCodes.Assets.ReceiptSourceInvalid, ErrorCategory.NotFound,
                "أمر الاستلام غير موجود", nameof(ExecuteReceiptCommand.AssetOperationId));

        if (operation.Status == AssetOperationStatus.Completed)
            return Result.Failure(
                ErrorCodes.Assets.ReceiptLineAlreadyAccepted, ErrorCategory.Conflict,
                "تم تنفيذ هذا الاستلام مسبقاً", nameof(ExecuteReceiptCommand.AssetOperationId));

        // FR-013/FR-022: a receipt executes once, from Approved. Executing a Draft
        // or Submitted copy would bypass the approval cycle entirely (R06).
        if (operation.Status != AssetOperationStatus.Approved)
            return Result.Failure(
                ErrorCodes.Assets.OperationContentLocked, ErrorCategory.BusinessRule,
                "لا يُنفَّذ أمر الاستلام إلا بعد اعتماده", nameof(ExecuteReceiptCommand.AssetOperationId));

        var receipt = await context.AssetReceipts
            .FirstOrDefaultAsync(r => r.AssetOperationId == request.AssetOperationId, ct);

        if (receipt is null)
            return Result.Failure(
                ErrorCodes.Assets.ReceiptSourceInvalid, ErrorCategory.NotFound,
                "أمر الاستلام غير موجود", nameof(ExecuteReceiptCommand.AssetOperationId));

        var lines = await context.AssetReceiptLines
            .Where(l => l.AssetOperationId == request.AssetOperationId)
            .OrderBy(l => l.LineNumber)
            .ToListAsync(ct);

        if (lines.Count == 0)
            return Result.Failure(
                ErrorCodes.Assets.ReceiptSourceInvalid, ErrorCategory.BusinessRule,
                "لا يمكن تنفيذ استلام بدون سطور", nameof(ExecuteReceiptCommand.AssetOperationId));

        // Every line must carry a decision before the cap can be evaluated against it.
        foreach (var line in lines.Where(l => l.InspectionStatus == AssetInspectionStatus.PendingInspection))
        {
            return Result.Failure(
                ErrorCodes.Assets.ReceiptLineNotInspected, ErrorCategory.BusinessRule,
                $"سطر الاستلام رقم {line.LineNumber} لم يتم فحصه",
                nameof(ExecuteReceiptCommand.AssetOperationId));
        }

        var accepted = lines
            .Where(l => l.InspectionStatus == AssetInspectionStatus.Accepted)
            .ToList();

        if (accepted.Any(l => l.AssetId.HasValue))
            return Result.Failure(
                ErrorCodes.Assets.ReceiptLineAlreadyAccepted, ErrorCategory.Conflict,
                "أحد سطور الاستلام مرتبط ببطاقة أصل مسبقاً",
                nameof(ExecuteReceiptCommand.AssetOperationId));

        // Every source is read once up front, so the cap, the item frozen onto each
        // card, and the UoM normalisation all come from the same snapshot instead of
        // a query per line.
        var stockTransactionIds = accepted
            .Where(l => l.SourceStockTransactionId.HasValue)
            .Select(l => l.SourceStockTransactionId!.Value)
            .Distinct()
            .ToList();

        var purchaseOrderDetailIds = accepted
            .Where(l => l.SourcePurchaseOrderDetailId.HasValue)
            .Select(l => l.SourcePurchaseOrderDetailId!.Value)
            .Distinct()
            .ToList();

        var stockTransactions = stockTransactionIds.Count == 0
            ? []
            : (await context.StockTransactions
                .Include(s => s.Item)
                .Where(s => stockTransactionIds.Contains(s.Id))
                .ToListAsync(ct))
            .ToDictionary(s => s.Id);

        var purchaseOrderDetails = purchaseOrderDetailIds.Count == 0
            ? []
            : (await context.PurchaseOrderDetails
                .Where(d => purchaseOrderDetailIds.Contains(d.Id))
                .ToListAsync(ct))
            .ToDictionary(d => d.Id);

        var itemIds = stockTransactions.Values.Select(s => s.ItemId)
            .Concat(purchaseOrderDetails.Values.Select(d => d.ItemId))
            .Distinct()
            .ToList();

        var unitIds = stockTransactions.Values.Select(s => s.UnitId)
            .Concat(purchaseOrderDetails.Values.Select(d => d.UnitId))
            .Distinct()
            .ToList();

        var itemUnits = itemIds.Count == 0
            ? []
            : (await context.ItemUnits
                .Where(iu => itemIds.Contains(iu.ItemId) && unitIds.Contains(iu.UnitId))
                .ToListAsync(ct))
            .ToDictionary(iu => (iu.ItemId, iu.UnitId));

        var units = unitIds.Count == 0
            ? []
            : (await context.Units
                .Where(u => unitIds.Contains(u.Id))
                .ToListAsync(ct))
            .ToDictionary(u => u.Id);

        var directItems = purchaseOrderDetailIds.Count == 0
            ? []
            : (await context.Items
                .Where(i => purchaseOrderDetails.Values.Select(d => d.ItemId).Contains(i.Id))
                .ToListAsync(ct))
            .ToDictionary(i => i.Id);

        // FR-033: a purchase-order detail is received once. Its stock side is a
        // confirmed goods receipt against the same detail; the asset side refuses
        // that detail alone, because one order may legitimately mix stock-managed
        // items received through the warehouse with non-stock items received here.
        var stockReceivedDetailIds = purchaseOrderDetailIds.Count == 0 || receipt.SourcePurchaseOrderId is null
            ? new List<int>()
            : await context.GoodsReceiptNoteDetails
                .Where(d => purchaseOrderDetailIds.Contains(d.PurchaseOrderDetailId)
                    && d.GoodsReceiptNote.PurchaseOrderId == receipt.SourcePurchaseOrderId
                    && d.GoodsReceiptNote.Status == Domain.Procurement.Enums.GRNStatus.Confirmed)
                .Select(d => d.PurchaseOrderDetailId)
                .Distinct()
                .ToListAsync(ct);

        // A source's quantity is expressed in its own unit while a receipt line is
        // one base unit, so the two are only comparable after normalisation (FR-030,
        // data-model §4.2). The transaction's own factor wins, then the item's unit
        // conversion, then the unit's conversion to base; an unconfigured unit is 1:1.
        decimal ConversionFactorFor(int itemId, int unitId, decimal? sourceFactor)
        {
            if (sourceFactor.HasValue)
                return sourceFactor.Value;

            if (itemUnits.TryGetValue((itemId, unitId), out var itemUnit))
                return itemUnit.ConversionFactor;

            if (units.TryGetValue(unitId, out var unit) && unit.ConversionToBase.HasValue)
                return unit.ConversionToBase.Value;

            return 1m;
        }

        // FR-027: the stock source is revalidated at execution — the same checks
        // that admitted the line are replayed against the current state, so a
        // source reversed or redirected since the line was added cannot execute.
        foreach (var acceptedStockLine in accepted.Where(l => l.SourceStockTransactionId.HasValue))
        {
            if (!stockTransactions.TryGetValue(
                    acceptedStockLine.SourceStockTransactionId!.Value, out var stockTransaction))
                return Result.Failure(
                    ErrorCodes.Assets.ReceiptSourceInvalid, ErrorCategory.NotFound,
                    "حركة المخزون المصدر غير موجودة",
                    nameof(ExecuteReceiptCommand.AssetOperationId));

            if (stockTransaction.IsReversed)
                return Result.Failure(
                    ErrorCodes.Assets.ReceiptSourceReversed, ErrorCategory.BusinessRule,
                    "حركة المخزون المصدر معكوسة",
                    nameof(ExecuteReceiptCommand.AssetOperationId));

            if (!string.Equals(
                    stockTransaction.ReferenceType,
                    ReceiptSourceTypes.AssetDirectedReferenceType,
                    StringComparison.OrdinalIgnoreCase))
                return Result.Failure(
                    ErrorCodes.Assets.ReceiptSourceNotAssetDirected, ErrorCategory.BusinessRule,
                    "حركة المخزون ليست موجهة لاستلام أصول",
                    nameof(ExecuteReceiptCommand.AssetOperationId));

            // FR-035a: the issue path receives stock-managed items only.
            if (stockTransaction.Item is { IsStockManaged: false })
                return Result.Failure(
                    ErrorCodes.Assets.ItemIsStockManaged, ErrorCategory.BusinessRule,
                    "الصنف غير مخزني؛ يجب الاستلام بالاكتساب المباشر",
                    nameof(ExecuteReceiptCommand.AssetOperationId));
        }

        foreach (var acceptedDirectLine in accepted.Where(l => l.SourcePurchaseOrderDetailId.HasValue))
        {
            var detailId = acceptedDirectLine.SourcePurchaseOrderDetailId!.Value;

            if (stockReceivedDetailIds.Contains(detailId))
                return Result.Failure(
                    ErrorCodes.Assets.ReceiptSourceInvalid, ErrorCategory.BusinessRule,
                    "بند أمر الشراء مُستلم مسبقًا في المخزون؛ لا يمكن استلامه مرة أخرى في الأصول",
                    nameof(ExecuteReceiptCommand.AssetOperationId));

            if (!purchaseOrderDetails.TryGetValue(detailId, out var detail))
                return Result.Failure(
                    ErrorCodes.Assets.ReceiptSourceInvalid, ErrorCategory.NotFound,
                    "بند أمر الشراء المصدر غير موجود",
                    nameof(ExecuteReceiptCommand.AssetOperationId));

            if (receipt.SourcePurchaseOrderId is null || detail.PurchaseOrderId != receipt.SourcePurchaseOrderId)
                return Result.Failure(
                    ErrorCodes.Assets.ReceiptSourceInvalid, ErrorCategory.BusinessRule,
                    "بند أمر الشراء لا ينتمي إلى أمر الشراء الخاص بأمر الاستلام",
                    nameof(ExecuteReceiptCommand.AssetOperationId));

            if (!directItems.TryGetValue(detail.ItemId, out var directItem))
                return Result.Failure(
                    ErrorCodes.Assets.ReceiptSourceInvalid, ErrorCategory.NotFound,
                    "الصنف المرتبط ببند أمر الشراء غير موجود",
                    nameof(ExecuteReceiptCommand.AssetOperationId));

            // FR-035b at execution: the direct path is for non-stock items only.
            if (directItem.IsStockManaged)
                return Result.Failure(
                    ErrorCodes.Assets.ItemIsStockManaged, ErrorCategory.BusinessRule,
                    "الصنف مخزني؛ يجب أن يمر عبر الصرف المخزني",
                    nameof(ExecuteReceiptCommand.AssetOperationId));
        }

        // FR-030: the cap is cumulative across documents and enforced by the claim:
        // one conditional UPDATE per source reserves its units inside this
        // transaction. The WHERE re-reads the committed counter at execution time,
        // so two concurrent executions serialize on the row's write lock — the loser
        // sees zero affected rows and refuses (R08).
        foreach (var source in accepted
            .Where(l => l.SourceStockTransactionId.HasValue)
            .GroupBy(l => l.SourceStockTransactionId!.Value)
            .OrderBy(g => g.Key))
        {
            var stockTransaction = stockTransactions[source.Key];
            var factor = ConversionFactorFor(
                stockTransaction.ItemId, stockTransaction.UnitId, stockTransaction.ConversionFactor);
            var need = source.Count();

            var reserved = await context.StockTransactions
                .Where(s => s.Id == source.Key
                    && !s.IsReversed
                    && s.Quantity * factor - s.AssetUnitsConsumedBase >= need)
                .ExecuteUpdateAsync(
                    u => u.SetProperty(
                        s => s.AssetUnitsConsumedBase, s => s.AssetUnitsConsumedBase + need),
                    ct);

            if (reserved == 0)
                return Result.Failure(
                    ErrorCodes.Assets.ReceiptQuantityExceeded, ErrorCategory.BusinessRule,
                    "عدد الوحدات المقبولة يتجاوز الكمية المتاحة من المصدر",
                    nameof(ExecuteReceiptCommand.AssetOperationId));
        }

        foreach (var source in accepted
            .Where(l => l.SourcePurchaseOrderDetailId.HasValue)
            .GroupBy(l => l.SourcePurchaseOrderDetailId!.Value)
            .OrderBy(g => g.Key))
        {
            var detail = purchaseOrderDetails[source.Key];
            var factor = ConversionFactorFor(detail.ItemId, detail.UnitId, null);
            var need = source.Count();

            var reserved = await context.PurchaseOrderDetails
                .Where(d => d.Id == source.Key
                    && d.RemainingQuantity * factor - d.AssetUnitsConsumedBase >= need)
                .ExecuteUpdateAsync(
                    u => u.SetProperty(
                        d => d.AssetUnitsConsumedBase, d => d.AssetUnitsConsumedBase + need),
                    ct);

            if (reserved == 0)
                return Result.Failure(
                    ErrorCodes.Assets.ReceiptQuantityExceeded, ErrorCategory.BusinessRule,
                    "عدد الوحدات المقبولة يتجاوز الكمية المتاحة من المصدر",
                    nameof(ExecuteReceiptCommand.AssetOperationId));
        }

        // FR-031/FR-032: one accepted line → exactly one card, carrying the item
        // inferred from its own source. The card is created once and never rebound,
        // so the item is frozen from this point on. Rejected lines get no card and
        // therefore no recognition.
        foreach (var line in accepted)
        {
            var itemId = line.SourceStockTransactionId is int stockId
                ? stockTransactions[stockId].ItemId
                : purchaseOrderDetails[line.SourcePurchaseOrderDetailId!.Value].ItemId;

            var card = new Asset
            {
                Code = await sequenceService.GenerateNextNumberAsync("Asset", ct),
                Name = line.Description,
                Description = line.Notes,
                AssetGroupId = request.AssetGroupId,
                ItemId = itemId,
                LocationId = receipt.LocationId,
                EmployeeId = receipt.ReceivedByEmployeeId,
                SerialNumber = line.SerialNumber,
                Condition = line.Condition,
                Status = AssetAssetStatus.Draft,
                Notes = line.Notes
            };

            context.Assets.Add(card);
            // Bind through the navigation so the asset's key (still unset until
            // save) propagates to the line instead of copying a zero value (FR-032).
            line.Asset = card;
        }

        // FR-013c: the completion claim is itself atomic — a duplicate execution
        // cannot flip the status past its Approved window, so two concurrent
        // executions of the same receipt cannot both create cards for one line.
        var completed = await context.AssetOperations
            .Where(o => o.Id == request.AssetOperationId
                && o.Status == AssetOperationStatus.Approved)
            .ExecuteUpdateAsync(
                u => u.SetProperty(o => o.Status, AssetOperationStatus.Completed), ct);

        if (completed == 0)
            return Result.Failure(
                ErrorCodes.Assets.ReceiptLineAlreadyAccepted, ErrorCategory.Conflict,
                "تم تنفيذ هذا الاستلام مسبقاً", nameof(ExecuteReceiptCommand.AssetOperationId));

        receipt.ReceivedAt = DateTimeOffset.UtcNow;

        await context.SaveChangesAsync(ct);

        // Nothing past the claims can create a second consumption of the
        // sources; the commit seals the reservation this execution made.
        await transaction.CommitAsync(ct);

        return Result.Success();
    }
}

public class ExecuteReceiptCommandValidator : AbstractValidator<ExecuteReceiptCommand>
{
    public ExecuteReceiptCommandValidator()
    {
        RuleFor(x => x.AssetOperationId)
            .GreaterThan(0).WithMessage("أمر الاستلام مطلوب");

        RuleFor(x => x.AssetGroupId)
            .GreaterThan(0).WithMessage("مجموعة الأصول مطلوبة");
    }
}
