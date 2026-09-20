# DEP-031: قرارات ميزة إشعار الاستلام (GRN) — الاحتساب بالمقبول وإغلاق الفجوات

- **التاريخ**: 2026-09-20
- **الحالة**: معتمد
- **السياق**: اكتشاف ميزة إشعار الاستلام (`specs/062-goods-receipt-note/plan/feature-context-goods-receipt-note.md`) أظهر أن FR-042/043/044/049/050 في `specs/047` لم تكن منفَّذة فعليًا رغم تعليم مهامها كمكتملة: لا منع استلام زائد، والتأكيد يحدّث أمر الشراء بـ `ReceivedQuantity` ويتجاهل المقبول/المرفوض، ولا ترحيل مخزني (`StockTransaction`) ولا تحرير التزامات (`LiquidatedAmount`)، والمطابقة الثلاثية شكلية.

## القرارات

1. **Q1=A — النطاق**: إغلاق الفجوات المالية/المخزنية فقط + إصلاحات واجهة لازمة. لا سجل حالات/مرفقات/طباعة/إشعارات في هذه الجولة.
2. **Q2=A — الاحتساب بالمقبول**: `PurchaseOrderDetail.ReceivedQuantity` يُزاد بـ `AcceptedQuantity` (وليس المستلم)، و`RemainingQuantity = OrderedQuantity − ReceivedQuantity`. `ReceivedQuantity` في الإشعار يبقى مسجّلًا للمعلومة. أي كمية مرفوضة تبقى ضمن المتبقي ويمكن استلامها لاحقًا.
3. **Q3=A — رفض قاطع للاستلام الزائد**: التحقق عند الإنشاء وعند التأكيد مقابل المتبقي الحي، برسالة عربية: «الكمية المستلمة تتجاوز الكمية المتبقية». لا نسبة سماح.
4. **Q2/Q3 — اشتقاق المقبول/المرفوض**: `accepted = AcceptedQuantity ?? (Received − Rejected ?? 0)` و`rejected = RejectedQuantity ?? (Received − Accepted)`، ويُشترط `accepted + rejected = received` وكلاهما ≥ 0.
5. **Q5=A — التكامل**: عند التأكيد تُرحَّل `StockTransaction` (نوع `Receipt`، مرجع `GoodsReceiptNote`) لكل سطر مقبول، ويُحرَّر الالتزام بقيمة `Σ accepted × UnitCost` موزَّعة تناسبيًا على سطور الالتزام بسقف `Amount − LiquidatedAmount`. تُحدَّث حالة الالتزام إلى `PartiallyLiquidated`/`FullyLiquidated` فقط إذا كانت `Active` أو `PartiallyLiquidated` (لا نغيّر حالة `Draft` حفاظًا على دلالات `BudgetAvailabilityService`).
6. **Q5=A — المطابقة الثلاثية**: عند إنشاء/مطابقة فاتورة مورد: كمية كل سطر ≤ المقبول من سطر الإشعار المرجعي (إن وُجد) و≤ `ReceivedQuantity` (المقبول التراكمي) لبند أمر الشراء، ناقص ما فُوتر سابقًا في فواتير غير ملغاة. التجاوز → «الكمية المفوترة تتجاوز الكمية المقبولة من إشعار الاستلام».
7. **Q4=A — خارج النطاق**: عكس/إلغاء إشعار مؤكد، ومرتجعات المورد (Parking Lot في وثيقة الاكتشاف).

## التنفيذ

- `src/Application/Procurement/Commands/GoodsReceiptNotes/CreateGRN/CreateGRNCommandHandler.cs`
- `src/Application/Procurement/Commands/GoodsReceiptNotes/ConfirmGRN/ConfirmGRNCommandHandler.cs`
- `src/Application/Procurement/Commands/GoodsReceiptNotes/RejectGRN/RejectGRNCommandHandler.cs`
- `src/Application/Procurement/Commands/SupplierInvoices/Common/SupplierInvoiceQuantityGuard.cs`
- تسلسل `StockTransaction` (STX) في `DocumentSequenceService` و`DocumentSequenceSeedData`
- اختبارات: `tests/Application.UnitTests/Procurement/GoodsReceiptCommandTests.cs` (12 اختبارًا)

## البدائل المرفوضة

- **الاحتساب بالمستلم مع تسوية لاحقة للمرفوض (Q2=B)**: يُبقي أرصدة أمر الشراء مبالغًا فيها مؤقتًا ويصعّب المطابقة.
- **نسبة سماح للاستلام الزائد (Q3=B)**: لا طلب تشغيلي عليها، وتضيف إعدادات بلا استخدام.
- **تحديث حالة الالتزام من Draft عند الاستلام**: يغيّر دلالات `BudgetAvailabilityService` (يحتسب Active/PartiallyLiquidated فقط) خارج نطاق الميزة.
- **رقم حركة مخزنية مركّب من رقم الإشعار بدل التسلسل**: كسر توحيد ترقيم المستندات.

## الأثر

- تقارير تعتمد على `PurchaseOrderDetail.ReceivedQuantity` أصبحت تعني «المقبول التراكمي» — مقصود.
- لوحات المشتريات (`pendingReceipts`, `totalEncumbered`) تتحسن دقتها بعد التأكيد.
- متطلبات 047: FR-042/043/044/049/050 صارت منفَّذة ومغطاة باختبارات وحدة؛ اختبارات functional تحتاج بيئة Docker.
