# Spec: إشعار استلام — إغلاق الفجوات المالية/المخزنية

**Input**: `specs/062-goods-receipt-note/plan/feature-context-goods-receipt-note.md` (قرارات Q1–Q5 محسومة 2026-09-20)

**Scope decision (Q1=A)**: منع الاستلام الزائد + الاحتساب بالمقبول + ترحيل مخزني وتحرير التزامات + مطابقة ثلاثية حقيقية + إصلاحات واجهة لازمة. لا سجل حالات/مرفقات/طباعة/إشعارات.

## Functional Requirements

- **GRN-001** عند إنشاء إشعار: تُشتق `OrderedQuantity` و`RemainingQuantity` و`UnitCost`/`TotalCost` من بند أمر الشراء (لا تُقبل من العميل)، ويُضبط `ReceivedBy` من المستخدم الحالي إن لم يُرسل، و`GRNDate` مطلوب.
- **GRN-002** (Q3=A) إذا تجاوزت `ReceivedQuantity` الكمية المتبقية لأمر الشراء عند الإنشاء → فشل برسالة عربية: «الكمية المستلمة تتجاوز الكمية المتبقية»، وإذا كان بند أمر الشراء لا يتبع الأمر المُرسل → فشل.
- **GRN-003** (Q2=A) احتساب المقبول: `AcceptedQuantity ?? (ReceivedQuantity − RejectedQuantity ?? 0)`، و`RejectedQuantity ?? (ReceivedQuantity − AcceptedQuantity)`؛ يجب أن يساوي `المقبول + المرفوض = المستلم`، وكلاهما ≥ 0، وإلا فشل برسالة عربية.
- **GRN-004** عند التأكيد يُعاد التحقق من الكمية المستلمة مقابل المتبقي **الحي** (قد يتغير بين الإنشاء والتأكيد)؛ أي تجاوز يفشل الطلب كاملًا قبل أي تحديث (ذرّية).
- **GRN-005** عند التأكيد تُحدَّث أرصدة أمر الشراء بـ `AcceptedQuantity` فقط: `ReceivedQuantity += accepted`، `RemainingQuantity = OrderedQuantity − ReceivedQuantity`، وحالات السطور والأمر (Received/PartiallyReceived).
- **GRN-006** (Q5=A) عند التأكيد تُرحَّل `StockTransaction` لكل سطر مقبول > 0: `TransactionType = "Receipt"`, `ReferenceType = "GoodsReceiptNote"`, `ReferenceId/Number` من الإشعار، المستودع/الموقع من الإشعار، `Quantity = accepted`, `UnitCost`, `TotalCost`، ورقم من تسلسل `StockTransaction`.
- **GRN-007** (Q2=A/Q5=A) عند التأكيد يُحرَّر الالتزام المرتبط بأمر الشراء بقيمة `Σ accepted × UnitCost`، موزَّعة تناسبيًا على سطور الالتزام مع سقف `Amount − LiquidatedAmount`؛ وتُحدَّث حالة الالتزام إلى PartiallyLiquidated/FullyLiquidated فقط إذا كانت Active/PartiallyLiquidated.
- **GRN-008** عند رفض الإشعار يُكتب سجل حالة (كما في التأكيد).
- **GRN-009** (Q5=A) عند إنشاء فاتورة مورد: كمية كل سطر ≤ المقبول من سطر إشعار الاستلام المرجعي المؤكد (أو `ReceivedQuantity` لبند أمر الشراء إن لم يُحدَّد إشعار) ناقص ما فُوتر سابقًا في فواتير غير ملغاة؛ التجاوز → فشل برسالة عربية.
- **GRN-010** عند مطابقة الفاتورة يُعاد التحقق من نفس القيود قبل تحويل الحالة إلى Matched.
- **GRN-011** الواجهة: `/create` يتطلب `purchaseOrderId` (وإلا حالة فارغة برجوع)، ويرسل `grnDate`، ولا يسمح بإدخال رقم أمر شراء حر.
- **GRN-012** الواجهة: زر «تأكيد» يفتح حوار تأكيد قبل الاعتماد.
- **GRN-013** الواجهة: مسارات GRN الثلاثة تحمل `permission` المطابق.
- **GRN-014** الواجهة: زر «إنشاء إشعار استلام» في صفحة تفاصيل أمر الشراء عند Issued/PartiallyReceived ومع صلاحية الإنشاء.
- **GRN-015** توثيق: DEP لقرارات Q1–Q5 وتصحيح حالة T060/T163 في `specs/047`.

## Non-Goals (من وثيقة الاكتشاف، Q1=A/Q4=A)

مرتجعات المورد، عكس/إلغاء إشعار مؤكد، سجل حالات/مرفقات/طباعة/إشعارات في الواجهة، تتبع دفعات على الأرصدة، تعدد عملات الإشعار.

## Acceptance Criteria

1. اختبارات وحدة (InMemory) تغطي GRN-001…010 وتنجح.
2. اختبارات functional القائمة تبقى خضراء عند توفر Docker.
3. `dotnet build` نظيف (بدون تحذيرات جديدة) و`tests/Domain.UnitTests` + `tests/Application.UnitTests` تنجح.
4. فحوص الواجهة: `npm run design:check`، eslint على الملفات المعدلة، `vite build`.
5. وثائق محدثة: `tasks.md` (062) وDEP جديد وملاحظة تصحيح في `specs/047`.

## Environment Notes (لماذا لا تُشغَّل functional الآن)

- Docker غير متاح في بيئة التنفيذ (Aspire/SQL Server container).
- `tests/TestAppHost` لا يُبنى مسبقًا (`AddSqlServer` غير معرّف) — خلل سابق غير متعلق بهذه الميزة.
- لذلك TDD يتم على `tests/Application.UnitTests` (EF InMemory) ويُوثَّق تعذّر تشغيل functional/integration/acceptance.
