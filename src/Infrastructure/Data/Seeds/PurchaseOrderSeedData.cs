using ERP_Government.Domain.Procurement.Entities;
using ERP_Government.Domain.Procurement.Enums;

namespace ERP_Government.Infrastructure.Data.Seeds;

/// <summary>
/// Purchase order seed data — 2 purchase orders with details.
/// Monetary amounts (estimates, prices, totals) are zeroed: the seed carries no
/// financial figures. Quantities and the neutral ExchangeRate = 1 (base currency) are kept.
/// </summary>
public static class PurchaseOrderSeedData
{
    public static List<PurchaseRequest> GetPurchaseRequests() =>
    [
        new()
        {
            RequestNumber = "PR-2026-001",
            RequestDate = new DateTime(2026, 1, 15),
            RequiredDate = new DateOnly(2026, 2, 15),
            DepartmentId = 1,
            CostCenterId = 1,
            RequesterId = 3,
            RequesterName = "محمد حسن",
            Priority = PurchaseRequestPriority.High,
            Status = PurchaseRequestStatus.Approved,
            TotalEstimatedCost = 0m,
            Notes = "طلب شراء أقلام حبر للمؤسسة"
        },
        new()
        {
            RequestNumber = "PR-2026-002",
            RequestDate = new DateTime(2026, 1, 20),
            RequiredDate = new DateOnly(2026, 3, 1),
            DepartmentId = 2,
            CostCenterId = 2,
            RequesterId = 2,
            RequesterName = "فاطمة علي",
            Priority = PurchaseRequestPriority.Normal,
            Status = PurchaseRequestStatus.Approved,
            TotalEstimatedCost = 0m,
            Notes = "طلب شراء كراسي مكتبية"
        },
    ];

    public static List<PurchaseRequestDetail> GetPurchaseRequestDetails() =>
    [
        new()
        {
            PurchaseRequestId = 1,
            ItemId = 1,
            UnitId = 1,
            RequestedQuantity = 100,
            ApprovedQuantity = 100,
            UnitCostEstimate = 0m,
            TotalCostEstimate = 0m,
            Notes = "أقلام حبر للمؤسسة"
        },
        new()
        {
            PurchaseRequestId = 2,
            ItemId = 2,
            UnitId = 1,
            RequestedQuantity = 50,
            ApprovedQuantity = 50,
            UnitCostEstimate = 0m,
            TotalCostEstimate = 0m,
            Notes = "كراسي مكتبية للأقسام"
        },
    ];

    public static List<PurchaseOrder> GetPurchaseOrders() =>
    [
        new()
        {
            PONumber = "PO-2026-001",
            PODate = new DateTime(2026, 1, 20),
            PurchaseRequestId = 1,
            SupplierPartyId = 1,
            WarehouseId = 1,
            CurrencyCode = "YER",
            ExchangeRate = 1m,
            SubTotal = 0m,
            DiscountAmount = 0m,
            TaxAmount = 0m,
            ShippingCost = 0m,
            OtherCharges = 0m,
            GrandTotal = 0m,
            PaymentTerms = "الدفع خلال 30 يوماً من تاريخ الاستلام",
            DeliveryTerms = "التوصيل إلى المخزن الرئيسي",
            ExpectedDeliveryDate = new DateTime(2026, 2, 15),
            Status = PurchaseOrderStatus.Draft,
            Notes = "طلب شراء أقلام حبر"
        },
        new()
        {
            PONumber = "PO-2026-002",
            PODate = new DateTime(2026, 1, 25),
            PurchaseRequestId = 2,
            SupplierPartyId = 1,
            WarehouseId = 2,
            CurrencyCode = "YER",
            ExchangeRate = 1m,
            SubTotal = 0m,
            DiscountAmount = 0m,
            TaxAmount = 0m,
            ShippingCost = 0m,
            OtherCharges = 0m,
            GrandTotal = 0m,
            PaymentTerms = "الدفع خلال 45 يوماً من تاريخ الاستلام",
            DeliveryTerms = "التوصيل إلى المخزن الفرعي",
            ExpectedDeliveryDate = new DateTime(2026, 3, 1),
            Status = PurchaseOrderStatus.Draft,
            Notes = "طلب شراء كراسي مكتبية"
        },
    ];

    public static List<PurchaseOrderDetail> GetPurchaseOrderDetails() =>
    [
        new()
        {
            PurchaseOrderId = 1,
            PurchaseRequestDetailId = 1,
            ItemId = 1,
            UnitId = 1,
            OrderedQuantity = 100,
            ReceivedQuantity = 0,
            RemainingQuantity = 100,
            UnitPrice = 0m,
            DiscountPercent = null,
            DiscountAmount = 0m,
            NetUnitPrice = 0m,
            TaxPercent = null,
            TaxAmount = 0m,
            LineTotal = 0m,
            LineTotalWithTax = 0m,
            ExpectedDeliveryDate = new DateTime(2026, 2, 15),
            Status = PurchaseOrderDetailStatus.Pending,
            Notes = "أقلام حبر للمؤسسة"
        },
        new()
        {
            PurchaseOrderId = 2,
            PurchaseRequestDetailId = 2,
            ItemId = 2,
            UnitId = 1,
            OrderedQuantity = 50,
            ReceivedQuantity = 0,
            RemainingQuantity = 50,
            UnitPrice = 0m,
            DiscountPercent = null,
            DiscountAmount = 0m,
            NetUnitPrice = 0m,
            TaxPercent = null,
            TaxAmount = 0m,
            LineTotal = 0m,
            LineTotalWithTax = 0m,
            ExpectedDeliveryDate = new DateTime(2026, 3, 1),
            Status = PurchaseOrderDetailStatus.Pending,
            Notes = "كراسي مكتبية للأقسام"
        },
    ];
}
