# Feature Context: إشعار استلام (Goods Receipt Note)

## Document Metadata

- **Generated**: 2026-09-20
- **Input Type**: simple_description
- **Source**: "ابدا بفحص وتحديد متطلبات ميزه إشعار استلام"
- **Status**: REQUIREMENTS_RESOLVED (DISCOVERY_COMPLETE + قرارات المستخدم 2026-09-20)
- **Supersedes/related**: `specs/047-procurement-lifecycle/spec.md` (FR-040…045، FR-049…050، FR-110…126)، `specs/047-procurement-lifecycle/tasks.md` (T059–T064، T163)

---

## Original Request

> ابدا بفحص وتحديد متطلبات ميزه إشعار استلام

طلب بدء مرحلة اكتشاف المتطلبات لميزة إشعار الاستلام (GRN): فحص الموجود فعليًا، مقارنته بالمطلوب في دورة المشتريات، وتحديد المتطلبات الناقصة قبل أي تصميم أو تنفيذ.

---

## Problem Statement

ميزة إشعار الاستلام موجودة كواجهات وصفحات، لكن جوهرها المحاسبي والمخزني غير مكتمل: تأكيد الإشعار لا يمنع الاستلام الزائد، ولا يعالج الكميات المقبولة/المرفوضة، ولا يرحّل حركة مخزنية، ولا يحرّر الالتزامات — مع أن `specs/047` يسجّل هذه المتطلبات كمكتملة. النتيجة أن أرصدة أمر الشراء والمخزون والالتزامات قد تنحرف عن الواقع بعد أول استلام جزئي أو مرفوض.

**Evidence**:
- `specs/047-procurement-lifecycle/tasks.md:107-112` (T059–T064) و`:185` (T163) معلَّمة `[X]` بينما لا يوجد أثر للتنفيذ: لا فحص استلام زائد في `CreateGRNCommandValidator.cs:19-32`، ولا `StockTransaction` في `ConfirmGRNCommandHandler.cs`، ولا كتابة لـ `LiquidatedAmount` في كامل `src/Application`.
- اختبارات سطحية: `tests/Application.UnitTests/Procurement/GoodsReceiptTests.cs:139-174` يسمّى "OverReceipt_ShouldBeRejected" لكنه لا يستدعي أي منطق رفض.

**Frequency**: كل عملية استلام مقابل أمر شراء (يوميًا في المستودعات)؛ الخلل يظهر عند أول استلام جزئي أو مرفوض.

**Impact**: أرصدة PO والمخزون والالتزامات غير موثوقة → فواتير موردين بلا مطابقة حقيقية، وتقارير التزامات خاطئة، وفقدان أثر الجودة (المرفوض).

---

## Core Intent Analysis

### WHO (Target Users)

- أمين المستودع (يسجّل الاستلام الفعلي) — `PROCUREMENT_PERMISSIONS.GoodsReceipts` ممنوحة لدور INV_MGR (`RolePermissionSeedData.cs:188-193`).
- مدير المشتريات/المخزون (يعتمد أو يرفض الإشعار).
- المحاسب (يطابق فاتورة المورد مقابل الاستلام).
- مقدم الطلب (يتابع وصول أصنافه).

### WHAT (Desired Outcome)

إشعار استلام موثوق يمثّل الواقع: لا يقبل كمية تتجاوز المتبقي من أمر الشراء، يفصل المقبول عن المرفوض، يُحدّث أرصدة أمر الشراء والمخزون والالتزامات مرة واحدة وبشكل ذري، ويوفّر أثرًا كاملًا (سجل حالات، مرفقات، طباعة) قابلاً للمطابقة مع فاتورة المورد.

### WHEN (Trigger Conditions)

عند وصول شحنة (كاملة أو جزئية) مقابل أمر شراء بحالة Issued/PartiallyReceived، أو عند تسجيل رفض أصناف بعد فحص الجودة.

### WHY (Problem Being Solved)

حاليًا يمكن أن يزيد المستلم على المتبقي، وأن تُعتمد الكميات المرفوضة ضمن أرصدة PO، دون أي ترحيل مخزني أو تحرير التزام — ما يفصل النظام عن الواقع الميداني.

---

## Non-Goals (Explicit Exclusions)

| Non-Goal | Rationale |
|----------|-----------|
| مرتجعات للمورد (مرتجع مشتريات/إشعار مدين) | خارج النطاق بقرار 2026-09-20 (Q4=A)؛ كيان وسير عمل مستقل |
| إلغاء/عكس إشعار مؤكد | خارج النطاق بقرار 2026-09-20 (Q4=A)؛ يُسجَّل في Parking Lot |
| سجل حالات كامل + مرفقات + طباعة/PDF + إشعارات في واجهة الإشعار | خارج النطاق بقرار 2026-09-20 (Q1=A)؛ تُنفَّذ كتحسين أثر لاحق |
| تتبع دفعات/صلاحية على مستوى الأرصدة المخزنية (lot/expiry ledger) | يتطلب تصميم مخزون أعمق؛ الحقول موجودة في السطور فقط |
| تحويلات مخزنية بين المستودعات | قدرة مستقلة غير مرتبطة بالاستلام |
| باركود/QR وجرد آلي | إضافة واجهة ميدانية خارج نطاق النسخة الحالية |
| تعدد العملات على الإشعار | أمر الشراء يحدد العملة؛ تحويل العملة يخص الفاتورة/الدفع |

---

## Codebase Research

### Similar Patterns Found

#### Pattern 1: دورة حياة أمر الشراء كمرجع كامل (Status log + Attachments + أزرار دورة الحياة)
- **Location**: `src/Web/ClientApp/src/features/procurement/purchase-orders/pages/PurchaseOrderDetailPage.tsx:149-256`
- **Relevance**: النمط المرجعي المعتمد لصفحات تفاصيل المشتريات (حالة في `description`، `StatusLogPanel`، `AttachmentsPanel`، أزرار دورة حياة بأيقونات).
- **Reusable**: بنية الصفحة، `StatusLogPanel`/`AttachmentsPanel`، `Page onBack/actions`.

#### Pattern 2: تسلسل أرقام المستندات وسجل الحالات
- **Location**: `src/Application/FinancialSettings/Common/Services/DocumentSequenceService.cs:25` (`GRN-{D6}`)، `src/Application/Security/Common/DocumentStatusLogger.cs:16-37`
- **Relevance**: الترقيم يعمل فعلاً، وسجل الحالات يُكتب عند التأكيد فقط (`ConfirmGRNCommandHandler.cs:68-75`) ولا يظهر في الواجهة.
- **Reusable**: نفس الخدمات؛ ينقص استدعاء السجل عند الرفض ولوحة العرض.

#### Pattern 3: مطابقة فاتورة المورد (نقطة التكامل الناقصة)
- **Location**: `src/Application/Procurement/Commands/SupplierInvoices/CreateSupplierInvoiceCommandHandler.cs:47`، `MatchSupplierInvoiceCommandHandler.cs:18-19`
- **Relevance**: الفاتورة تخزّن `GoodsReceiptNoteDetailId` دون تحقق، و"المطابقة" مجرد تغيير حالة.
- **Reusable**: الحقول موجودة؛ ينقص التحقق بثلاثية PO/GRN/Invoice (FR-049/050).

### Existing Infrastructure

- الكيان والسطور: `src/Domain/Procurement/Entities/GoodsReceiptNote.cs:6-20`، `GoodsReceiptNoteDetail.cs:5-21` (يشمل `AcceptedQuantity`/`RejectedQuantity`/`BatchNumber`/`ExpiryDate`).
- الحالات: `GRNStatus.cs:3-8` (Draft/Confirmed/Rejected فقط — لا Cancelled/Reversed).
- الأوامر: إنشاء/تأكيد/رفض فقط؛ لا تحديث/إلغاء/عكس (`src/Application/Procurement/Commands/GoodsReceiptNotes/`).
- الصلاحيات: `GoodsReceiptNotes.View/Create/Approve/Reject` (`PermissionCodes.cs:320-323`)؛ التأكيد يستخدم `Approve`.
- الواجهات: `src/Web/Endpoints/Procurement/GoodsReceiptNotes.cs:17-31` (GET/POST/confirm/reject فقط).
- الواجهة الأمامية: صفحات قائمة/إنشاء/تفاصيل + hooks (`src/Web/ClientApp/src/features/procurement/goods-receipt-notes/`).
- بنية عامة للمرفقات: `src/Web/Endpoints/Documents/Documents.cs:25-34` (مستخدمة لأمر الشراء/الطلب فقط).

### Code References

- `specs/047-procurement-lifecycle/spec.md:262-275` — FR-040…045 وFR-049/050 (الكميات، الرفض الزائد، التصفية، StockTransaction، المطابقة الثلاثية).
- `specs/047-procurement-lifecycle/spec.md:348-364` — FR-110…126 (واجهة GRN: فلاتر، إنشاء من PO، تحقق الحقول، حوار التأكيد، صلاحيات المسارات).
- `specs/047-procurement-lifecycle/data-model.md:240-279, 406-411, 474-478` — الجداول والحالات والانتقالات.
- `src/Application/Procurement/Commands/GoodsReceiptNotes/ConfirmGRN/ConfirmGRNCommandHandler.cs:36-42` — يحدّث PO بـ `ReceivedQuantity` ويتجاهل المقبول/المرفوض.
- `src/Application/Procurement/Commands/GoodsReceiptNotes/CreateGRN/CreateGRNCommandHandler.cs:38-58` — نسخ السطور كما هي دون التحقق من المتبقي أو نسخ `OrderedQuantity`/`UnitCost`.
- `src/Web/ClientApp/src/features/procurement/goods-receipt-notes/shared/schemas.ts:3-28` — الحمولة لا ترسل `grnDate`/`receivedBy`/`orderedQuantity`/`remainingQuantity`/`unitCost` (رغم إلزام الخادم للتاريخ).
- `src/Web/ClientApp/src/features/procurement/goods-receipt-notes/pages/GRNCreatePage.tsx:43-55, 77-119` — بدون `?purchaseOrderId=` يبقى النموذج قابلًا للاستخدام بحقل رقم PO حر.
- `src/Web/ClientApp/src/app/routes.tsx:452-468` — المسارات بلا `permission` (FR-125 غير مطبّق).
- `src/Web/ClientApp/src/features/procurement/purchase-orders/pages/PurchaseOrderDetailPage.tsx:200-206` — لا يوجد زر "إنشاء إشعار استلام" (T163 معلّم `[X]`).

### Capability Summary (present/absent)

| Capability | Present/Absent | Evidence |
|---|---|---|
| استلام جزئي عبر إشعارات متعددة | Present (بلا اختبار) | `ConfirmGRNCommandHandler.cs:36-42` |
| منع الاستلام الزائد (FR-042) | Absent | `CreateGRNCommandValidator.cs:19-32` |
| فصل المقبول/المرفوض في الأرصدة (FR-043) | Absent | `ConfirmGRNCommandHandler.cs:36` يتجاهل `AcceptedQuantity` |
| ترحيل مخزني (FR-044) | Absent | لا مرجع لـ `StockTransaction` في Application/Web |
| تحرير الالتزامات (FR-043) | Absent | `LiquidatedAmount` لا يُكتب في Application |
| مطابقة ثلاثية حقيقية (FR-049/050) | Absent | `MatchSupplierInvoiceCommandHandler.cs:18-19` |
| سجل حالات (كامل + واجهة) | Partial | يُكتب عند التأكيد فقط؛ لا `StatusLogPanel` في صفحة GRN |
| مرفقات | Absent | لا لوحة ولا نوع مستند مسجّل لـ GRN |
| طباعة/PDF | Absent | لا مسار أو مكوّن |
| دفعات/صلاحية (تتبع) | Partial | حقول وواجهة فقط |
| إشعارات لمقدم الطلب | Absent | لا outbox/notification في معالجات GRN |
| إلغاء/عكس بعد التأكيد | Absent | `GRNStatus.cs:3-8`، الرفض للمسودة فقط |
| مرتجعات للمورد | Absent | لا كيان/أمر |

---

## Use Scenarios

### Scenario 1: استلام جزئي مع فحص جودة
**Actor**: أمين المستودع
**Trigger**: وصول 60 من 100 وحدة من أمر شراء مُصدر، مع رفض 10 وحدات لعيب.
**Goal**: تسجيل 60 مستلمة، 50 مقبولة، 10 مرفوضة، وإغلاق الشحنة.
**Expected Outcome**: PO ينتقل إلى PartiallyReceived بالمتبقي الصحيح (40)، المخزون يزيد 50 فقط، الالتزام يُحرَّر بمقدار المقبول، وسطر الحالة/المرفقات موثّقة.

### Scenario 2: مطابقة فاتورة مورد مقابل الإشعار
**Actor**: المحاسب
**Trigger**: وصول فاتورة مورد تشير إلى إشعار استلام.
**Goal**: التأكد أن كميات/أسعار الفاتورة لا تتجاوز المقبول من الإشعار وأمر الشراء.
**Expected Outcome**: رفض المطابقة مع رسالة عربية واضحة عند التجاوز، وقبولها فقط عند التطابق الثلاثي.

### Scenario 3: متابعة مقدم الطلب
**Actor**: مقدم الطلب
**Trigger**: يريد معرفة ما وصل من أصنافه المطلوبة.
**Goal**: عرض حالة الاستلام والكميات المقبولة/المرفوضة وأسبابها.
**Expected Outcome**: صفحة/بطاقة استلام تعرض الكميات والأثر دون الحاجة لأمين المستودع.

---

## Gap Analysis

| # | Category | Gap Description | Impact |
|---|----------|-----------------|--------|
| 1 | Behavior | لا فحص للاستلام الزائد عند الإنشاء/التأكيد (FR-042) | أرصدة PO تتجاوز المطلوب |
| 2 | Behavior | `ReceivedQuantity` هو أساس تحديث PO بدل `AcceptedQuantity` (FR-043) | احتساب المرفوض في الأرصدة |
| 3 | Integration | لا ترحيل مخزني عند التأكيد (FR-044) | المخزون لا يعكس الاستلام |
| 4 | Integration | لا تحرير التزامات عند التأكيد (FR-043) | تقارير التزامات خاطئة |
| 5 | Integration | المطابقة الثلاثية غير منفّذة (FR-049/050) | فواتير غير محقّقة |
| 6 | Scope | لا إلغاء/عكس بعد التأكيد | تصحيح الأخطاء غير ممكن |
| 7 | Scope | لا مرتجعات للمورد | المرفوض بلا مسار محاسبي |
| 8 | User | لا سجل حالات/مرفقات/طباعة في واجهة الإشعار | ضعف التتبع والأثر |
| 9 | Behavior | الحمولة الأمامية ناقصة (`grnDate`، `receivedBy`، الكميات، التكلفة) | بيانات مخزّنة صفرية/ناقصة |
| 10 | Integration | بدون `purchaseOrderId` يسمح النموذج بإدخال حر (FR-115) | إنشاء إشعارات غير مرتبطة |
| 11 | Integration | مسارات الواجهة بلا `permission` (FR-125) وزر الإنشاء من PO غائب (T163) | سلوك صلاحيات/اكتشاف غير متسق |
| 12 | Data | `AcceptedQuantity`/`RejectedQuantity` بلا تحقق اتحاد/تساوٍ على الخادم | كميات غير متسقة |

---

## Questions Requiring Resolution

### Q1: نطاق هذه الميزة
- **Category**: Scope
- **Owner**: User/Stakeholder
- **Blocking**: Yes
- **Gap**: هل المطلوب سد فجوات spec 047 (منع الزائد + تصفية الالتزام + ترحيل مخزني + المطابقة)، أم إضافة قدرات جودة/مرتجعات، أم وحدة GRN كاملة (طباعة/مرفقات/سجل حالات/إشعارات)؟
- **Question**: ما النطاق المطلوب لهذه الميزة؟
- **Options**:
  - A) إغلاق الفجوات المالية/المخزنية فقط (FR-042/043/044 + مطابقة ثلاثية)
  - B) A + أثر كامل (سجل حالات، مرفقات، طباعة/PDF، إشعارات)
  - C) B + جودة ومرتجعات (فحص/قبول، مرتجع للمورد، عكس الإشعار)
  - D) نطاق آخر (يُحدد)
- **Why It Matters**: يحدد حجم التصميم والمخطط والمهام بشكل جذري.
- **Resolution**: **A — إغلاق الفجوات فقط** (2026-09-20): منع الاستلام الزائد + الاحتساب بالمقبول + ترحيل مخزني وتحرير التزامات + مطابقة ثلاثية حقيقية + الإصلاحات الوظيفية اللازمة للواجهة الحالية. لا سجل حالات/مرفقات/طباعة/إشعارات في هذه الجولة.

### Q2: دلالة المقبول مقابل المستلم
- **Category**: Behavior
- **Owner**: User/Stakeholder (+ Engineering للتأثير)
- **Blocking**: Yes
- **Gap**: التنفيذ الحالي يقدّم PO بـ `ReceivedQuantity`؛ المواصفة تقول المقبول فقط.
- **Question**: أي كمية تُحدّث أرصدة أمر الشراء والالتزامات والمخزون؟
- **Options**:
  - A) `AcceptedQuantity` فقط (كما FR-043)، والمرفوض يبقى مسجّلًا للمرتجع
  - B) `ReceivedQuantity` كما هو، مع تسوية لاحقة للمرفوض
  - C) كلاهما: PO بالمستلم، والمخزون/الالتزام بالمقبول
- **Why It Matters**: يغيّر قواعد التحديث والاختبارات وواجهة العرض.
- **Resolution**: **A — `AcceptedQuantity` فقط** (2026-09-20): أرصدة PO والالتزامات والمخزون تُحدَّث بالمقبول؛ `ReceivedQuantity` يبقى مسجّلًا للمعلومة ولا يحتسب في الأرصدة.

### Q3: سياسة الاستلام الزائد
- **Category**: Behavior
- **Owner**: User/Stakeholder
- **Blocking**: Yes
- **Gap**: FR-042 يطلب الرفض المطلق؛ لا توجد نسبة سماح ولا آلية موافقة.
- **Question**: كيف نتعامل مع تجاوز المتبقي؟
- **Options**:
  - A) رفض قاطع عند الإنشاء والتأكيد
  - B) رفض قاطع مع نسبة سماح قابلة للتهيئة
  - C) السماح مع تحذير يتطلب صلاحية اعتماد إضافية
- **Why It Matters**: يحدد التحقق وقواعد البيانات والاختبارات، ويؤثر في صلاحيات الاعتماد.
- **Resolution**: **A — رفض قاطع** (2026-09-20): لا نسبة سماح؛ التحقق عند الإنشاء (على المقترح) وعند التأكيد (ضد المتبقي الفعلي)، برسالة عربية واضحة "الكمية المستلمة تتجاوز الكمية المتبقية".

### Q4: قابلية العكس والمرتجعات
- **Category**: Scope
- **Owner**: User/Stakeholder
- **Blocking**: No (يمكن البدء بغيرها، لكنها تؤثر في تصميم الحالات)
- **Gap**: لا حالة Cancelled/Reversed ولا مسار مرتجع.
- **Question**: هل نحتاج إلغاء/عكس إشعار مؤكد و/أو مرتجعًا للمورد في هذه الميزة؟
- **Options**:
  - A) لا، خارج النطاق (تُسجَّل في Parking Lot)
  - B) عكس الإشعار المؤكد فقط (بتسوية عكسية للأرصدة)
  - C) عكس + مرتجع مورد كامل
- **Why It Matters**: يغيّر مخطط الحالات وانتقالاتها وتصميم التسويات.
- **Resolution**: **A — خارج النطاق** (2026-09-20): العكس والمرتجعات في Parking Lot.

### Q5: حدود التكامل المخزني والمطابقة
- **Category**: Integration
- **Owner**: Engineering + User/Stakeholder
- **Blocking**: No (لكن يحدد المعمارية)
- **Gap**: لا `StockTransaction` ولا تحقق ثلاثي؛ وغير واضح أين تُطبَّق القيود (الموقع/المستودع/الجرد).
- **Question**: عند التأكيد، هل نرحّل حركة مخزنية فورية ونطابق الفاتورة آليًا على المقبول، أم نكتفي بالتحقق عند المطابقة اليدوية؟
- **Options**:
  - A) ترحيل فوري + مطابقة آلية عند إنشاء الفاتورة
  - B) ترحيل فوري + مطابقة يدوية محسّنة
  - C) بلا ترحيل (يبقى التحقق على مستوى PO فقط)
- **Why It Matters**: يحدد نقاط التكامل والخدمات المطلوبة واختبارات القبول.
- **Resolution**: **A — ترحيل فوري + مطابقة آلية** (2026-09-20): `StockTransaction` عند تأكيد الإشعار بالمقبول، وتحقق ثلاثي عند إنشاء/مطابقة فاتورة المورد.

---

## Parking Lot (Deferred Ideas)

| Idea | Source | Priority for Future |
|------|--------|---------------------|
| عكس/إلغاء إشعار مؤكد (Reversed) | قرار Q4=A | High |
| مرتجعات للمورد (إشعار مدين) | قرار Q4=A | High |
| سجل حالات كامل + مرفقات + طباعة/PDF + إشعارات في واجهة الإشعار | قرار Q1=A | Medium |
| تتبع دفعات/صلاحية على مستوى الأرصدة | Discovery | Medium |
| باركود/QR للاستلام الميداني | Discovery | Low |
| تحويلات مخزنية | Discovery | Low |
| تقارير جودة الموردين من المرفوض | Discovery | Medium |
| تعدد العملات على الإشعار | Discovery | Low |

---

## Goals (Resolved 2026-09-20)

1. **منع الاستلام الزائد**: رفض قاطع لأي كمية مستلمة تتجاوز المتبقي من أمر الشراء عند الإنشاء وعند التأكيد، مع رسالة عربية واضحة، وإلزام ربط الإشعار بأمر شراء محدد.
2. **الاحتساب بالمقبول**: تحديث `ReceivedQuantity` و`RemainingQuantity` وحالة أمر الشراء وترحيل `StockTransaction` وتحرير الالتزامات من `AcceptedQuantity` فقط، مع تجاهل المرفوض في الأرصدة.
3. **أثر ذري واحد**: كل تحديثات التأكيد (PO + سطور + مخزون + التزام + سجل الحالة) داخل معاملة واحدة قابلة للتراجع.
4. **مطابقة ثلاثية قابلة للتحقق**: منع إنشاء/مطابقة فاتورة مورد تتجاوز الكميات المقبولة في الإشعار أو أسعار/كميات أمر الشراء.
5. **اتساق الواجهة الحالية**: إصلاح الحمولة الناقصة (`grnDate`/`receivedBy`/الكميات/التكلفة)، إلزام `purchaseOrderId`، حوار تأكيد قبل الاعتماد، صلاحيات المسارات، وزر "إنشاء إشعار استلام" من صفحة أمر الشراء.
6. **توثيق القرار**: تسجيل قرارات Q1–Q5 (DEP جديد) وتحديث حالة FR-042/043/044/049/050 في spec 047.

---

## Next Steps

1. ~~حسم الأسئلة Q1–Q5~~ — تم (2026-09-20).
2. ~~تثبيت Goals~~ — تم.
3. إجراء تقييم RT-ICA على هذا الملف.
4. كتابة `spec.md` + `plan.md` + `tasks.md` في `specs/062-goods-receipt-note/`، ثم تسجيل DEP للقرارات.
5. تحديث `specs/047-procurement-lifecycle/tasks.md` بمؤشرات إعادة الفتح للمهام غير المنفَّذة فعليًا (T060، T163).
