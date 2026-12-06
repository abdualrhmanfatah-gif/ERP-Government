# عقود API المقترحة

العقود هنا مواصفات تنفيذ وليست endpoints متاحة الآن. تُراجع أسماء المسارات النهائية مقابل `IEndpointGroup.RoutePrefix` الحالي، ويُولد OpenAPI والعميل بعد تنفيذها. يستخدم كل endpoint وحالة استخدام صلاحية مسماة، وتبقى قواعد الأعمال في Application.

## 1. قواعد مشتركة

- `Result/ProblemDetails` ورسائل عربية ورموز ثابتة حسب `docs/error-handling.md`.
- `rowVersion` كسلسلة base64 في كل تحديث/اعتماد/إلغاء/عكس؛ عمليات البطاقة من مستند آخر تشمل `assetRowVersion` أيضًا. فحص النسخة الأصلي في EF، لا مجرد تعيين نسخة الطلب للخاصية.
- `asOfDate` تاريخ مالي بصيغة YYYY-MM-DD؛ nullable يعني تاريخ الاعتبار المعلن في استجابة الخادم.
- القيم النقدية الدقيقة حسب نوع decimal في OpenAPI؛ لا تعتمد الإجماليات المالية على حساب JavaScript.
- الحالات والأنماط ذات تمثيل ثابت وأسماء عربية للعرض. إعادة توليد enums، وعدم تكرار قوائم مختلفة في frontend.
- إعادة طلب عملية بنفس الهوية والمدخلات تعيد المورد نفسه؛ إعادة الهوية بمدخلات مختلفة ترجع Conflict.
- القوائم paginated، والتقييم يجرى مرة مجمعة لكل صفحة. مسار ربط القيد يعرض الأسطر والمقدار المتاح المحسوب خادميًا.
- مستند المصدر في الإثبات/الافتتاح/التحسين مرجع رقمي (`documentNumber`) وملاحظات فقط؛ لا رفع أو تخزين مرفقات ملفات في هذه النسخة (FR-032).

## 2. بطاقة الأصل

تعديل مجموعة `/api/Assets` الحالية:

| العملية | العقد | الإذن المقترح |
|---|---|---|
| POST `/api/Assets` | CreateAssetMasterRequest → id/rowVersion | Assets.Create الحالي |
| PUT `/api/Assets/{id}` | UpdateAssetMasterRequest؛ لا حقول مالية أو حالة حرّة | Assets.Update الحالي |
| GET `/api/Assets` | مرشحات departmentId/status/initialEntryMode وغيرها + تقييم مجمع | Assets.View الحالي |
| GET `/api/Assets/{id}` | بيانات أساسية + sourceSummary + valuation | Assets.View |
| POST `/api/Assets/{id}/activate` | activationDate, depreciationStartDate?, rowVersion, reason? | Assets.Activate جديد |
| POST `/api/Assets/{id}/maintenance` | حالة صيانة/استئناف وسبب وrowVersion | إذن تشغيل صريح ضمن Assets |
| POST `/api/Assets/{id}/depreciation-policy` | usefulLifeYears?, assetGroupId?, effectiveDate, reason, rowVersion | Assets.ChangeDepreciationPolicy جديد |
| GET `/api/Assets/{id}/valuation` | asOfDate → AssetValuation | Assets.View |
| GET سجل الحركات الحالي | إدراج مصدر الافتتاح والحركات والقيد وروابط العكس | إذن التتبع الحالي |

```text
CreateAssetMasterRequest = {
  code?, name, description?, assetGroupId,
  locationId?, departmentId?, employeeId?, assetTag?, barcode?, serialNumber?,
  initialEntryMode, usefulLifeYears?, notes?, attributeValues[]
}
UpdateAssetMasterRequest = {
  name, description?, assetGroupId, notes?, attributeValues[], rowVersion,
  locationId?, departmentId?, employeeId?, assetTag?, barcode?, serialNumber?
}
```

الحقول المسموحة بالتعديل تتوقف على الحالة: بعد اعتماد المصدر، الحيازة عبر النقل، والسياسة عبر أمرها، والمبالغ عبر الحركات. تخصيص نمط OpeningBalance مملوك لمسار الدفعة؛ إنشاء البطاقة المباشر بهذا النمط يحتاج صلاحية الافتتاح ويظل مسودة غير قابلة للتفعيل منفردة.

إزالة/استبدال سلوك `/deactivate` القديم الذي يحوّل الأصل مباشرة إلى Disposed. واجهة الاستبعاد توجه إلى مستند الاستبعاد، ولا تُنشئ حركة من مجرد تبديل Status.

## 3. الإثبات التشغيلي

مجموعة جديدة مقترحة `/api/AssetRecognitions`، تكتب AssetTransaction + AssetRecognitionDetail في معاملة واحدة:

| العملية | الغرض |
|---|---|
| GET `/` وGET `/{id}` | قائمة وتفاصيل المستند والحسابات والمعاينة والقيد |
| POST `/preview` | تحقق ومبالغ أصلية/أساسية ومعاينة قيد وأخطاء حقل وinputHash |
| POST `/` | حفظ مسودة من طلب المعاينة + inputHash + assetRowVersion |
| PUT `/{id}` | تعديل Draft مع rowVersion/inputHash |
| POST `/{id}/approve` | اعتماد بيانات المصدر والحسابات والسياسة وفق محرك الاعتماد |
| POST `/{id}/create-entry` | بدء Posting وحدث طلب قيد؛ يعيد id/status، لا ادعاء اكتمال الترحيل |
| POST `/{id}/link-entry` | اعتماد تخصيصات قيد سابق؛ فقط AccountingMode=LinkExistingEntry |
| POST `/{id}/retry` | إعادة معالجة فشل بنفس المحاولة، بلا قيد مكرر |
| POST `/{id}/cancel` | إلغاء مصدر غير مرحّل وتحرير الحجوزات بطريقة متسقة مع القيد |
| POST `/{id}/reverse` | طلب عكس مصدر مرحّل بلا اعتماديات مانعة، مع التاريخ والسبب؛ وبعد اكتمال عكس المصدر الأولي يعود الأصل إلى `Draft` بلا مصدر (FR-028) |

```text
RecognitionDraft = {
  assetId, assetRowVersion, acquisitionType, recognitionDate, acquisitionDate?,
  sourcePartyId?, documentNumber?, currencyId,
  purchaseCost?, additionalCosts, measurementAmount?,
  accountingMode, counterAccountId?, fiscalYearId, fiscalPeriodId,
  residualValueBaseAmount?, allocations?, notes?
}
```

يتحقق الخادم من أن المدخل المناسب للشراء/الهبة هو المستخدم، ولا يجمع purchaseCost وmeasurementAmount كتكلفة مزدوجة. التحويل النهائي ينتج `recognizedCost` خادميًا. `InitialEntryMode=Operational` ومصدر غير مكرر شرطان لكل مسار.

الصلاحيات: `AssetRecognitions.View/Create/Update/Approve/CreateEntry/LinkEntry/Cancel/Reverse/Retry`. يمكن أن يشارك Retry صلاحية CreateEntry وفق النمط القائم، لكن القرار يثبت مرة واحدة في PermissionCodes واختبارات التغطية.

## 4. الدفعات الافتتاحية

مجموعة مستقلة `/api/AssetOpeningBalances`، وليست فرعًا من AssetDepreciation:

| العملية | الغرض |
|---|---|
| GET `/`، GET `/{id}` | القائمة والتفاصيل وإجماليات وحالة المصدر والقيد |
| POST `/preview` | معاينة الإدخال اليدوي دون حفظ |
| POST `/preview-file` | Excel/CSV → صفوف مطبعة + أخطاء + نفس نتيجة preview |
| GET `/template` | ملف Excel بعناوين عربية وإصدار قالب |
| POST `/` | حفظ الدفعة والأصول/خصائصها والتفاصيل ذريًا |
| PUT `/{id}` | تعديل Draft؛ تطابق الصفوف بواسطة detailId/assetId |
| DELETE `/{id}` | حذف مسودة غير مرتبطة فقط، مع rowVersion في العقد المتوافق مع المشروع |
| POST `/{id}/approve` | اعتماد المدخلات والحسابات والسياسة |
| POST `/{id}/create-entry` | طلب القيد عبر outbox |
| POST `/{id}/link-entry` | اعتماد ربط افتتاح مثبت مسبقًا مع مطابقة المكونات |
| POST `/{id}/retry` | استرداد معالجة المحاولة الحالية |
| POST `/{id}/cancel` | إلغاء قبل الترحيل وفق دورة القيد |
| POST `/{id}/reverse` | عكس الدفعة كاملة مع التحقق من تبعيات جميع أصولها؛ وبعد الاكتمال تعود أصولها إلى `Draft` بلا مصدر (FR-028) |

```text
OpeningBatchRequest = {
  fiscalYearId, fiscalPeriodId, openingDate, baseCurrencyId,
  accountingMode, openingEquityAccountId?, notes?, items[]
}
OpeningItem = {
  detailId?, assetId?, assetRowVersion?, code?, name, assetGroupId,
  locationId?, departmentId?, employeeId?, assetTag?, barcode?, serialNumber?,
  originalAcquisitionType?, originalAcquisitionDate?,
  historicalInService, activationDate?, depreciationStartDate?, usefulLifeYears?,
  openingGrossCarryingAmount, openingAccumulatedDepreciation,
  openingAccumulatedImpairment, depreciationBasisBaseAmount,
  residualValueBaseAmount, attributeValues[], notes?
}
PreviewResponse = {
  inputHash, templateVersion?, parsedItems?,
  totals: { count, gross, depreciation, impairment, net, validRows, invalidRows },
  rows: [{ rowIndex, calculatedNet, isFullyDepreciated, warnings[] }],
  errors: [{ rowIndex?, field, code, messageAr }], accountingPreview
}
```

Hash لا يمنح الثقة بصلاحية الحسابات/النسخ/الفترات وقت الحفظ؛ يُعاد التحقق كاملًا. يرفض حفظ جزء صحيح مع إسقاط صفوف خاطئة. رفع الملف لا ينشئ أصولًا أو قيودًا، ولا يثق بمعادلات Excel غير محسوبة/بمراجع خارجية. تنزيل تقرير أخطاء الصفوف متاح من نتيجة المعاينة دون تخزين مالي جزئي. `openingDate` يجب أن يساوي أول يوم من السنة المالية المختارة، وأي تاريخ آخر يُرفض برمز `Assets.InvalidOpeningDate` (FR-034). الحدود المثبتة: 5MB و1000 صف لكل دفعة (FR-033)، والمعاينة/الحفظ/الاعتماد متزامنة مع بقاء ترحيل القيد عبر مسار المحاسبة القائم.

الصلاحيات: `AssetOpeningBalances.View/Create/Update/Delete/Import/Approve/CreateEntry/LinkEntry/Cancel/Reverse/Retry`. لا تعني صلاحية الاستيراد صلاحية اعتماد أو ترحيل قيد اليومية.

## 5. اختيار القيد السابق وتخصيصه

استعلام محاسبي محمي، مقترح `/api/AssetAccountingSources`:

- GET `/entries`: قيود Posted فقط ضمن الصلاحيات ومعايير المصدر والتاريخ/العملة/الحساب.
- GET `/entries/{id}/lines`: حقائق الترحيل، جانب السطر، المبلغ الأساسي، المحجوز، المخصص، والمتاح.
- المعاينة والحفظ يستقبلان `{journalEntryLineId, role, side, allocatedBaseAmount}`؛ يحسب الخادم بقية الحقائق من اللقطة.
- لا endpoint حر لتعديل Allocations؛ دورة المصدر هي المالك. كل حجز يحتسب طلبات المصادر المنافسة تحت قفل/معاملة صحيحة.
- إذن `LinkEntry` مع إذن الاطلاع المحاسبي المناسب؛ لا يُكشف قيد خارج صلاحيات المستخدم بمجرد معرفة رقمه.

## 6. النقل والجرد والحركات اللاحقة

### النقل

تمديد العقد الحالي بعمليات حيازة صريحة:

```text
custodyChange = {
  changeLocation: bool, toLocationId: int?,
  changeDepartment: bool, toDepartmentId: int?,
  changeEmployee: bool, toEmployeeId: int?
}
```

يجب تغيير قيمة واحدة على الأقل فعليًا. `changeDepartment=false` يحفظ الإدارة الحالية ولو تغيّر الموظف؛ true + null يفرغ الإدارة. التنفيذ يفحص نسخة الرأس والأصل والمصدر الثلاثي، ثم يثبت اللقطات والتغيير في معاملة واحدة.

### الجرد

نطاق DepartmentId على Asset.DepartmentId. استجابة السطر تضيف systemDepartment/physicalDepartment، وأمر تسجيل المشاهدة يقبل الإدارة الفعلية مع تمييز غير مفحوص. حساب الفروق وتصدير/عرض الجرد الحالي يعكسان الإدارة المستقلة.

### التحسين والتقييم والانخفاض والاستبعاد

- إنشاء مجموعة `AssetCapitalImprovements` بنفس نمط preview/create/update/approve/create-entry/link-entry/retry/cancel/reverse للحركات المالية. مدخل التحسين يضم `inServiceDate`, `usefulLifeYears`, `residualValueBaseAmount`.
- استكمال endpoints الناقصة في مجموعات التقييم والانخفاض؛ صلاحيات الاعتماد والترحيل الموجودة تُعاد الاستفادة منها.
- الاستبعاد يعرض لقطة القيمة ومتحصلات البيع وتكلفته ومعاينة القيد المتوازن؛ لا يغيّر حالة الأصل حتى إكمال الترحيل.
- عكس الانخفاض لا يعلّم الأصل/الحركة Reversed قبل نجاح المحاسبة؛ الإكمال هو الذي يثبت الأثر.

## 7. ربط دورة المحاسبة

`CreateSystemJournalEntryCommand` الداخلي يقبل sourceType/sourceId/sourceAttempt/sourceOperation، تاريخ وفترة وسنة، سطور متوازنة وprovenance. يراجع المصدر المسموح ولا يقبل مستخدمًا أو flag من HTTP لتعطيل التفويض.

أوامر الإرسال/الاعتماد/الترحيل والعكس الحالية تظل مخولة بصلاحياتها. تُضاف بوابات المصدر والتزامن/اللقطة حيث يلزم، وتُحفظ أحداث إلغاء/عكس/ترحيل دائمة لإكمال الأصل. لا endpoint عام «ترحيل بالقوة» ولا عامل outbox يتقمص مستخدمًا.

الحدث الموجود `JournalEntryPosted` يُمدّد بإصدار عقد واضح أو يُستفاد من معرف القيد للوصول إلى اللقطة؛ معالجة الرسائل القديمة ذات الحقول الناقصة تكون صريحة أثناء الانتقال المحلي، ولا تسقط الأحداث بصمت.

## 8. الأخطاء وحالات HTTP

| الرمز المقترح | الحالة | المعنى |
|---|---|---|
| Assets.InitialSourceAlreadyExists | Conflict | مصدر أولي منافس |
| Assets.InitialSourceNotPosted | Conflict | تفعيل/حركة قبل اكتمال المصدر |
| Assets.InitialEntryModeMismatch | Validation | نمط الأصل لا يطابق العملية |
| Assets.FinancialSourceLocked | Conflict | تعديل حقيقة معتمدة |
| Assets.SourceHasDependentTransactions | Conflict | محاولة عكس مع اعتماديات |
| Assets.InvalidOpeningBalance | Validation | مكونات افتتاح غير متسقة |
| Assets.OpeningPreviewStale | Conflict | تغير المدخلات/نسخ المراجع |
| Assets.InvalidOpeningDate | Validation | تاريخ قطع ليس أول يوم من السنة المالية المختارة |
| Assets.SourceAllocationExceeded | Conflict | تجاوز مبلغ سطر القيد المتاح |
| Assets.PostingEvidenceUnavailable | Validation | لا دليل تحويل ثابت للقيد السابق |
| Assets.AccountingSourceMismatch | Validation | حساب/تاريخ/مقدار القيد لا يطابق المصدر |
| Assets.SourceSynchronizationPending | Conflict | القيد مرحّل والإكمال لم ينجز |
| Assets.ApprovedAmountChanged | Conflict | تغيّر تحويل/قيم معتمدة يستلزم إعادة الموافقة |
| Assets.BackdatedMovementNotAllowed | Conflict | حركة رجعية تبطل حسابات لاحقة |
| Assets.OpeningBatchZeroValue | Validation | لا أسطر ذات أثر بعد التجميع |
| Assets.DepartmentNotFound | NotFound/Validation وفق العقد القائم | إدارة غير صالحة |

تُستخدم رموز التزامن والفترة المقفلة والحساب غير القابل للترحيل القائمة عند ملاءمتها. HTTP الفعلي يأتي من ماب ErrorCategory المركزي، لا من اختراع mapping محلي لكل endpoint.

## 9. الواجهة وإبطال الكاش

React Query hooks في مجلد الميزة وتستدعي `@/shared/api`، والأنواع من العميل المولد. بعد اكتمال المصدر تُبطل queries البطاقة والقائمة والتقييم والحركات والدفعة/المستند؛ تكرار mutation لا يضيف صفًا وهميًا متكررًا. تغيير الشركة/الفترة/المراجع إن وجد يدخل في مفتاح query الفعلي.

المسارات المقترحة: `/assets/recognitions`، `/assets/recognitions/create`، `/assets/recognitions/:id`، `/assets/opening-assets`، `/assets/opening-assets/import`، `/assets/opening-assets/:id`، ومسارات التحسين ضمن نمط الحركات الموجود. يحمل create رابط assetId عند البدء من البطاقة. لا تُنشأ صفحة خارج navigation أو دون حماية route.
