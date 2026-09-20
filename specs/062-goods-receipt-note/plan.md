# Plan: إشعار استلام — إغلاق الفجوات

## Backend

1. `CreateGRNCommandHandler`: تحميل بنود أمر الشراء، اشتقاق الكميات/التكلفة، ضبط `ReceivedBy`، التحقق من الزائد والمقبول/المرفوض.
2. `ConfirmGRNCommandHandler`: تحقق حي من الزائد قبل التحديث، الاحتساب بالمقبول، ترحيل `StockTransaction`، تحرير `EncumbranceLine.LiquidatedAmount`، سجل الحالة.
3. `RejectGRNCommandHandler`: سجل حالة.
4. `CreateSupplierInvoiceCommandHandler` + `MatchSupplierInvoiceCommandHandler`: تحقق ثلاثي (GRN accepted / PO received ناقص المُفوتر).
5. `DocumentSequenceService` + `DocumentSequenceSeedData`: إضافة تسلسل `StockTransaction` (STX).

## Frontend

6. `GRNCreatePage`: إلزام `purchaseOrderId`، إرسال `grnDate`، عرض أمر الشراء للقراءة فقط.
7. `GRNDetailPage`: حوار تأكيد قبل الاعتماد.
8. `routes.tsx`: صلاحيات مسارات GRN.
9. `PurchaseOrderDetailPage`: زر إنشاء إشعار استلام.

## Tests

10. `tests/Application.UnitTests/Procurement/GoodsReceiptCommandTests.cs` (InMemory): GRN-001…010.

## Docs

11. `specs/062-goods-receipt-note/tasks.md`، `docs/decision-records/DEP-0NN`، ملاحظة في `specs/047-procurement-lifecycle/tasks.md`.

## Risks

- تغيير دلالة `PurchaseOrderDetail.ReceivedQuantity` إلى المقبول قد يؤثر على تقارير تعتمد عليها (لوحات/مطابقة) — مقصود بقرار Q2=A ويُغطّى باختبارات.
- InMemory لا يحاكي RowVersion/المعاملات؛ الذرّية مضمونة ببنية المعالج (تحقق قبل الكتابة + SaveChanges واحد).
