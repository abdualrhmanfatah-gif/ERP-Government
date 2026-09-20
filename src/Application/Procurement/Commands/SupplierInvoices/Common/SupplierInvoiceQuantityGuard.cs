using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Domain.Procurement.Enums;

namespace ERP_Government.Application.Procurement.Commands.SupplierInvoices.Common;

internal record SupplierInvoiceQuantityLine(int PurchaseOrderDetailId, int? GoodsReceiptNoteDetailId, decimal Quantity);

internal static class SupplierInvoiceQuantityGuard
{
    public static async Task<string?> ValidateAsync(
        IApplicationDbContext context,
        int purchaseOrderId,
        IEnumerable<SupplierInvoiceQuantityLine> lines,
        int? excludeInvoiceId,
        CancellationToken cancellationToken)
    {
        var lineList = lines.ToList();

        var poDetails = await context.PurchaseOrderDetails
            .Where(d => d.PurchaseOrderId == purchaseOrderId)
            .ToListAsync(cancellationToken);
        var poDetailById = poDetails.ToDictionary(d => d.Id);

        foreach (var line in lineList)
        {
            if (!poDetailById.ContainsKey(line.PurchaseOrderDetailId))
                return "بند أمر الشراء غير موجود أو لا يتبع أمر الشراء المحدد.";

            if (line.Quantity <= 0)
                return "كمية الفاتورة يجب أن تكون أكبر من صفر.";
        }

        var cancelledInvoiceIds = context.SupplierInvoices
            .Where(i => i.Status == SupplierInvoiceStatus.Cancelled)
            .Select(i => i.Id);

        var requestedByPoDetail = lineList
            .GroupBy(l => l.PurchaseOrderDetailId)
            .ToDictionary(g => g.Key, g => g.Sum(l => l.Quantity));

        foreach (var (poDetailId, requested) in requestedByPoDetail)
        {
            var invoiced = await context.SupplierInvoiceDetails
                .Where(d => d.PurchaseOrderDetailId == poDetailId
                            && d.SupplierInvoiceId != excludeInvoiceId
                            && !cancelledInvoiceIds.Contains(d.SupplierInvoiceId))
                .SumAsync(d => (decimal?)d.Quantity, cancellationToken) ?? 0m;

            if (invoiced + requested > poDetailById[poDetailId].ReceivedQuantity)
                return "الكمية المفوترة تتجاوز الكمية المقبولة من إشعار الاستلام.";
        }

        var grnDetailIds = lineList
            .Where(l => l.GoodsReceiptNoteDetailId is not null)
            .Select(l => l.GoodsReceiptNoteDetailId!.Value)
            .Distinct()
            .ToList();

        foreach (var grnDetailId in grnDetailIds)
        {
            var grnDetail = await context.GoodsReceiptNoteDetails
                .FirstOrDefaultAsync(d => d.Id == grnDetailId, cancellationToken);
            if (grnDetail is null)
                return "سطر إشعار الاستلام غير موجود.";

            var grn = await context.GoodsReceiptNotes.FindAsync(grnDetail.GRNId, cancellationToken);
            if (grn is null || grn.PurchaseOrderId != purchaseOrderId || grn.Status != GRNStatus.Confirmed)
                return "سطر إشعار الاستلام غير مؤكد أو لا يتبع أمر الشراء المحدد.";

            var accepted = grnDetail.AcceptedQuantity
                ?? (grnDetail.ReceivedQuantity - (grnDetail.RejectedQuantity ?? 0m));
            if (accepted < 0)
                return "بيانات إشعار الاستلام غير متسقة.";

            var requested = lineList
                .Where(l => l.GoodsReceiptNoteDetailId == grnDetailId)
                .Sum(l => l.Quantity);

            var invoiced = await context.SupplierInvoiceDetails
                .Where(d => d.GoodsReceiptNoteDetailId == grnDetailId
                            && d.SupplierInvoiceId != excludeInvoiceId
                            && !cancelledInvoiceIds.Contains(d.SupplierInvoiceId))
                .SumAsync(d => (decimal?)d.Quantity, cancellationToken) ?? 0m;

            if (invoiced + requested > accepted)
                return "الكمية المفوترة تتجاوز الكمية المقبولة من إشعار الاستلام.";
        }

        return null;
    }
}
