# نموذج البيانات المستهدف

**الحالة:** تصميم مقترح للتنفيذ؛ كل حقل موسوم «جديد» غير موجود بالضرورة في الكود الحالي. أسماء الكيانات مفردة والجداول جمع، بما يتفق مع `AssetTransferDetail` وبقية الوحدة.

## 1. ملخص الكيانات

| الكيان | التغيير | السبب |
|---|---|---|
| `Asset` | تعديل أساسي | فصل الأموال وإضافة الإدارة المستقلة والنمط والحالة المنضبطة |
| `AssetTransaction` | تعديل | أنواع جديدة، عملة عملية، سياسة محاسبية وتتبع محاولة/عكس |
| `AssetRecognitionDetail` | جديد | مصدر الاعتراف التشغيلي |
| `AssetOpeningBalanceBatch` | جديد | مستند افتتاح مستقل عن الإهلاك |
| `AssetOpeningBalanceDetail` | جديد | حقائق الأصل الافتتاحية |
| `AssetCapitalImprovementDetail` | جديد | قيمة التحسين وسياسة إهلاكه |
| `AssetAccountingAllocation` | جديد | توزيع مقادير أسطر القيود على المصادر ومنع تكرار استخدامها |
| `AssetGroup` | تعديل محدود | حساب مجمع انخفاض القيمة، مع تحديث عقود وإعداد المجموعة |
| `AssetPhysicalCountDetail` | تعديل | إدارة النظام والإدارة المشاهدة في الجرد |
| `AssetTransferDetail` | إعادة استخدام | حقول الإدارات موجودة؛ تتغير قواعد مصدرها وتنفيذها |
| `DepreciationScheduleLine` | تعديل محدود | تحديد مكوّن التحسين ولقطة أساس الحساب؛ الإهلاك الدوري فقط |
| `AssetDepreciationRun` | تعديل سلوك/إعداد | لا نوع افتتاح ولا إجماليات قابلة للتعديل |
| `AssetRevaluationDetail` / `AssetImpairmentDetail` / `AssetDisposalDetail` | استكمال البيانات اللازمة | حسابات/لقطات معتمدة لتكوين قيد متوازن دون الاعتماد على البطاقة |
| `JournalEntry` | تعديل | هوية مصدر فريدة ولقطة تحويل ثابتة |
| `JournalEntryLine` | إعادة استخدام | الربط عبر Allocation أو وسوم الإهلاك الموجودة؛ لا مبالغ أرصدة جديدة |

عدد الكيانات الجديدة المقترح **خمسة**. الزيادة عن الجداول الثلاثة الأساسية سببها إدراج التحسينات الرأسمالية وربط القيود السابقة ضمن التطبيق الكامل. كائنات لقطة الترحيل ومدخل الإهلاك قيم/DTOs وليست جداول مستقلة.

## 2. Asset

| المجموعة | الحقول النهائية |
|---|---|
| الهوية | `Id`, `Code(50)`, `Name(200)`, `Description(2000)?`, `AssetGroupId` |
| المعرفات | `AssetTag(100)?`, `Barcode(100)?`, `SerialNumber(100)?` |
| الحيازة | `LocationId?`, **`DepartmentId?` جديد → OrganizationalUnits**, `EmployeeId?` |
| الدورة | **`InitialEntryMode` جديد**, `Status: AssetStatus`, `ActivationDate?`, `DepreciationStartDate?`, `UsefulLifeYears?` |
| الرقابة | `Notes(2000)?`, `RowVersion`, حقول `BaseAuditableEntity` الحالية |

- `InitialEntryMode`: `Operational`, `OpeningBalance`، مطلوب منذ الإنشاء.
- `AssetStatus`: `Draft`, `Registered`, `Active`, `UnderMaintenance`, `Disposed`, `WrittenOff`. يحدد mapping صريح للقيم النصية الحالية؛ لا تحويل تلقائي غير معروف إلى Draft.
- بعد اكتمال عكس المصدر الأولي يعود الأصل إلى `Draft` بلا مصدر مع بقاء الحقائق التاريخية في السجل/القيد العاكس، ويُتاح تسجيل مصدر أولي جديد بهوية محاولة مستقلة (FR-028)؛ عرض «غير مثبت» في §9 يبقى نافذًا.
- إزالة: `OriginalValue`, `AcquisitionCost`, `PurchaseDate`, `AcquisitionType`, `CurrencyId`, `ExchangeRateId`, `LastDepreciationDate`, `IsActive` والتنقلات المنقولة.
- لا يضاف `CurrentBookValue` أو `AccumulatedDepreciation` أو `IsFullyDepreciated` كأعمدة.
- تبقى حقول التدقيق كما هي؛ تغيير nullable في `BaseAuditableEntity` كله ليس مطلوبًا لهذه الميزة.
- الفهارس: Code فريد؛ AssetTag/Barcode فريدان بفلتر IS NOT NULL؛ DepartmentId/Status/InitialEntryMode ومفاتيح الحيازة حسب الاستعلامات. الخادم يحوّل النص الفارغ إلى null قبل الفهرسة.
- كل FK بحذف Restrict. لا يمحو حذف المجموعة/الموظف/الإدارة حقائق أصل.

## 3. AssetTransaction وأنواع التفاصيل

يحتفظ الرأس بـ AssetId, TransactionNumber, TransactionDate, Status, JournalEntryId, ReferenceType/Id, Notes, RowVersion.

- الحفاظ على `Transfer=1`, `Disposal=2`, `Revaluation=3`, `Impairment=4`، وإضافة `Recognition=5`, `CapitalImprovement=6`.
- `CurrencyId` يصبح nullable للنقل غير المالي فقط؛ الحركات المالية تتطلب عملة. لا يُجبر النقل على نسخ عملة لم تعد موجودة على الأصل.
- `AccountingMode` للحركات المالية، و`PostingAttempt`، و`ReversalOfTransactionId?` عند استخدام حركة مالية عاكسة. إذا عُمم رابط العكس من تفاصيل الانخفاض إلى الرأس، تُنقل استخداماته مرة واحدة ولا يبقى رابطان متنافسان.
- `IsPosted` الحالي: إزالته في مرحلة التنظيف بعد نقل القراءات إلى حالة المعاملة والقيد؛ لا يحتفظ النظام ببوابتين قابلتين للتناقض.
- حالات `Draft/Approved/Posting/Posted/PostingFailed/Cancelled/Reversed` للحركات المالية؛ `Executed` للنقل. لا تُستخدم Executed بديلًا لترحيل حركة مالية.
- تاريخ `RecognitionDate` في API هو `TransactionDate` للحركة؛ لا نخزن تاريخين مستقلين قابلين للاختلاف.

### AssetRecognitionDetail → AssetRecognitionDetails

| الحقل | النوع/الدلالة |
|---|---|
| `AssetTransactionId` | int، PK/FK، 1:1 مع Recognition |
| `AcquisitionType` | enum/قيمة مقيدة؛ يحافظ على Purchase/Grant/Transfer/Donation/Inherited ويضيف SelfConstructed |
| `AcquisitionDate` | DateOnly?، تاريخ الاقتناء إن اختلف عن تاريخ الاعتراف |
| `SourcePartyId` | int? → Parties، دون إعادة Suppliers المحذوف |
| `DocumentNumber` | string(100)? |
| `PurchaseCost` | decimal(23,2)? بعملة المستند؛ ليس إلزاميًا للهبة |
| `AdditionalCosts` | decimal(23,2)، بعملة المستند نفسها |
| `MeasurementAmount` | decimal(23,2)، مبلغ القياس لغير الشراء وفق المستند المعتمد |
| `DocumentAmount` | مجموع خادمي؛ لا يقبل قيمة مستقلة متعارضة |
| `CounterAccountId` | int?، مطلوب عند CreateEntry، حساب مقابل صريح |
| `RecognizedCost` | decimal(23,2)?، القيمة الأساسية النهائية؛ null حتى اكتمال الترحيل/الربط |
| `ExchangeRate`, `ExchangeRateDate`, `BaseCurrencyId` | لقطة من الترحيل الفعلي؛ معدل decimal(23,10) |
| `DepreciationBasisBaseAmount`, `ResidualValueBaseAmount` | لقطة أساس/قيمة متبقية معتمدة، decimal(23,2) |

لا يعبر null في RecognizedCost عن قيمة صفر. المعاينة تستخدم DTO مختلفًا عن الحقيقة المعتمدة. التكاليف الإضافية هنا إجمالي موثق لعملة واحدة؛ تفاصيل متعددة العملات تُسوى في مستند المصدر أو تحسين مستقل ولا تُجمع نقديًا دون تحويل.

تعديلات التفاصيل تمر عبر الرأس مع `RowVersion` للرأس وتحديثه؛ لا endpoint مستقل يتجاوز قفل المستند.

## 4. دفعات الأرصدة الافتتاحية

### AssetOpeningBalanceBatch → AssetOpeningBalanceBatches

| الحقل | النوع/الدلالة |
|---|---|
| `Id`, `BatchNumber` | int PK، رقم مستند فريد string(50) من خدمة التسلسل |
| `OpeningDate` | DateOnly، تاريخ القطع المالي؛ يجب أن يساوي أول يوم من السنة المالية المختارة (FR-034) |
| `FiscalYearId`, `FiscalPeriodId` | FK؛ انتماء الفترة والسنة متحقق منه |
| `BaseCurrencyId` | عملة الأساس المعتمدة عند القطع |
| `Status` | Draft / Approved / Posting / Posted / PostingFailed / Cancelled / Reversed |
| `AccountingMode` | CreateEntry / LinkExistingEntry |
| `OpeningEquityAccountId` | حساب مقابل الدفعة عند الإنشاء |
| `JournalEntryId` | int?؛ مرجع القيد المنشأ/المرتبط |
| `PostingAttempt` | int، يزيد لإنشاء محاولة جديدة بعد إلغاء سابقتها |
| `ReversalJournalEntryId` | int?، لا يمحو مرجع القيد الأصلي |
| `InputHash`, `Notes`, `RowVersion` | بصمة المدخلات، ملاحظات، تزامن |
| حقول التدقيق/الاعتماد | التدقيق القياسي، مع استخدام سجل الاعتماد القائم للموافقات |

لا تخزين للإجماليات؛ تُجمع من التفاصيل. يسمح بأكثر من دفعة في الفترة حتى لا يصبح عدد الأصول قيدًا تقنيًا؛ منع التكرار على الأصل ومصدره، لا بفهرس واحد على السنة/الفترة. لا تعارض مع دورات الإهلاك. `OpeningDate` مقيد بأول يوم من السنة المالية المختارة (FR-034)، والحدود 5MB/1000 صف لكل دفعة (FR-033).

### AssetOpeningBalanceDetail → AssetOpeningBalanceDetails

| الحقل | النوع/الدلالة |
|---|---|
| `Id` | int PK |
| `OpeningBalanceBatchId`, `AssetId` | FK؛ زوج فريد داخل الدفعة |
| `OriginalAcquisitionType`, `OriginalAcquisitionDate` | تاريخيات nullable، لا نخمن تاريخ شراء غير معروف |
| `OpeningGrossCarryingAmount` | decimal(23,2)، القيمة الإجمالية عند القطع، لا يلزم أن تساوي ثمن الشراء التاريخي |
| `OpeningAccumulatedDepreciation` | decimal(23,2) |
| `OpeningAccumulatedImpairment` | decimal(23,2) |
| `OpeningCarryingAmount` | خاصية/DTO محسوبة = gross − depreciation − impairment؛ لا عمود مستقل قابل للتعديل |
| `DepreciationBasisBaseAmount`, `ResidualValueBaseAmount` | مدخلات سياسة إهلاك افتتاحية معتمدة، لا تُستنتج من نسبة مجموعة حالية متغيرة |
| `HistoricalInService` | bool، يحدد أن الأصل كان جاهزًا قبل/عند القطع |
| `Notes` | توضيحات المصدر/مستند القياس |

- القيم غير سالبة، وصافي الافتتاح غير سالب. للمكوّن الخاضع للإهلاك، القيمة المتبقية لا تتجاوز الأساس؛ الحالة المهلكة بالكامل مقبولة. خسارة الانخفاض لا تُخلط مع مجمع الإهلاك.
- التواريخ التاريخية تحفظ على الأصل/السطر حسب معناها، ولا يستبدل المجهول بتاريخ اليوم. يحتاج الأصل القابل للإهلاك سياسة بداية/فترات موثقة قبل اعتماد الدفعة.
- تُنشأ أو تُربط أصول Draft بنمط OpeningBalance فقط؛ لا ربط أصل سبق إثباته تشغيليًا.
- التفاصيل متزامنة عبر رأس الدفعة ونسخ الأصول المشاركة. حذف صف مسودة يحرر البطاقة أو يحذف مسودتها التابعة فقط بعد فحص كل المراجع؛ لا cascade.
- فهرس `(AssetId)` لقراءة المصدر؛ التفرد عبر الدفعات/الإثبات يضمنه الحارس المشترك ومعاملة تحديث الأصل، وليس فهرسين مستقلين.

## 5. التحسينات والإهلاك الدوري

### AssetCapitalImprovementDetail → AssetCapitalImprovementDetails

PK/FK `AssetTransactionId`، وصف ومرجع مستند، `DocumentAmount decimal(23,2)`، `CounterAccountId?`، `RecognizedAmountBase?`، لقطة سعر/تاريخ الصرف وعملة الأساس، `InServiceDate`، `UsefulLifeYears`، `ResidualValueBaseAmount`.

حركة مستقلة للأصل ذي مصدر أولي معتمد، لا إثبات أولي ثانٍ. تُحدّد قيمة التحسين المؤهلة في مستند الاعتماد. يبقى الأصل الأساسي على مصدره وعمره؛ التحسين مكوّن مالي/إهلاك إضافي، ولا يعاد توزيع إهلاك تاريخي سابق.

### DepreciationScheduleLine

- إبقاء Amount وOpeningAccumulatedDepreciation وMethod والتواريخ ومرجع الدورة كما هي حقائق/لقطات.
- إضافة `CapitalImprovementTransactionId?`: null للمكوّن الأساسي، FK إلى الحركة للتحسين. لا صف افتتاح اصطناعي.
- إضافة لقطة أساس/قيمة متبقية مستخدمة للحساب فقط إذا كانت لازمة لإثبات المسودة (`DepreciationBasisSnapshot`, `ResidualValueSnapshot`) ضمن كائن لقطة ذي معنى تاريخي؛ ليست أرصدة حية. يوثق هذا الاستثناء المحدد من إزالة الحقول في DEP-032 قبل التنفيذ، ولا يعاد Rate/TotalPeriods كأرصدة محسوبة عامة.
- قيدان فريدان يمنعان تكرار المكوّن في الفترة: `(AssetId,FiscalPeriodId)` حيث المكوّن null، و`(CapitalImprovementTransactionId,FiscalPeriodId)` حيث المكوّن ليس null، وفق سياسة الدورات الفعلية وعدم السماح بدورة ثانية نافذة للفترة نفسها.
- الإهلاك المرجعي للمكوّن = أساسه ناقص قيمته المتبقية؛ المتراكم الافتتاحي للمكوّن الأساسي من افتتاح الأصل، وللتحسين يبدأ من صفر. لا نسخ لمجمع الأصل كله إلى كل تحسين.
- تُجمع مبالغ المكونات في عرض الأصل وفي القيد، مع استمرار تتبع السطر عبر `DepreciationScheduleLineId` الموجود.

## 6. إدارة مستقلة ونقل وجرد

- `AssetTransferDetail`: الحقول From/ToDepartmentId موجودة بالفعل. مصدرها Asset.DepartmentId وطلب النقل الصريح؛ لا Employee.OrganizationalUnitId. تُفحص مطابقة جميع قيم From عند التنفيذ.
- `AssetPhysicalCountDetail`: إضافة `SystemDepartmentId?` و`PhysicalDepartmentId?` وFKs/تنقلات Restrict. يبدأ Physical بالقيمة المؤكدة وفق سياسة إدخال الجرد؛ عدم الفحص مميز عن اختيار إدارة فارغة.
- `IsMatch` أو حساب الفروقات الحالي يشمل الإدارة والموقع والموظف والحالة. لا يؤدي إدخال نتيجة جرد إلى تعديل بطاقة الأصل خلسة؛ تسوية الفروق تطلب حركة نقل معتمدة.
- نطاق الجرد بـ DepartmentId يقرأ إدارة الأصل حتى إن كان EmployeeId=null. لقطة النظام لا تتغير عند نقل الأصل بعد بدء الجرد.

## 7. الربط المحاسبي ومنع التكرار

### JournalEntry

إضافة `SourceType?`, `SourceId?`, `SourceAttempt?`, `SourceOperation?` إلى القيد المنظومي. الأنواع المستهدفة: AssetTransaction / AssetOpeningBalanceBatch / AssetDepreciationRun؛ العملية Create / Reverse. فهرس فريد مصفى على الأربعة عند وجود المصدر. القيد اليدوي تبقى بيانات مصدره null.

إضافة `PostingSnapshot` منظمة ومثبتة وقت الترحيل، تحتوي `SchemaVersion`, `BaseCurrencyId`, `EffectiveDate`، وحقائق تحويل الأسطر ومجاميع التوازن. كائن JSON/owned value تحت ملكية المحاسبة، لا جدول أرصدة. يُحفظ قبل حدث الإكمال في المعاملة نفسها، ولا يكتب بعد نجاح الترحيل في خطوة منفصلة يمكن أن تفشل.

عكس قيد مرتبط بمصدر يحافظ على provenance والقيم الأساسية ويستخدم مفتاح عملية Reverse منفصلًا. قيد فريد على ReversalOfId حيث ليس null يمنع عكسًا مزدوجًا إذا لم يكن موجودًا بالفعل، بعد مراجعة سياق العكس الحالي.

### AssetAccountingAllocation → AssetAccountingAllocations

| الحقل | الدلالة |
|---|---|
| `Id` | PK |
| `AssetTransactionId?`, `OpeningBalanceDetailId?` | واحد فقط غير فارغ؛ مصدر التخصيص |
| `JournalEntryLineId` | FK long إلى سطر القيد |
| `Role` | AssetGross / AccumulatedDepreciation / AccumulatedImpairment / Counterpart / Adjustment |
| `AllocatedDocumentAmount`, `AllocatedBaseAmount` | decimal(23,2)، مبلغ موجب مع جانب Debit/Credit صريح |
| `BaseCurrencyId`, `ExchangeRate`, `EffectiveDate` | حقائق من لقطة الترحيل؛ لا أسعار تخمينية |
| `Status`, `RowVersion` | Reserved / Committed / Released؛ حجز المسودة متزامن |
| `ReversalOfAllocationId?` | رابط الحقيقة العاكسة عند التصحيح، لا حذف للتخصيص المعتمد |

CHECK يفرض XOR للمصدر، وحدود المبالغ وجانبها. فهرس JournalEntryLineId أساس الحجز المجمع، وفهارس المصدر تمنع تكرار نفس السطر/الدور داخل المصدر. لا فهرس Unique على JournalEntryLineId وحده: يجوز شراء عدة أصول بسطر واحد.

التخصيص المنشأ للقيد الجديد يثبت مصدر كل مقدار حتى عند تجميع القيود؛ تخصيص القيد السابق يمنع استعمال المبلغ نفسه مرتين. يبقى مجمل مدين/دائن المصدر متوازنًا حتى إذا توزّع حساب مقابل على عدة أصول. فروق التقريب توزَّع بسياسة المحاسبة المحددة، ولا تُسقط سنتات مجهولة.

## 8. خرائط الحسابات ولقطات الاستبعاد

- `AssetGroup.AccumulatedImpairmentAccountId?` مطلوب عندما يوجد رصيد انخفاض؛ لا fallback صامت إلى مصروف أو حساب التخلص.
- تفاصيل التقييم/الانخفاض تحفظ الحسابات المقابلة المختارة والمبالغ الأساسية المعتمدة. لا تستدعي العرض الحالي أثناء إنشاء قيد سبق اعتماد لقطة مختلفة له.
- الاستبعاد يثبت إجمالي الأساس/التحسينات/تعديل إعادة التقييم، مجمع الإهلاك، مجمع الانخفاض، الصافي، المقابل/المتحصلات/تكلفة الاستبعاد. يمكن أن يكون ذلك كائن لقطة في تفاصيل الاستبعاد بدل أعمدة مبعثرة، مع دقة نقدية صريحة.
- القيد يزيل المكونات المعترف بها ويثبت المتحصلات والفرق من خلال بوابة المحاسبة. اختبار التوازن إلزامي خصوصًا بعد إعادة تقييم/انخفاض/تحسين، وليس مجرد استبدال OriginalValue بقيمة أخرى.

## 9. عقد التقييم الموحد

توسيع `AssetValuation` بقيم: `HasRecognizedSource`, `InitialEntryMode`, `InitialRecognitionDate`, `BaseCurrencyId`, `InitialGrossAmount`, `CapitalImprovements`, `NetRevaluation`, `AccumulatedDepreciation`, `AccumulatedImpairment`, `CurrentValue`, `LastDepreciationDate`, `IsFullyDepreciated`, `HasPendingPosting`.

```text
InitialGross = posted recognition cost OR posted opening gross, effective by asOfDate
AccumulatedDepreciation = opening depreciation + later posted periodic amounts
AccumulatedImpairment = opening impairment + later posted losses + signed reversals
CurrentValue = InitialGross + posted improvements + net revaluation
               - AccumulatedDepreciation - AccumulatedImpairment
```

تُطبق معادلة الاستبعاد/العكس الكامل كحركات إزالة ذات تاريخ نافذ؛ بعد الاستبعاد الكامل القيمة المحتفظ بها صفر، وقبله تبقى القيمة التاريخية. لا تعد الحالة الحالية وحدها فلترًا لإخفاء الحقيقة القديمة. الأصل بلا مصدر معتمد يعرض «غير مثبت» وقيمة مالية null/عقد صريح، لا قيمة صفر مضللة.

`GetValuesAsync` ينفذ استعلامات مجمعة بعدد ثابت لكل صفحة/دفعة، ويشترك معه كل مستهلك. يمنع مصدرين نافذين، والعملات غير المتطابقة، والمصدر المعلق من توليد قيمة معتمدة زائفة. `LastDepreciationDate` أكبر تاريخ سطر دوري مؤهل، لا تاريخ الافتتاح.

## 10. الدقة والتزامن وحذف البيانات

كل مال decimal(23,2)، وسعر صرف decimal(23,10)، والتواريخ المالية DateOnly. لا double ولا حساب صرف يدوي في وحدة الأصول. كل تحديث لمستند يتحقق من نسخة الرأس الأصلية ويحدّثها؛ تحديث تابع لا يلتف على concurrency للرأس.

الحذف للمسودات غير المرتبطة فقط وبحذف تبعيات صريح داخل معاملة؛ المعتمد يُلغى/يُعكس ولا يُحذف. Seeds idempotent وتُنشئ مصادر مالية حقيقية عبر المسار المسموح أو تكتفي بأصول Draft؛ لا تخلق أصول Active بلا إثبات لإرضاء عرض تجريبي.
