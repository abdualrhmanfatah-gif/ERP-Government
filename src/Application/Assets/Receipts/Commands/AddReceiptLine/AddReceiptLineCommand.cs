using ERP_Government.Application.Assets.Receipts.Common;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Assets.Entities;
using FluentValidation;
using MediatR;

namespace ERP_Government.Application.Assets.Receipts.Commands.AddReceiptLine;

/// <summary>
/// FR-025…FR-029: adds one physical unit to a draft receipt, bound to exactly one
/// source. One source may feed many lines (FR-029); the quantity cap is FR-030's
/// job and is evaluated at execution, not here.
/// </summary>
[Authorize(Policy = PermissionCodes.AssetReceiptsPrepare)]
public record AddReceiptLineCommand(
    int AssetOperationId,
    int? SourceStockTransactionId,
    int? SourcePurchaseOrderDetailId,
    string Description,
    string? SerialNumber,
    string? Notes) : IRequest<Result<int>>;

public class AddReceiptLineCommandHandler(
    IApplicationDbContext context) : IRequestHandler<AddReceiptLineCommand, Result<int>>
{
    public async Task<Result<int>> Handle(AddReceiptLineCommand request, CancellationToken ct)
    {
        // FR-026: exactly one source, never both and never neither.
        var hasStockSource = request.SourceStockTransactionId.HasValue;
        var hasOrderSource = request.SourcePurchaseOrderDetailId.HasValue;

        if (!hasStockSource && !hasOrderSource)
            return Result<int>.Failure(
                ErrorCodes.Assets.ReceiptLineSourceRequired, ErrorCategory.Validation,
                "يجب تحديد مصدر واحد للاستلام",
                nameof(AddReceiptLineCommand.SourceStockTransactionId));

        if (hasStockSource && hasOrderSource)
            return Result<int>.Failure(
                ErrorCodes.Assets.ReceiptLineSourceConflicted, ErrorCategory.Validation,
                "لا يمكن تحديد أكثر من مصدر واحد للاستلام",
                nameof(AddReceiptLineCommand.SourceStockTransactionId));

        var header = await context.AssetReceipts
            .FirstOrDefaultAsync(r => r.AssetOperationId == request.AssetOperationId, ct);

        if (header is null)
            return Result<int>.Failure(
                ErrorCodes.Assets.ReceiptSourceInvalid, ErrorCategory.NotFound,
                "أمر الاستلام غير موجود", nameof(AddReceiptLineCommand.AssetOperationId));

        // FR-013/FR-022: assembling content is a Draft-only action. A submitted copy
        // is corrected through its return-for-correction cycle, never in place.
        var operationStatus = await context.AssetOperations
            .Where(o => o.Id == request.AssetOperationId)
            .Select(o => o.Status)
            .FirstOrDefaultAsync(ct);

        if (operationStatus != Domain.Assets.Enums.AssetOperationStatus.Draft)
            return Result<int>.Failure(
                ErrorCodes.Assets.OperationContentLocked, ErrorCategory.BusinessRule,
                "يسمح بإضافة الأسطر فقط إلى أمر استلام في المسودة",
                nameof(AddReceiptLineCommand.AssetOperationId));

        var isStockSource = header.SourceType == Domain.Assets.Enums.AssetReceiptSource.InventoryIssue;

        // The line's source must match the header's declared source type.
        if (isStockSource != hasStockSource)
            return Result<int>.Failure(
                ErrorCodes.Assets.ReceiptSourceInvalid, ErrorCategory.Validation,
                "مصدر السطر لا يطابق نوع مصدر أمر الاستلام",
                nameof(AddReceiptLineCommand.SourceStockTransactionId));

        int? itemId = null;

        if (hasStockSource)
        {
            // FR-027: valid, not reversed, asset-directed.
            var stockTransaction = await context.StockTransactions
                .Include(s => s.Item)
                .FirstOrDefaultAsync(s => s.Id == request.SourceStockTransactionId!.Value, ct);

            if (stockTransaction is null)
                return Result<int>.Failure(
                    ErrorCodes.Assets.ReceiptSourceInvalid, ErrorCategory.NotFound,
                    "حركة المخزون المصدر غير موجودة",
                    nameof(AddReceiptLineCommand.SourceStockTransactionId));

            if (stockTransaction.IsReversed)
                return Result<int>.Failure(
                    ErrorCodes.Assets.ReceiptSourceReversed, ErrorCategory.BusinessRule,
                    "حركة المخزون المصدر معكوسة",
                    nameof(AddReceiptLineCommand.SourceStockTransactionId));

            if (!string.Equals(
                    stockTransaction.ReferenceType,
                    ReceiptSourceTypes.AssetDirectedReferenceType,
                    StringComparison.OrdinalIgnoreCase))
            {
                return Result<int>.Failure(
                    ErrorCodes.Assets.ReceiptSourceNotAssetDirected, ErrorCategory.BusinessRule,
                    "حركة المخزون ليست موجهة لاستلام أصول",
                    nameof(AddReceiptLineCommand.SourceStockTransactionId));
            }

            // FR-035a: a non-stock-managed item has no inventory movement at all.
            if (stockTransaction.Item is { IsStockManaged: false })
                return Result<int>.Failure(
                    ErrorCodes.Assets.ItemIsStockManaged, ErrorCategory.BusinessRule,
                    "الصنف غير مخزني؛ يجب الاستلام بالاكتساب المباشر",
                    nameof(AddReceiptLineCommand.SourceStockTransactionId));

            itemId = stockTransaction.ItemId;
        }
        else
        {
            // FR-028: the detail must belong to the header's own purchase order.
            var detail = await context.PurchaseOrderDetails
                .FirstOrDefaultAsync(d => d.Id == request.SourcePurchaseOrderDetailId!.Value, ct);

            if (detail is null)
                return Result<int>.Failure(
                    ErrorCodes.Assets.ReceiptSourceInvalid, ErrorCategory.NotFound,
                    "بند أمر الشراء المصدر غير موجود",
                    nameof(AddReceiptLineCommand.SourcePurchaseOrderDetailId));

            if (header.SourcePurchaseOrderId is null || detail.PurchaseOrderId != header.SourcePurchaseOrderId)
                return Result<int>.Failure(
                    ErrorCodes.Assets.ReceiptSourceInvalid, ErrorCategory.BusinessRule,
                    "بند أمر الشراء لا ينتمي إلى أمر الشراء الخاص بأمر الاستلام",
                    nameof(AddReceiptLineCommand.SourcePurchaseOrderDetailId));

            // FR-035b: a stock-managed item reaches assets only through the inventory
            // issue path; the direct-acquisition path rejects it outright so the stock
            // chain and the asset chain cannot fork.
            var item = await context.Items
                .FirstOrDefaultAsync(i => i.Id == detail.ItemId, ct);

            if (item is null)
                return Result<int>.Failure(
                    ErrorCodes.Assets.ReceiptSourceInvalid, ErrorCategory.NotFound,
                    "الصنف المرتبط ببند أمر الشراء غير موجود",
                    nameof(AddReceiptLineCommand.SourcePurchaseOrderDetailId));

            if (item.IsStockManaged)
                return Result<int>.Failure(
                    ErrorCodes.Assets.ItemIsStockManaged, ErrorCategory.BusinessRule,
                    "الصنف مخزني؛ يجب أن يمر عبر الصرف المخزني",
                    nameof(AddReceiptLineCommand.SourcePurchaseOrderDetailId));

            itemId = detail.ItemId;
        }

        // FR-025: one physical unit per line, so line numbers are a plain sequence
        // per receipt. Zero lines means the first line is 1.
        var lastLineNumber = await context.AssetReceiptLines
            .Where(l => l.AssetOperationId == request.AssetOperationId)
            .OrderByDescending(l => l.LineNumber)
            .Select(l => l.LineNumber)
            .FirstOrDefaultAsync(ct);

        var line = new AssetReceiptLine
        {
            AssetOperationId = request.AssetOperationId,
            LineNumber = lastLineNumber + 1,
            SourceStockTransactionId = request.SourceStockTransactionId,
            SourcePurchaseOrderDetailId = request.SourcePurchaseOrderDetailId,
            Description = request.Description,
            SerialNumber = request.SerialNumber,
            Notes = request.Notes
        };

        context.AssetReceiptLines.Add(line);
        await context.SaveChangesAsync(ct);

        return Result<int>.Success(line.Id);
    }
}

public class AddReceiptLineCommandValidator : AbstractValidator<AddReceiptLineCommand>
{
    public AddReceiptLineCommandValidator()
    {
        RuleFor(x => x.AssetOperationId)
            .GreaterThan(0).WithMessage("أمر الاستلام مطلوب");

        RuleFor(x => x.Description)
            .NotEmpty().WithMessage("وصف الوحدة مطلوب")
            .MaximumLength(500).WithMessage("الوصف لا يتجاوز 500 حرف");

        RuleFor(x => x.SerialNumber)
            .MaximumLength(100).WithMessage("الرقم التسلسلي لا يتجاوز 100 حرف");

        RuleFor(x => x.Notes)
            .MaximumLength(2000).WithMessage("الملاحظات لا تتجاوز 2000 حرف");
    }
}
