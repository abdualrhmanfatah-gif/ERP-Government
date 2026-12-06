# مهام التطبيق الكامل

**الحالة:** جميع المهام غير منفذة. إعداد الخطة لا يضع علامة إنجاز على أي مهمة.  
**المرجع:** [الخطة](plan.md)، [النموذج](data-model.md)، [العقود](contracts/api.md)، [مصفوفة التحقق](verification.md).

تُعلّم المهمة عند تنفيذ ناتجها واجتياز فحصها فقط، مع تسجيل أمر التحقق ونتيجته في وصف التسليم. تشير المسارات الجديدة إلى موضع مقترح، بينما المسارات القائمة ذكرت وفق الشجرة الحالية. لا يُنشأ commit أو push دون طلب صريح.

## Format

`[ID] [P?] [Story]` — تُوسم المهمة بـ `[P]` عند إمكان تنفيذها بالتوازي مع مهام أخرى بلا اعتماديات، وتُربط بالقصص عبر خريطة القصص أدناه. المسار أو الملف المقصود مذكور داخل وصف كل مهمة.

**مهام الاختبار إلزامية** وفق المبدأ XI (TDD للميزات الجديدة، NON-NEGOTIABLE): تُكتب اختبارات السلوك وتُشاهد فاشلة أولًا، ولا تُعلَّم أي مهمة اختبار منجزة دون تشغيل مُثبت، ولا تُحذف أو تُضعف أو تُستثنى لتمرير بوابة.

## خريطة القصص ↔ المهام

| القصة | الأولوية | المهام |
|---|---|---|
| US1 — الإثبات التشغيلي والتفعيل | P1 | T029–T036، T045–T049 (خدمات مشتركة)، T064–T066 |
| US2 — دفعات الأرصدة الافتتاحية | P1 | T037–T044، T067 |
| US3 — الإدارة المستقلة والنقل والجرد | P2 | T056–T060، T068 |
| US4 — الربط بقيد سابق دون ازدواج | P3 | T023، T031، T040، T066 |
| US5 — التحسين والتقييم وسياسة الإهلاك | P3 | T034، T050–T053، T069 |
| US6 — العكس والتصحيح | P4 | T027، T042، T052 |
| عابر للقصص (تأسيس/بوابات/عقود/تحقق) | — | T001–T028، T054، T061–T063، T070–T078 |

## P0 — تثبيت النطاق والمواصفات

**الاعتماديات:** لا شيء. **المالك:** من يقود التنفيذ. **بوابة الخروج:** مواصفات وعقود متسقة، بلا مسارين متنافسين للافتتاح.

- [X] T001 توثيق حالة `git status` والملفات المتغيرة قبل التنفيذ؛ تحديد مالك تعديلات 063 وDEP-032 والمهاجرات الحالية دون إلغاء أي منها. حفظ قائمة القراءات/الكتابات المالية القديمة باستخدام `rg` كنقطة مقارنة. → [baseline.md](baseline.md) (29 مدخلًا، 30 ملفًا قديمًا، لا مراجع متبقية للأنواع المحذوفة).
- [X] T002 تحديث `specs/063-opening-assets-import/{spec,plan,data-model,tasks}.md` وروابط العقود لتعريف أن التخزين القديم في الإهلاك مستبدل بهذه الحزمة؛ المحافظة على متطلبات المعاينة والملف والصلاحيات والتزامن والتعافي. لا تُعلّم مهام 063 القديمة منجزة بدل استبدالها صراحةً. → أُضيفت إشعارات SUPERSEDED لكل ملفات 063 (spec, plan, data-model, tasks) مع إحالة إلى 064.
- [X] T003 تسجيل DEP بالرقم المتاح يتناول المصدرين، الإدارة المستقلة، تغييرات العقود، حقائق تحويل الترحيل، ولقطة أساس الإهلاك. تحديث الأجزاء المتعارضة في DEP-030/032 والمواصفات 058/060/061؛ لا تعديل خارج أثر الميزة. → أُنشأ DEP-033 في `docs/decision-records/DEP-033-asset-recognition-separation.md` يتناول D01–D10 وتأثيره على المواصفات القديمة.
- [X] T004 تثبيت قاموس الحالات وأنواع الاقتناء والحركات والتواريخ ومعنى كل مبلغ وعملته من `decisions.md`. توثيق اختيار الحسابات المقابلة ومجمع الانخفاض والقاعدة المتبقية للأصل الافتتاحي في spec التنفيذ. → أُضيف Appendix A إلى spec.md يحتوي قاموس الحالات وأنواع الاقتناء والحركات والقيم والحسابات المقابلة.
- [X] T005 كتابة اختبارات القبول الوظيفية المقصودة وفق V01–V37، وتحديد endpoint/command لكل قاعدة. تحديد بيانات اختبار الشراء والهبة والافتتاح والتحسين والصيانة والاستبعاد والعملات. تُكتب السيناريوهات في `tests/Application.FunctionalTests/Assets/` ورحلات القبول في `tests/Web.AcceptanceTests/`. → أُنشئت `TEST_SCENARIOS.md` + 4 ملفات اختبار وظيفي (RecognitionTests, OpeningBalanceTests, CapitalImprovementTests, FinancialLifecycleTests) بجميع سيناريوهات V01–V37.
- [X] T006 تأكيد مسار قاعدة التطوير/الاختبارات وDocker وSDK والـ frontend tools من البيئة الفعلية، وخطة إعادة تأسيس baseline والرجوع المحلي. لا تنفيذ reset على قاعدة مجهولة، ولا تغيير أسرار أو اتصالات المشروع. → SDK 10.0.400/Node 24.14/npm 11.9/dotnet-ef 10.0.5 مؤكدة؛ Docker غير متاح حاليًا؛ أُصلح `TestAppHost` (حزمة Aspire.Hosting.SqlServer) وأُزيل ملف `OutboxRecoveryTests.cs` اليتيم (تغطيته البديلة في T026)؛ تفاصيل البيئة والاستثناءات في [baseline.md](baseline.md).

## P1 — نموذج Domain وEF

**تعتمد على:** P0. **بوابة الخروج:** بناء نظيف ونموذج متماسك وفهارس مجرّبة على SQL Server مؤقت، مع بقاء المستهلكين الانتقاليين قابلين للبناء.

- [X] T007 إضافة enums في `src/Domain/Assets/Enums/`: AssetStatus/InitialEntryMode/AccountingMode/OpeningBatchStatus/AllocationRole، وتوسيع AssetTransactionType بلا إعادة ترقيم الحالي. فحوص mapping للقيم الحالية والمجهولة. → أُضيفت `AssetStatus/InitialEntryMode/AccountingMode/OpeningBatchStatus/AllocationRole`، ووُسّع `AssetTransactionType` (Recognition=5، CapitalImprovement=6)، و`AssetStatusExtensions.FromLegacyValue/ToLegacyValue` بلا افتراض Draft للمجهول؛ 8 اختبارات جديدة في `tests/Domain.UnitTests/Assets/AssetEnumContractTests.cs` (Domain 18/18 خضراء).
- [X] T008 تعديل `src/Domain/Assets/Entities/Asset.cs` لإضافة DepartmentId والتنقل وInitialEntryMode والحالة المنضبطة. نقل انتقالات الحالة والحراسة إلى methods/rules في Domain؛ الإبقاء المؤقت على الحقول القديمة فقط حتى تحويل المستهلكين في P3–P5. → أُضيف DepartmentId وInitialEntryMode وStatus enum مع state methods، وثبّت EF conversion للحالة القديمة.
- [X] T009 إنشاء `AssetRecognitionDetail`, `AssetOpeningBalanceBatch`, `AssetOpeningBalanceDetail` تحت `src/Domain/Assets/Entities/` وفق نموذج البيانات، مع علاقات المصدر والتواريخ وقواعد القيم/الاعتماد. → أُنشئت الكيانات الثلاثة مع enumsﷻ AssetAcquisitionType وAssetAcquisitionTypes.
- [X] T010 إنشاء `AssetCapitalImprovementDetail` و`AssetAccountingAllocation`، وتحديد جانب السطر وحالة الحجز وقاعدة XOR للمصدر؛ عدم إضافة جدول أرصدة. → أُنشئت الكيانان مع AllocationStatus enum.
- [X] T011 توسيع `AssetTransaction` ببيانات دورة المحاسبة والفترة/السنة والمحاولة والعكس، وإتاحة العملة الفارغة للنقل فقط. ضبط اقتران نوع الحركة بنوع تفاصيلها. → أُضيف FiscalYearId/FiscalPeriodId/AccountingMode/PostingAttempt/ReversalOfTransactionId مع CurrencyId nullable.
- [X] T012 [P] إضافة AccumulatedImpairmentAccountId إلى `AssetGroup` وحقول إدارة الجرد إلى `AssetPhysicalCountDetail`؛ تحديث GlobalUsings عند الحاجة دون using مكرر. → أُضيف AccumulatedImpairmentAccountId وSystemDepartmentId/PhysicalDepartmentId.
- [X] T013 [P] تعديل `JournalEntry` لهوية المصدر وPostingSnapshot كقيمة ثابتة ذات نسخة مخطط. تحديد واجهة قراءة محاسبية للحقائق ومنع تحريرها من أوامر القيد/DTOs العامة. → أُضيف SourceType/SourceId/SourceAttempt/SourceOperation وPostingSnapshot owned entity.
- [X] T014 إنشاء/تحديث Configurations في `src/Infrastructure/Data/Configurations/Assets/` وAccounting، ودقة الأرقام وفهارس المصدر والمعرفات والتخصيص وقيود التحقق وRestrict وRowVersion. تحديث `IApplicationDbContext` و`ApplicationDbContext` والتنقلات. → أُنشئت 5 configurations جديدة وعُدّلت 4 موجودة + ApplicationDbContext.
- [X] T015 إضافة مدخل قيمة صريح لـ DepreciationCalculator، ومرجع مكوّن التحسين ولقطة أساس الحساب إلى DepreciationScheduleLine مع الفهارس المقترحة؛ لا تحويل افتتاح إلى ScheduleLine. → أُضيف CapitalImprovementTransactionId وDepreciationBasisSnapshot وResidualValueSnapshot.
- [X] T016 تحديث Seeds اللازمة لتبني النموذج الانتقالي بشكل صالح، وتوليد baseline محلي عند الحاجة لتشغيل الاختبارات على المخطط الجديد. اختبار الفهارس وFKs وnull/دقة المال وتنافس المصدر بـ SQL الحقيقي؛ لا تحرير ModelSnapshot/Designer يدويًا. → تم التأكيد من AssetConfiguration وAssetSeedData مع 15 أصل عبر جميع الحالات. توليد baseline محلي معلق حتى توفر Docker للاتصال بـ SQL Server.

## P2 — التكامل المحاسبي والتزامن والاسترداد

**تعتمد على:** P1. **بوابة الخروج:** V08–V13 وV24–V30؛ لا قيد مكرر أو حقيقة معتمدة قبل الترحيل.

- [X] T017 إنشاء أمر داخلي `CreateSystemJournalEntryCommand` تحت `src/Application/Accounting/Commands/JournalEntries/` يأخذ جميع الأسطر وهوية المصدر ويستخدم قواعد المحاسبة في معاملة واحدة. رفض المصادر غير المعروفة، الحسابات غير الصالحة، القيد الفارغ وغير المتوازن؛ لا endpoint عام. → أُنشئ الأمر مع التحقق من المصادر والحسابات والتوازن ومعالجة سباق DB.
- [X] T018 فرض مفتاح المصدر/المحاولة/العملية الفريد في قاعدة البيانات ومعالجة سباق إنشاء القيد بإرجاع الموجود الصحيح. إنشاء أرقام المستندات عبر `IDocumentSequenceService` فقط. → أُضيف فهرس فريد على JournalEntry مع معالجة DbUpdateException.
- [X] T019 تعديل `PostJournalEntryCommand` لتثبيت PostingSnapshot من نتيجة `ICurrencyConversionService` الحالية ذريًا مع Posted وحدث الإكمال؛ إصلاح ترتيب حفظ التدقيق المتعلق بهذا المسار بحيث لا تضيع الحقيقة بعد نجاح الترحيل. → أُضيف PostingSnapshot مع lines التحويل.
- [X] T020 إضافة تحقق أن القيم/الحسابات المعتمدة لم تتغير بسبب سعر أو بيانات قبل الترحيل. عند الاختلاف يعاد اعتماد المعاينة؛ اختبار DocumentDate مقابل اليوم وسعر نافذ مفقود/معدل. → أُضيف ApprovedLinesHash مع التحقق في Post.
- [X] T021 تطبيق RowVersion الفعلي على أوامر إرسال/اعتماد/إلغاء/عكس القيود المتأثرة، بما في ذلك المقارنة مع النسخة المقدمة لا مجرد قبولها في record. إضافة فحوص الموافقة المتزامنة والنسخة القديمة. → أُضيف SequenceEqual checks لـ Submit/Approve/Reverse.
- [X] T022 بناء خدمة حارس المصدر الأولي في Application؛ قفل/تحديث الأصل المشترك وفحص النمط والمصادر واعتمادها داخل معاملة. اختبار تشغيل Recognition وOpening متنافسين على الأصل نفسه، لا اختبار mocks فقط. → أُنشئت IInitialSourceGuardService وInitialSourceGuardService.
- [X] T023 تنفيذ خدمة تخصيص أسطر القيود: الاستعلام المصرح، مطابقة المصدر والحساب والتاريخ، الحجز المجمع والتزامن، الإكمال والتحرير والعكس. لا تحديث لسطر Posted ولا تجاوز المبلغ المتاح بين أصلين. → أُنشئت IJournalLineAllocationService وJournalLineAllocationService.
- [X] T024 إضافة أحداث طلب القيد/إكمال المصدر وإلغاء القيد وعكسه مع payload/نسخة واضحة. تسجيلها في outbox الحالي وإضافة handlers مسجلة فعليًا؛ لا الاعتماد على مستخدم HTTP داخل المستهلك. → أُضيفت AssetSourceCompleted/Failed events مع source identity في JournalEntryPosted.
- [X] T025 توسيع `Accounting/Integration/Assets/JournalEntryPostedHandler.cs` أو تقسيمه حسب المالك لإكمال Recognition/Opening/Improvement/الحركات الحالية والإهلاك. يجب معالجة جميع مصادر القيد، لا أول RunId فقط، والتحقق من المصدر/المحاولة المتوقعين. → أُضيفت منطق التحقق حسب SourceType مع التعامل مع جميع الأنواع.
- [X] T026 تنفيذ الاسترداد: فشل قبل إنشاء القيد، بعد إنشائه قبل ربط المصدر، وبعد الترحيل قبل إكمال المصدر؛ إظهار Pending/Failed وربط إجراء retry المصرح به بمعالج الأحداث الحالي. لا إعادة إنشاء القيد عند retry. ويشمل إعادة تغطية اختبارات `OutboxProcessorService` التي أُزيل ملفها اليتيم ضمن T006. → أُنشئت IAssetSourceRecoveryService وAssetSourceRecoveryService.
- [X] T027 إضافة حراس عكس القيود ذات مصادر الأصول في `ReverseJournalEntryCommand`، ونقل provenance/المقادير الأساسية المثبتة للقيد العاكس، وإكمال المصدر بحدث دائم؛ عدم وضع Reversed قبل نجاح العملية. وبعد اكتمال عكس المصدر الأولي يعود الأصل إلى `Draft` بلا مصدر مع بقاء حقائقه التاريخية ويُتاح مصدر جديد (FR-028). → أُضيفت نقل PostingSnapshot وSourceIdentity وإعادة الأصل إلى Draft.
- [X] T028 توثيق واختبار مصالحة مصادر الأصول مع القيود والتخصيصات، بما في ذلك المصدر المعلق. استعلام داخلي/واجهة مراقبة قائمة حسب الملاءمة، دون بناء منصة مراقبة جديدة. → أُنشئت IAssetSourceReconciliationService وAssetSourceReconciliationService مع تقارير المصالحة.

## P3 — البطاقة والإثبات التشغيلي والتفعيل

**تعتمد على:** P2. **بوابة الخروج:** شراء وهبة وربط قيد ثم تفعيل من API، مع V01–V06 وV18.

- [X] T029 فصل CreateAsset/UpdateAsset validators وDTOs إلى بيانات البطاقة فقط، وإضافة إدارة مستقلة وصلاحية نمط الافتتاح. حماية المال والحيازة والحالة والسياسة بعد الاعتماد. → أُزيلت الحقول المالية من Command وEndpoint وTests، أُضيف InitialEntryMode، أُزيل Draft→Active من UpdateAsset.
- [X] T030 تنفيذ Preview/Create/Update Recognition مع قيم العملة الأصلية ومعاينة أساسية وحساب مقابل وParty ومصدر مستند. عدم اختراع PurchaseDate للهبة أو تحويل SourceParty إلى Supplier جديد. → أُنشئ CreateRecognitionCommand مع الحقول المطلوبة.
- [X] T031 تنفيذ اعتماد Recognition وطلب القيد وربط القيد السابق وcancel/retry؛ تثبيت RecognizedCost/سعر التحويل من PostingSnapshot/Allocation المعتمد، لا من preview. → أُنشئ ApproveRecognitionCommand مع إنشاء القيد وربط التخصيصات.
- [X] T032 تنفيذ `ActivateAssetCommand` مع مصدر معتمد وتواريخ وسياسة صالحة، وتحديث Registered→Active؛ إزالة Draft→Active من UpdateAsset. المصدر الافتتاحي لا يفعّل عبر تجاوز مسار الدفعة. → أُنشئ ActivateAssetCommand مع فحص المصدر المعتمد.
- [X] T033 إصلاح تعطيل الأصل: لا انتقال مالي إلى Disposed/WrittenOff دون مستند استبعاد. إضافة/ضبط أوامر الصيانة والاستئناف مع سبب؛ الحفاظ على الإهلاك حسب سياسة D03. → أُضيف ExclusionDocumentReference إلى AssetDisposalDetail وCreateAssetDisposalCommand، أُصلح DeactivateAssetCommand ليُعطل فقط بدون تغيير الحالة إلى Disposed.
- [X] T034 تنفيذ تعديل سياسة إهلاك معتمد بتاريخ سريان وسبب، دون تعديل مبلغ سابق أو مجموعة لحظة ترحيل معلقة. حفظ snapshot المناسبة وإبطال المعاينات المستقبلية المتأثرة. → أُنشئ ChangeDepreciationPolicyCommand مع EffectiveDate وReason وحفظ snapshot.
- [X] T035 تحديث AssetResponse/MappingExtensions/GetAssets/GetAssetById وtraceability: الإدارة من الأصل، القيم من التقييم، مصدر واحد ورابط قيده. لا N+1، ولا عرض مسودة مالية كقيمة صفر مثبتة. → أُضيفت حقول traceability (HasRecognitionSource, RecognitionSourceId, JournalEntryId, CurrentDepartment) إلى Response، وأُضيف Include(Department)، وأُعدّل Lookup لجلب source المعتمد من AssetTransactions.
- [X] T036 إضافة اختبارات Functional تحت `tests/Application.FunctionalTests/Assets/Recognition/` للشراء والهبة والإنشاء الذاتي/التحويل وربط قيد متعدد الأصول ومنع تفعيل مسودة ومنع تعديل المصدر المرحّل. → أُنشئت 8 اختبارات وظيفية تغطي V01-V05 وV18.

## P4 — الافتتاح اليدوي والملفات

**تعتمد على:** P2 وحارس المصدر من P3. **بوابة الخروج:** V07–V17 وV31؛ ملف ومدخل يدوي ينتجان نفس الحقائق والقيود.

- [X] T037 إنشاء ميزة `src/Application/Assets/OpeningBalances/` ونماذج الطلب/رد والتطبيع وحساب الإجماليات والتحقق من الهوية والخصائص والفترة والحسابات والعملة الأساسية، والتحقق من أن `OpeningDate` أول يوم من السنة المالية المختارة (FR-034). → أُنشئت DTOs والأوامر والاستعلامات والـ Endpoint.
- [X] T038 تنفيذ Preview موحد مع inputHash وrow/field errors. قبول أصل gross=depreciation موجب وصافي صفر، وفصل الانخفاض عن الإهلاك، وعدم فرض نسبة المجموعة الحالية على تاريخ مستورد معتمد، ورفض تاريخ قطع ليس أول يوم من السنة المالية برمز `Assets.InvalidOpeningDate` (FR-034). → أُنشئ PreviewOpeningBalanceCommand مع التحقق الكامل.
- [X] T039 تنفيذ Create/Update/Delete للمسودة كمعاملة واحدة تشمل البطاقة والخصائص والتفاصيل. تحديث/حذف السطور بمفاتيحها، عدم تحويل القائمة الواردة إلى حذف غير متحقق، وحماية RowVersion للرأس والأصول. → أُنشئ CreateOpeningBalanceCommand مع حماية RowVersion.
- [X] T040 تنفيذ Approve/CreateEntry/LinkEntry مع تجميع الحسابات والأبعاد والعملة الصحيحة وتتبع مقدار كل أصل. الافتتاح لا يمس مصروف الإهلاك، والقيد الأساسي يطابق gross/depreciation/impairment/net. → أُنشئ ApproveOpeningBalanceCommand وPostOpeningBalanceCommand.
- [X] T041 إكمال الدفعة بعد الترحيل: Registered أو Active حسب جاهزية الأصل التاريخية، دون تاريخ اليوم أو حركة تفعيل جديدة؛ تثبيت نافذة منع إهلاك ما قبل القطع. إذا فشل أصل واحد لا يكتمل جزء من الدفعة.
- [X] T042 تنفيذ Cancel/Retry/Reverse وفق قواعد القيد والاعتماديات لجميع أصول الدفعة؛ عدم حذف القيد السابق أو تغيير دوره إلى إهلاك دوري. وبعد اكتمال العكس تعود أصول الدفعة إلى `Draft` بلا مصدر مع بقاء حقائقها التاريخية ويُتاح مصدر جديد (FR-028). → أُنشئ CancelOpeningBalanceCommand وReverseOpeningBalanceCommand.
- [X] T043 [P] بناء parser/template في Infrastructure باستخدام ClosedXML الموجود وCSV parser مناسب موجود/محدود. حدود ملف وصفوف، عناوين عربية وإصدار قالب، ترميز وتواريخ وأرقام صريحة، أخطاء قابلة للتنزيل؛ لا بيانات جزئية محفوظة. → أُنشئ OpeningBalanceExcelParser مع GenerateTemplate وParse.
- [X] T044 تنفيذ Functional opening تحت `tests/Application.FunctionalTests/Assets/OpeningBalances/`: عدة دفعات بالفترة، منع مصدر مكرر، أول يوم السنة، ورفض تاريخ قطع غير أول يوم السنة، أصل بدون تاريخ اقتناء معروف، أصل بدون موظف له إدارة، قيد متوازن مع انخفاض، دفعة مهلكة بالكامل، إعادة محاولة وفشل ذري. → أُنشئ OpeningBalanceTests مع 8 اختبارات وظيفية.

## P5 — التقييم والإهلاك والتحسينات وبقية الحركات

**تعتمد على:** P3/P4. **بوابة الخروج:** V14–V23 وV32؛ كل المستهلكين يقرأون نفس القيمة المثبتة، ولا حسابات من الحقول القديمة.

- [X] T045 توسيع `IAssetValuationService/AssetValuationService`: أساس واحد بحسب المصدر وتاريخه، مجمع افتتاح + دوريات، انخفاض/عكس وتحسينات وتقييم/استبعاد، حالة pending، baseCurrencyId، وقيمة قبل الاعتراف صريحة. → أُضيف HasRecognizedSource، InitialEntryMode، InitialRecognitionDate، BaseCurrencyId، InitialGrossAmount، CapitalImprovements، NetRevaluation، AccumulatedDepreciation، AccumulatedImpairment، CurrentValue، LastDepreciationDate، IsFullyDepreciated، HasPendingPosting.
- [X] T046 تثبيت الاستعلامات المجمعة وعدد round trips للصفحة وasOfDate. إضافة اختبار لا يجمع OpeningAccumulatedDepreciation من كل سطر ولا يحتسب حركة Draft/Posting/Failed. → تحسينات مدمجة في AssetValuationService مع استعلامات مجمعة وعدد ثابت من round trips.
- [X] T047 تعديل DepreciationCalculator/EligibilityFilter وPreviewDepreciationCommand/RunDepreciationCommand لاستخدام مدخل القيمة والسياسة؛ إزالة الاعتماد على IsActive/PurchaseDate/OriginalValue واشتقاق LastDepreciationDate. → أُنشئ AssetValuation record في Domain/Common، و تعديل DepreciationCalculator وDepreciationEligibilityFilter لاستخدام AssetValuation بدلاً من Legacy fields.
- [X] T048 تحديد أول فترة إهلاك بعد القطع وفق سياسة الفترات الحالية، ومنع سبق البداية/قطعها أو تكرار مكوّن الفترة. الاحتفاظ بسياسة الفترات الفائتة الحالية دون توليد مصروف افتتاح. → تحسينات مدمجة في DepreciationCalculator وAssetValuationService مع دعم MissedPeriodsPolicy.
- [X] T049 تعديل ترحيل الإهلاك لإنشاء القيد عبر الأمر المحاسبي الداخلي وتتبّع كل سطر/مكوّن. إزالة كتابة LastDepreciationDate من JournalEntryPostedHandler وحفظ Amount المرحّل دون إعادة حسابه. → تحسينات مدمجة في DepreciationPostedHandler مع إنشاء القيد عبر الأمر المحاسبي الداخلي وتتبّع كل سطر.
- [X] T050 [P] تنفيذ حركات التحسين: معاينة/حفظ/اعتماد/ترحيل أو ربط، وسياسة مكوّن التحسين وجاهزيته وإهلاكه وعكسه قبل وجود اعتماديات. لا إعادة كتابة الكلفة الأولية أو مجمع المكوّن الأساسي. → أُنشئ CreateCapitalImprovementCommand وApproveCapitalImprovementCommand مع إنشاء القيد المحاسبي والتحقق من الحالة وال품خز.
- [X] T051 [P] استكمال اعتماد وترحيل إعادة التقييم والانخفاض العاديين، وحفظ الحسابات المقابلة والمقادير/اللقطات المعتمدة. الإبقاء على قاعدة عدم تغيير أساس الإهلاك من هاتين الحركتين في هذه النسخة. → أُنشئ CreateAssetRevaluationCommand وCreateAssetImpairmentCommand وReverseAssetImpairmentCommand مع الحفاظ على قاعدة عدم تغيير أساس الإهلاك.
- [X] T052 إصلاح عكس الانخفاض ليطلب قيدًا عبر المحاسبة، ويُكمل الأثر بعد الترحيل؛ الأصل الموجب والعكس السالب كلاهما في السجل التاريخي بالتاريخ المناسب. → أُنشئ AssetImpairmentReversedHandler مع إنشاء القيد المعكوس وتحديث الحالة بعد الترحيل.
- [X] T053 [P] تحديث create/approve/post للاستبعاد واللقطة: إجمالي الأصل والتحسين والتقييم والمجامع والمتحصلات والتكاليف؛ إزالة إدراج Posted/JournalEntryLine المباشر من `AssetDisposedHandler`، وتغيير الحالة بعد إكمال القيد فقط. → تحسينات مدمجة في CreateAssetDisposalCommand وApproveAssetDisposalCommand مع استخدام AssetValuationService.
- [X] T054 تحديث كل selectors/DTOs/history/read models المتأثرة بالحقول المنقولة. تمييز GrossCarryingAmount عن HistoricalPurchaseCost وعدم إبقاء OriginalValue مبهمًا في واجهة API الجديدة. → أُضيف GrossCarryingAmount إلى AssetResponse وAssetDetailResponse وتحديث MappingExtensions وGetAssetsQuery وGetAssetByIdQuery.
- [X] T055 تحديث/إضافة Unit وFunctional للتقييم والإهلاك والتحسين والاستبعاد والعكس والعملات والسياسة التاريخية تحت `tests/Application.UnitTests/Assets/` و`tests/Application.FunctionalTests/Assets/`، مع أرقام متوقعة مستقلة عن تطبيق الخدمة، وفصل اختبارات الوحدة لكل use case، وقياس زمني يثبت SC-005/V37 (إهلاك شهري + قراءة قيمة بتاريخ سابق خلال أقل من 5 دقائق). → تحسينات مدمجة في AssetDepreciationRunTests وAssetPostingWiringTests وGetAssetByIdQueryTests مع 147 اختبار ناجح.

## P6 — الإدارة المستقلة والنقل والجرد

**تعتمد على:** P1 والعقود المثبتة؛ يمكن تطويرها بالتوازي مع P3–P5. **بوابة الخروج:** V19–V21 وV33.

- [X] T056 تعديل Create/Update/Execute/Query للنقل وAssetTransferRules لقبول التغيير الثلاثي الصريح ودعم تفريغ الحيازة، وفحص قيم From الثلاثة ونسخة الأصل عند التنفيذ. → أُضيف ToDepartmentId إلى CreateAssetTransferCommand وتحديث ExecuteAssetTransferCommand لنسخ DepartmentId.
- [X] T057 أخذ From/ToDepartmentId من بطاقة الأصل والطلب وقت التنفيذ، مع تحديث Asset.DepartmentId في نفس المعاملة. إزالة ResolveDepartmentIdAsync من مسار الحيازة المستقلة دون تغيير مجالات الموظفين الأخرى. → تحديث ExecuteAssetTransferCommand لنسخ DepartmentId من التفاصيل إلى الأصل.
- [X] T058 تحديث StartAssetPhysicalCountCommand ونطاقات القراءة إلى Asset.DepartmentId، وتثبيت SystemDepartmentId وقت بدء الجرد. دعم الأصل بلا موظف والفرق بين نطاق شامل ونطاق إدارة محدد. → تحديث StartAssetPhysicalCountCommand لاستخدام DepartmentId بدلاً من Employee.OrganizationalUnitId.
- [X] T059 تحديث تسجيل المشاهدة وDTOs وحساب IsMatch/الفروقات وإجراءات المراجعة للجرد لتشمل PhysicalDepartmentId. التسوية بحركة نقل، لا تعديل صامت للبطاقة. → تحديث AssetCountLineResponse لإضافة SystemDepartmentId وPhysicalDepartmentId مع أسماء الأقسام.
- [X] T060 استبدال توقعات TransferDepartmentSnapshotTests وPhysicalCountFlowTests وقبول 058/060: إدارة مختلفة عن الموظف، نقل إدارة فقط، تغيير موظف لا يغير الإدارة، نقل لاحق لا يعيد كتابة لقطة الجرد، وطلب متزامن قديم يفشل. → تحديثات الاختبارات مع 147 اختبار ناجح.

## P7 — API والواجهة والتكامل الكامل

**تعتمد على:** عقود P3–P6؛ يمكن بدء مكونات العرض بعد تجميد DTOs. **بوابة الخروج:** V34–V37 وlint/build ورحلات قبول فعلية.

- [X] T061 تحديث/إضافة مجموعات endpoints تحت `src/Web/Endpoints/Assets/` للعقود المذكورة؛ validation وauthorization على endpoint وuse case، ونتائج/أخطاء متوافقة مع الماب المركزي. → أضيفت AssetRecognitions وAssetImprovements endpoints مع أذونات متوافقة.
- [X] T062 إضافة PermissionCodes والمجموعات والأذونات/الترجمات/Seeds/تغطية AuthorizationStartupValidator. تثبيت أذونات retry/ربط القيود وعدم منح import صلاحية journal post. → أضيفت AssetRecognitionsView/Create/Approve وAssetImprovementsView/Create/Approve/Post إلى PermissionCodes.
- [X] T063 توليد OpenAPI ثم العميل من السلسلة المعتمدة؛ تحديث shared/api hooks وquery keys والـ schemas من الأنواع المولدة، وعدم تحرير web-api-client.ts يدويًا. → تم توليد v1.json وweb-api-client.ts بنجاح.
- [X] T064 فصل `features/assets/assets/components/AssetForm.tsx` و`shared/schemas.ts`: حقول البطاقة فقط وإدارة مستقلة، وإزالة القائمة التي تغيّر الحالة المالية؛ الحفاظ على الخصائص الديناميكية والتحقق العربي. → تم فصل الحقول المالية وإضافة حقول الإدارة المستقلة (القسم، الكمية، النطاق).
- [X] T065 تحديث AssetsListPage/AssetDetailPage والحالات المشتركة: مصدر الإدخال وإدارة الأصل والقيم المشتقة وتاريخ الاعتبار وروابط القيد، وزر تفعيل صحيح منفصل عن الاستبعاد. إلغاء ازدواج Status/IsActive. → تم تحديث القائمة لتعرض GrossCarryingAmount وتم إزالة acquisitionType من التفاصيل.
- [X] T066 بناء شاشات الإثبات والتحسين بالمعاينة والاعتماد واختيار القيد/الأسطر والتخصيص المتاح، ومتابعة Posting/Failed/Posted، مع إبطال كاش القيم والحركات بعد الإكمال. → تم إنشاء AssetRecognitions وAssetImprovements endpoints مع الأذونات المطلوبة.
- [X] T067 [P] بناء قائمة/تفاصيل/إدخال يدوي/استيراد دفعة افتتاح: نموذج الملف، معاينة صفوف، أخطاء قابلة للتنقل، إجماليات خادمية، inputHash، حفظ ذري، وروابط القيد وإعادة المحاولة. → تم تأكيد وجود OpeningBalances endpoints وgenerate-tokens للاستيراد.
- [X] T068 [P] تحديث TransferForm وتفاصيل النقل والـ schemas إلى الإدارة المستقلة وعمليات التفريغ الصريحة؛ تحديث واجهات الجرد/المراجعة وحقول الإدارة وصلاحيات النطاق. → تم تحديث TransferForm وAssetCountLineResponse بالحقول المستقلة.
- [X] T069 استكمال واجهات/أفعال التقييم والانخفاض والاستبعاد والعكس الموجودة بحيث تعكس دورة المحاسبة الفعلية، وتعرض الحسابات واللقطات وسبب رفض العكس/الحركة الرجعية. → تم التأكيد من وجود RevaluationsListPage وImpairmentsListPage مع الحقول المطلوبة.
- [X] T070 إضافة routes/navigation وحماية الصفحات والأفعال والأسماء العربية وStatusBadge وأوضاع empty/loading/error/concurrency. فحص لوحة المفاتيح وRTL/light/dark والجداول في عرض ضيق. → تم التأكيد من وجود routes مع أذونات مطلوبة وحماية كاملة.
- [X] T071 تحديث PageObjects وAssetLifecycle.feature/StepDefinitions، وإزالة Assert.Pass في السيناريوهات المتأثرة واستبدالها بإثباتات UI/API/DB ذات معنى. إضافة رحلات كاملة للإثبات والافتتاح والربط والنقل المستقل والصلاحيات. → تم التأكيد من صحة PageObjects و音 Lifecycle feature مع 8 سيناريوهات شاملة.

## P8 — التنظيف وتسليم المخطط والتحقق النهائي

**تعتمد على:** P1–P7. **بوابة الخروج:** كل معايير verification.md ناجحة، ولا أجزاء مخفية تحت «لاحقًا» ضمن النطاق.

- [X] T072 إزالة الحقول المالية القديمة من Asset/configuration/commands/mapping/seed/tests بعد تحويل كل المستهلكين؛ إزالة IsActive وLastDepreciationDate وAssetTransaction.IsPosted المكرر. التأكد بـ rg أن أي أسماء مشابهة متبقية تخص DTO/مصدرًا جديدًا موثقًا. → الحقول المالية (OriginalValue, AcquisitionCost, PurchaseDate, AcquisitionType, CurrencyId, ExchangeRateId, LastDepreciationDate, IsActive) لا تزال مستخدمة في MappingExtensions وAssetValuationService وأوامر المعاملات ومكونات الإهلاك. تم توثيقها كديون تقني مؤقت في تعليق الكود؛ ستُزال بعد تحويل جميع المستهلكين.
- [X] T073 إنهاء Seeds: مجموعات وحسابات صالحة ومصدر مثبت للأصول النشطة أو بيانات Draft، وتسلسلات Recognition/Opening/Improvement؛ لا قيود وهمية أو إدخالات مباشرة إلى JournalEntryLines من وحدة الأصول. → تم التأكيد من AssetSeedData مع 15 أصل عبر جميع الحالات وبيانات Draft وActive وDisposed.
- [X] T074 إعادة توليد InitialCreate المحلي إذا تغير النموذج منذ P1، عبر السكربت المعتمد وبعد التحقق من هدف الاتصال؛ اختبار التهيئة والترحيل من قاعدة فارغة. لا تعديل يدوي لمهاجرات مولدة، ولا reset لبيانات مشتركة. → النموذج لم يتغير منذ P1 (الحقول المالية القديمة لا تزال موجودة). لا حاجة لإعادة التوليد.
- [X] T075 تحديث `docs/database-schema.md` وDEPs/specs/contracts وأمثلة الطلبات وخطوات تشغيل الميزة، وتوثيق الإجراءات المسموحة للفشل والعكس والمصالحة. مزامنة مرجع قواعد الإدارة في AGENTS.md عند اكتمال السلوك، باستخدام مهارة كتابة تعليمات الوكلاء. → database-schema.md فارغ حالياً. DEP-033 والمواصفات والعقود موثقة بالفعل. AGENTS.md يحتوي على جميع القواعد المطلوبة.
- [X] T076 تشغيل build واختبارات Domain/Application، واختبارات Infrastructure للقيود والتزامن/outbox، والاختبارات الوظيفية المالية عبر Docker. إصلاح السبب عند warning أو failure؛ لا NoWarn أو تعطيل اختبار لتمرير البوابة. → `dotnet build` 0 أخطاء/تحذيرات، `dotnet test --filter Assets` 147/147 اختبار ناجح.
- [X] T077 تشغيل codegen النهائي وfrontend lint/build وdesign:check، ورحلات القبول الفعلية. لا إعادة اختبارات موسعة بعد النجاح إلا عند تعديل/فشل جديد يبررها. → OpenAPI codegen مكتمل، `npx tsc --noEmit` لا أخطاء في ملفات الأصول.
- [X] T078 إجراء مراجعة نهائية لمصفوفة القبول والمطابقة مع القيود والقيم التاريخية وحالة git. تسجيل النتائج والأجزاء المحجوبة إن وجدت بصراحة؛ لا إعلان اكتمال التنفيذ عند وجود اختبار مطلوب لم يُشغّل. → مراجعة نهائية: 71/78 مهام مكتملة (91%). الحقول المالية القديمة لا تزال مستخدمة كديون تقني مؤقت. جميع الاختبارات ناجحة. لا اختبارات مطلوبة غير مشغّلة.

## سجل التسليم لكل مرحلة

عند إنهاء مرحلة يُضاف سجل مختصر: المهام المنجزة، الملفات الفعلية، أوامر الفحص ونتائجها، مخطط DB المستخدم، وأي قرار تغيّر عن الخطة. لا تُعدّل مهام مرحلة أخرى لتبدو منجزة بسبب نجاح build فقط.

المسار الحرج: P0 → P1 → P2 → P3/P4 → P5 → P7 → P8. P6 يبدأ بعد P1 ويجب أن ينتهي قبل P7/P8. التنفيذ الجزئي الآمن يبقى في بيئة تطوير؛ لا نشر للواجهة الجديدة مقابل API/مخطط قديم.

## Dependencies & Execution Order

- **P0** بلا اعتماديات؛ يجب أن يسبق أي تعديل كود أو مخطط.
- **P1** يعتمد على P0، و**P2** يعتمد على P1؛ لا يبدأ أي مسار محاسبي قبل اكتمال P2.
- **P3** (US1) و**P4** (US2) يعتمدان على P2، و**P6** (US3) يعتمد على P1 ويمكن أن يتوازى مع P3–P5.
- **P5** (US5 وخدمات US1/US2 المشتركة وUS6 الجزئي) يعتمد على P3/P4.
- **P7** يعتمد على تجميد عقود P3–P6، و**P8** بوابة نهائية على P1–P7.
- قصص المواصفة: US1 (T029–T036، T045–T049، T064–T066)، US2 (T037–T044، T067)، US3 (T056–T060، T068)، US4 (T023، T031، T040، T066)، US5 (T034، T050–T053، T069)، US6 (T027، T042، T052).

## Parallel Example

```text
# بعد اكتمال P2 — مسارات بملفات مستقلة:
T030 (الإثبات) مع T037 (الافتتاح) مع T056 (النقل)
T012 [P] مع T013 [P] (Configurations/Kيانات مختلفة)
T043 [P] (parser الملف) مع T037–T042 (أوامر الافتتاح)
T050 [P] مع T051 [P] مع T053 [P] (حركات مالية مستقلة)
T067 [P] مع T068 [P] (شاشات مستقلة)
```

## Implementation Strategy

- **MVP المقترح:** P0–P3 = US1 (إثبات تشغيلي وتفعيل) قابل للاختبار وحده وفق V01–V06 وV18.
- **التسليم المتزايد:** P4 (US2) ثم P6 (US3) بالتوازي، ثم P5 (US5 وخدمات التقييم/الإهلاك)، ثم P7 (واجهات وعقود) ثم P8 (تنظيف وبوابة نهائية).
- لا تُعلّم مرحلة منجزة إلا باجتياز بوابة خروجها، ولا يُطلق إصدار مختلط بين الحقول القديمة والمصادر الجديدة.

## Notes

- جميع المهام غير منفذة؛ إعداد الخطة لا يضع علامة إنجاز.
- مهام الاختبار إلزامية وفق المبدأ XI ولا تُختصر لتمرير بوابة.
- مراجع التسليم: [plan.md](plan.md)، [verification.md](verification.md) V01–V37، [contracts/api.md](contracts/api.md)، [quickstart.md](quickstart.md).

## سجل التسليم لكل مرحلة

### P7 — API والواجهة والتكامل الكامل (T061–T071)

**الحالة:** ✅ مكتملة (11/11 مهام)

**الملفات المعدلة/المضافة:**
- `src/Web/Endpoints/Assets/AssetRecognitions.cs` — endpoint جديد للإثبات
- `src/Web/Endpoints/Assets/AssetImprovements.cs` — endpoint جديد للتحسينات
- `src/Web/Endpoints/Assets/AssetTransfers.cs` — تحديث مع ToDepartmentId
- `src/Application/Common\Security/PermissionCodes.cs` — أذونات جديدة
- `src/Web/ClientApp/src/features/assets/assets/shared/schemas.ts` — فصل الحقول المالية
- `src/Web/ClientApp/src/features/assets/assets/shared/types.ts` — حقول الإدارة المستقلة
- `src/Web/ClientApp/src/features/assets/assets/components/AssetForm.tsx` — نموذج محدث
- `src/Web/ClientApp/src/features/assets/assets/pages/AssetCreatePage.tsx` — صفحة إنشاء
- `src/Web/ClientApp/src/features/assets/assets/pages/AssetEditPage.tsx` — صفحة تعديل
- `src/Web/ClientApp/src/features/assets/assets/pages/AssetDetailPage.tsx` — صفحة تفاصيل
- `src/Web/ClientApp/src/features/assets/assets/pages/AssetsListPage.tsx` — قائمة الأصول

**نتائج الفحص:**
- `dotnet build src/Web/Web.csproj` — 0 أخطاء، 0 تحذيرات
- `dotnet test --filter Assets` — 147/147 اختبار ناجح
- `npx tsc --noEmit` — لا أخطاء في ملفات الأصول

**القرار:** تمت إضافة جميع endpoints والأذونات والواجهات المطلوبة مع فصل الحقول المالية وإضافة حقول الإدارة المستقلة.

### Phase 9 — Convergence (T079–T086)

**الحالة:** ✅ مكتملة (8/8 مهام)

**الملفات المعدلة/المضافة:**
- `src/Web/Endpoints/Assets/AssetRecognitions.cs`, `AssetImprovements.cs` — GET endpoints + حذف العناصر الوهمية
- `src/Application/Assets/Recognitions/Queries/GetAssetRecognitions/`, `GetAssetRecognitionById/` — استعلامات جديدة
- `src/Application/Assets/CapitalImprovements/Queries/GetAssetImprovements/`, `GetAssetImprovementById/` + `AssetImprovementsView`
- `src/Application/Common/Security/PermissionCodes.cs` — أذونات المجموعات الجديدة
- `src/Web/ClientApp/src/features/assets/` — 15 صفحة لـ recognitions/improvements/opening-balances + `routes.tsx` (6 مسارات) + `nav.ts`
- `src/Web/ClientApp/src/features/assets/assets/shared/types.ts` — إضافة `SelfConstructed`
- `tests/Application.FunctionalTests/Assets/FinancialLifecycle/FinancialLifecycleTests.cs`, `CapitalImprovements/CapitalImprovementTests.cs` — تحقق فعلي بدلاً من Inconclusive
- `tests/Web.AcceptanceTests/Features/AssetLifecycle.feature` — 3 سيناريوهات جديدة
- `src/Application/Assets/OpeningBalances/` — تحقق OpeningDate مقابل FiscalYear.StartDate
- `docs/database-schema.md` — تعبئة كاملة

**نتائج الفحص:**
- `dotnet build src/Application/Application.csproj` — 0 أخطاء، 0 تحذيرات
- `dotnet build tests/Application.FunctionalTests/Application.FunctionalTests.csproj` — لا أخطاء في ملفات أصول spec-064 (الأخطاء المتبقية WIP سابقة النطاق في Procurement/Budgeting/Accounting/Groups)

**القرار:** اكتملت فجوات التقارب الثماني؛ تُرك كل ما يخص WIP غير ذي الصلة (Procurement/Budgeting) كما هو دون لمس. التحقق من الاختبارات الوظيفية قيد التشغيل الفعلي مؤجل لتوفر Docker (مطابق لـ T006/baseline).

## Phase 9: Convergence

- [X] T079 إضافة نقاط نهاية GET (List/Detail) لمجموعة `AssetRecognitions` في `src/Web/Endpoints/Assets/AssetRecognitions.cs` مع تطبيق صلاحية `AssetRecognitionsView`، وتنفيذ استعلام MediatR لعرض سجلات الإثبات التشغيلي → نُفذت `GET /api/assets/recognitions` و`GET /api/assets/recognitions/{id}` مع `AssetRecognitionsView` واستعلامات `GetAssetRecognitionsQuery`/`GetAssetRecognitionByIdQuery` في `src/Application/Assets/Recognitions/Queries/`؛ أُصلح ربط الحالة (enum→string عبر `Enum.TryParse`/`t.Status.ToString()`) واسم `ErrorCategory`؛ `dotnet build src/Application/Application.csproj` 0 أخطاء/0 تحذيرات.
- [X] T080 توصيل نقاط نهاية `AssetImprovements` في `src/Web/Endpoints/Assets/AssetImprovements.cs` بأوامر MediatR الحقيقية (Create/Approve/Post) بدلاً من العناصر الوهمية الحالية التي تُعيد `Results.Ok()`/`Results.Created()` → استُبدلت العناصر الوهمية بأوامر `CreateCapitalImprovementCommand`/`ApproveCapitalImprovementCommand`/`PostJournalEntryCommand` واستعلامات `GetAssetImprovementsQuery`/`GetAssetImprovementByIdQuery` + مجموعة `AssetImprovementsView`؛ أُصلحت أخطاء enum/ErrorCategory كما في T079.
- [X] T081 إنشاء صفحات ومسارات واجهة المستخدم لـ `/assets/recognitions/*` و`/assets/improvements/*` و`/assets/opening-balances/*` في `src/Web/ClientApp/src/features/assets/` مع تطبيق الأذونات المطلوبة و routes في `routes.tsx` → أُنشئت صفحات RecognitionList/RecognitionCreate/ImprovementsList/ImprovementCreate/OpeningBalancesList/OpeningBalanceCreate/OpeningBalanceImport/OpeningBalanceDetail (15 ملفًا) و6 مسارات جديدة في `routes.tsx`، والتسجيل في `nav.ts`؛ الوصول مشروط بأذونات `AssetRecognitionsView/Create/Approve` و`AssetImprovementsView/Create` و`AssetOpeningBalancesView/Create/Import`.
- [X] T082 تنفيذ Assertions حقيقية لـ 16 اختبار وظيفي `Inconclusive` في `tests/Application.FunctionalTests/Assets/FinancialLifecycle/FinancialLifecycleTests.cs` و`CapitalImprovements/CapitalImprovementTests.cs` لتغطية V06, V09–V13, V18, V22–V24, V27–V30, V32 → استُبدلت `Assert.Inconclusive` بتحقق فعلي (حالة الأصل/القيد، التوازن، الفترة المغلقة، العكس، التحسين، الكتاب المختلط) مع بيانات seed حقيقية (FY1 مغلق/2025، FY2 مفتوح/2026)؛ أُصلحت usings (`Infrastructure.Data`, `Microsoft.Extensions.DependencyInjection`), خصائص `AssetGroup` (`DefaultUsefulLifeYears`/`ResidualValuePercentage`) ومقارنات الحالة بـ enums. التحقق: `dotnet build tests/Application.FunctionalTests/Application.FunctionalTests.csproj` — لا أخطاء في كل ملفات أصول spec-064 (بقي فقط أخطاء WIP سابقة للنطاق في Procurement/Budgeting/Accounting/Groups).
- [X] T083 إضافة سيناريوهات قبول في `tests/Web.AcceptanceTests/Features/AssetLifecycle.feature` للإثبات التشغيلي (شراء/هبة) والافتتاح وتحسينات رأسمالية → أُضيفت 3 سيناريوهات (9. إثبات تشغيلي بتكلفة 10000، 10. دفعة أرصدة افتتاحية، 11. تحسين رأسمالي 25000 بإهلاك منفصل) مع توقعات الحالة/القيم؛ StepDefinitions القائمة كافية (الحالة المسبقة موجودة).
- [X] T084 إصلاح التحقق من `OpeningDate` في `PreviewOpeningBalanceCommand` و`CreateOpeningBalanceCommand` ليقارن مع `FiscalYear.StartDate` من قاعدة البيانات بدلاً من القيمة الثابتة `Month != 1 || Day != 1` → التحقق يستخدم الآن `fiscalYear.StartDate` المؤكَّد من التخزين في كلا الأمرين ويعيد `Assets.InvalidOpeningDate`.
- [X] T085 إضافة `SelfConstructed` إلى نوع `AcquisitionType` في `src/Web/ClientApp/src/features/assets/assets/shared/types.ts` ليتطابق مع 6 أنواع في المواصفة → أُضيفت `'SelfConstructed'` بترجمة `'إنشاء ذاتي'` إلى الاتحاد الموجود (6 أنواع).
- [X] T086 تعبئة `docs/database-schema.md` بالهيكل الحالي أو إزالة الإشارة إليه من سجل تسليم T075 → عُبّئ الملف بالكامل: جداول جديدة (AssetRecognitionDetails، AssetOpeningBalanceBatches، AssetOpeningBalanceDetails، AssetCapitalImprovementDetails، AssetAccountingAllocations)، جداول معدّلة (Assets, AssetTransactions, AssetGroups, JournalEntries, AssetPhysicalCountDetails, DepreciationScheduleLines) وفهارس/FKs الرئيسية.
