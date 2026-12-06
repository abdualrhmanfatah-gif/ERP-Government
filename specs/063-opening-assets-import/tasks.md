# Tasks: الأصول الافتتاحية ومجمع الإهلاك المشتق

> **⚠️ SUPERSEDED**: جميع المهام في هذا الملف مستبدلة بمجموعة 064-asset-recognition-separation. لا تنفيذ لأي مهمة هنا. راجع [064/tasks.md](../064-asset-recognition-separation/tasks.md) للمهام النافذة.

**Input**: Design documents from `/specs/063-opening-assets-import/`

**Prerequisites**: [plan.md](plan.md) (required), [spec.md](spec.md) (required), [research.md](research.md), [data-model.md](data-model.md), [contracts/api.md](contracts/api.md), [quickstart.md](quickstart.md)

**Tests**: إلزامية (المبدأ XI — TDD غير قابل للتفاوض). تُكتب اختبارات كل سلوك أولاً وتُشاهد فاشلة قبل التنفيذ، ولا تُضعَّف/تُحذف/تُستثنى للوصول إلى الأخضر.

**Organization**: المهام مجمّعة حسب قصة المستخدم لتمكين التنفيذ والاختبار المستقلين.

**Review fixes incorporated**: نوع الدورة (`RunKind`)، أمر محاسبي داخلي موثوق، وسم السطور بالدفعة، استرداد `Posting` ومنع العكس، قفل الأصول الافتتاحية، بصمة المعاينة، صفوف الملف المحلّلة، قواعد القيم الصفرية، فصل واجهات الإهلاك الدوري.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: يمكن التنفيذ بالتوازي (ملفات مختلفة، بلا اعتماد على مهام غير مكتملة)
- **[Story]**: قصة المستخدم (US1..US4)
- كل مهمة تحمل مسار ملفات دقيقاً

## Path Conventions

مستودع Clean Architecture أحادي: `src/` و`tests/` من الجذر؛ الواجهة داخل `src/Web/ClientApp/src/`.

---

## Phase 1: Setup (Shared Infrastructure)

**Purpose**: تدقيق بوابة DEP-032 وخط أساس نظيف

- [ ] T001 تدقيق اكتمال إزالة الحقول المخزنة (FR-001، D1): تأكد بـ`rg` من عدم وجود `AccumulatedDepreciation`/`CurrentValue`/`IsFullyDepreciated` كحقول مخزّنة أو كتابات في `src/Domain/Assets/Entities/Asset.cs`، `src/Domain/Assets/Entities/AssetDepreciationRun.cs`، `src/Infrastructure/Data/Configurations/Assets/AssetConfiguration.cs`، `src/Application/Assets/Assets/Commands/CreateAsset/CreateAssetCommand.cs`، `src/Application/Assets/Assets/Commands/UpdateAsset/UpdateAssetCommand.cs`، وسجّل الأدلة
- [ ] T002 خط أساس نظيف: شغّل `dotnet build` و`dotnet test tests\Application.UnitTests\Application.UnitTests.csproj` وتأكد من اللون الأخضر قبل أي تعديل

**Checkpoint**: البوابة واضحة والخط الأساسي أخضر

---

## Phase 2: Foundational (Blocking Prerequisites)

**Purpose**: الثوابت والنوع والحدث والصلاحية والرموز والأمر المحاسبي الداخلي وأساس المخطط

**⚠️ CRITICAL**: لا تبدأ أي قصة قبل إكمال هذه المرحلة

- [ ] T003 [P] تعريف ثابت طريقة الرصيد الافتتاحي في `src/Domain/Assets/Constants/DepreciationMethods.cs` (`OpeningBalance`) وفق FR-010 وD14
- [ ] T004 [P] تعريف ثابت كود حساب الأرصدة الافتتاحية في `src/Domain/Assets/Constants/OpeningBalancesAccount.cs` (`EquityAccountCode = "2822"`) وفق D5
- [ ] T005 [P] إضافة `AssetDepreciationRunKind` (`Periodic`/`Opening`) في `src/Domain/Assets/Enums/AssetDepreciationRunKind.cs`، وخاصية `RunKind` في `src/Domain/Assets/Entities/AssetDepreciationRun.cs`، وتعديل الفهارس في `src/Infrastructure/Data/Configurations/Assets/AssetDepreciationRunConfiguration.cs` (`(FY, Period, RunKind)` فريد) و`src/Infrastructure/Data/Configurations/Assets/DepreciationScheduleLineConfiguration.cs` (`(AssetId, Period, RunId)` فريد) وفق FR-013 وD2
- [ ] T006 [P] إضافة حدث النطاق `OpeningAssetsPosted` في `src/Domain/Events/Assets/OpeningAssetsPosted.cs` بالشكل `{ SourceEntityId, PeriodId, OccurredAt }` مع `IHasSourceEntity`
- [ ] T007 [P] إضافة الصلاحية `AssetDepreciationImport = "AssetDepreciation.Import"` في `src/Application/Common/Security/PermissionCodes.cs` وفق D10
- [ ] T008 [P] إضافة رموز الأخطاء في قسم `Assets` داخل `src/Application/Common/Errors/ErrorCodes.cs`: `OpeningBatchNotFound`, `OpeningBatchLocked`, `OpeningBatchEmpty`, `InvalidOpeningBalance`, `DuplicateOpeningBalance`, `DuplicateAssetIdentifier`, `OpeningAssetIdentifierRequired`, `OpeningPeriodInvalid`, `OpeningEquityAccountNotConfigured`, `OpeningPreviewStale`, `OpeningAssetLocked`, `OpeningBatchZeroValue`, `OpeningEntryReversalNotAllowed` وفق D13
- [ ] T009 [P] اختبارات RED للأمر المحاسبي المنظومي في `tests/Application.UnitTests/Accounting/JournalEntries/CreateSystemJournalEntryCommandTests.cs`: بلا مستخدم HTTP، `IsSystemGenerated = true`، وسوم `AssetDepreciationRunId`، رفض الأطراف الصفرية/قيد بلا سطور، وبوابات الفترة/السنة (FR-017، D4)
- [ ] T010 تنفيذ `CreateSystemJournalEntryCommand` في `src/Application/Accounting/Commands/JournalEntries/CreateSystemJournalEntry/CreateSystemJournalEntryCommand.cs`: بلا `[Authorize]`، منظومي، يقبل سطوراً مجمّعة موسومة، ويرفض الصفري/الفارغ (D4)
- [ ] T011 إعادة تأسيس المخطط محلياً بعد T005: `dotnet build` ثم `.\scripts\reset-ef-database.ps1` (محلي/قابل للإتلاف فقط) والتحقق من احتواء `InitialCreate` على `RunKind` والفهارس الجديدة، بلا تحرير يدوي لملفات `src/Infrastructure/Data/Migrations/` وفق D2/AGENTS.md

**Checkpoint**: الأساس جاهز — يمكن بدء القصص

---

## Phase 3: User Story 1 - مجمع إهلاك مشتق من الحقائق المرحّلة (Priority: P1) 🎯 MVP

**Goal**: قيمة المجمع = رصيد أول سطر مرحّل + مجموع المبالغ المرحّلة حتى `asOfDate`، وتُعرض مشتقة في قائمة الأصول وتفاصيلها بلا حقل مخزّن.

**Independent Test**: مثال 100,000 / رصيد افتتاحي 40,000 / إهلاك دوري 2,000 ⇒ 42,000 و58,000؛ مع استبعاد المسودة وعدم جمع اللقطات اللاحقة و`asOf` قبل الافتتاح = 0.

### Tests for User Story 1 (إلزامية — اكتبها أولاً وتأكد من فشلها)

- [ ] T012 [P] [US1] توسيع اختبارات خدمة التقييم (RED) في `tests/Application.UnitTests/Assets/AssetValuationServiceTests.cs`: بذرة أول سطر مرحّل، تجاهل اللقطات اللاحقة، `asOfDate` قبل الافتتاح = 0، استبعاد Draft/Posting (حالات الدورة الفعلية فقط)، المثال القياسي وفق FR-002..FR-005

### Implementation for User Story 1

- [ ] T013 [US1] تنفيذ البذرة الافتتاحية في `src/Application/Common/Services/AssetValuationService.cs`: أول سطر مؤهل مرتب بـ`(DepreciationDate, Id)` + مجموع `Amount`، قراءة مجمّعة بلا استعلام لكل أصل مع الحفاظ على منطق إعادة التقييم/الاضمحلال (FR-002..FR-005، D3)
- [ ] T014 [P] [US1] إضافة العمودين المشتقين إلى قائمة الأصول: `src/Application/Assets/Assets/Common/AssetResponse.cs` و`src/Application/Assets/Assets/Common/MappingExtensions.cs` و`src/Application/Assets/Assets/Queries/GetAssets/GetAssetsQuery.cs` (استدعاء `GetValuesAsync` واحد للصفحة)، وتحديث `tests/Application.UnitTests/Assets/Assets/Queries/GetAssets/GetAssetsQueryTests.cs` وفق FR-023/SC-007
- [ ] T015 [US1] التحقق من مستهلكي التقييم وتثبيت السلوك: `src/Application/Assets/Depreciation/Run/Commands/RunDepreciationCommand.cs`، `src/Application/Assets/Depreciation/Run/Commands/PreviewDepreciationCommand.cs`، `src/Application/Assets/Assets/Queries/GetAssetById/GetAssetByIdQuery.cs`، `src/Application/Assets/AssetTransactions/Disposals/Commands/CreateAssetDisposalCommand.cs`، `src/Application/Assets/AssetTransactions/Disposals/Commands/ApproveAssetDisposalCommand.cs`، وإضافة تأكيد في `tests/Application.UnitTests/Assets/Depreciation/AssetDepreciationRunTests.cs`

**Checkpoint**: US1 قابلة للاختبار وحدها

---

## Phase 4: User Story 2 - إدخال دفعة الأرصدة الافتتاحية يدوياً (Priority: P1)

**Goal**: إنشاء/تعديل/حذف دفعة افتتاحية عبر واجهة عربية مع معاينة خادمية موثّقة ببصمة وإجماليات، وقفل الأصول الافتتاحية أمام المسارات العادية، وفصل واجهات الإهلاك الدوري.

**Independent Test**: حفظ دفعة صحيحة ينتج أصولاً مسودة وسطراً افتتاحياً (`Amount = 0`, `Method = OpeningBalance`) بلا قيد؛ ورفض كل تحققات FR-011/012 وبصمة المعاينة القديمة وقفل الأصل الافتتاحي.

### Tests for User Story 2 (إلزامية — اكتبها أولاً وتأكد من فشلها)

- [ ] T016 [P] [US2] اختبارات تحقق الصف والهوية (RED) في `tests/Application.UnitTests/Assets/OpeningAssets/OpeningAssetItemValidatorTests.cs`: FR-011، إلزام أحد المعرّفات، التطبيع ومنع التكرار داخل الدفعة وفق FR-012/D6
- [ ] T017 [P] [US2] اختبارات المعاينة (RED) في `tests/Application.UnitTests/Assets/OpeningAssets/PreviewOpeningAssetsCommandTests.cs`: الإجماليات، أخطاء الصف/الحقل، القيم المشتقة، `inputHash` وبطلانها عند تغيّر المدخلات وفق FR-014/FR-015/D8
- [ ] T018 [P] [US2] اختبارات أوامر الدفعة (RED) في `tests/Application.UnitTests/Assets/OpeningAssets/OpeningBatchCommandsTests.cs`: إنشاء/تعديل/حذف، قفل بعد القيد، رفض بصمة قديمة، قبول أصل صفري بشرط صفرية رصيده، قواعد الفترة وفق FR-009/FR-012/FR-013/FR-031/FR-035
- [ ] T019 [P] [US2] اختبارات قفل الأصل الافتتاحي (RED) في `tests/Application.UnitTests/Assets/Assets/Commands/UpdateAsset/OpeningAssetLockTests.cs`: رفض `Draft → Active` وتعديل الحقول الجوهرية قبل ترحيل القيد، وسماح الصيانة بعده وفق FR-032/D16

### Implementation for User Story 2

- [ ] T020 [P] [US2] DTOs وأدوات مشتركة في `src/Application/Assets/OpeningAssets/Common/OpeningAssetItem.cs`، `src/Application/Assets/OpeningAssets/Common/OpeningAssetIdentifierNormalizer.cs`، `src/Application/Assets/OpeningAssets/Common/OpeningBatchTotals.cs`، `src/Application/Assets/OpeningAssets/Common/OpeningInputHash.cs` وفق data-model
- [ ] T021 [P] [US2] مُحقّق الصف والرأس في `src/Application/Assets/OpeningAssets/Common/OpeningAssetItemValidator.cs` + تحقق الفترة (`OpeningDate` داخل حدودها) وفق FR-011..FR-013
- [ ] T022 [US2] أمر المعاينة في `src/Application/Assets/OpeningAssets/Commands/PreviewOpeningAssets/PreviewOpeningAssetsCommand.cs` (بلا حفظ؛ `rowErrors` + الإجماليات + القيم المشتقة + `inputHash`) وفق contracts/api.md
- [ ] T023 [US2] أمر الاستيراد في `src/Application/Assets/OpeningAssets/Commands/ImportOpeningAssets/ImportOpeningAssetsCommand.cs`: معاملة واحدة، تسلسل `"Asset"`/`"AssetDepreciationRun"`، `RunKind = Opening`، إعادة استخدام `src/Application/Assets/AssetAttributes/Values/AttributeValueValidator.cs`، وقواعد القيم الصفرية وفق FR-007..FR-010/FR-035/D15
- [ ] T024 [US2] أمر التعديل في `src/Application/Assets/OpeningAssets/Commands/UpdateOpeningAssets/UpdateOpeningAssetsCommand.cs`: مطابقة `assetId`، إضافة/تحديث/حذف ذري، `RowVersion`، بصمة مطابقة، وقفل `Draft && JournalEntryId == null` وفق FR-031/D7
- [ ] T025 [US2] أمر الحذف في `src/Application/Assets/OpeningAssets/Commands/DeleteOpeningBatch/DeleteOpeningBatchCommand.cs` (مسودة فقط قبل القيد) وفق FR-031
- [ ] T026 [US2] حارس قفل الأصول الافتتاحية في `src/Application/Assets/Assets/Commands/UpdateAsset/UpdateAssetCommand.cs` (ورفض الحالة المشابهة في `src/Application/Assets/Assets/Commands/DeactivateAsset/DeactivateAssetCommand.cs` إن انطبق): منع التفعيل/التعديل الجوهري قبل ترحيل القيد برمز `Assets.OpeningAssetLocked` وفق FR-032/D16
- [ ] T027 [P] [US2] استعلامات القائمة والتفاصيل في `src/Application/Assets/OpeningAssets/Queries/GetOpeningBatches/GetOpeningBatchesQuery.cs` و`src/Application/Assets/OpeningAssets/Queries/GetOpeningBatchById/GetOpeningBatchByIdQuery.cs` (فلترة `RunKind = Opening`، الإجماليات من السطور، وحالة القيد) وفق FR-026/FR-027
- [ ] T028 [US2] نقاط النهاية في `src/Web/Endpoints/Assets/OpeningAssets.cs` مع `RoutePrefix = "/api/AssetDepreciation/Opening"` و`RequireAuthorization(PermissionCodes.AssetDepreciationImport)` (preview/create/update/delete/list/detail + أخطاء البصمة/الصفري) وفق contracts/api.md
- [ ] T029 [US2] اختبارات وظيفية (Docker) في `tests/Application.FunctionalTests/Assets/OpeningAssets/OpeningBatchCommandTests.cs`: إنشاء/تعديل/حذف، تكرار مطبَّع، بصمة قديمة، قفل الأصل قبل القيد، وفصل القوائم عن الإهلاك الدوري وفق FR-011..FR-014/FR-032
- [ ] T030 [P] [US2] خطافات React Query في `src/Web/ClientApp/src/features/assets/opening-assets/hooks/useOpeningAssets.ts` (قائمة/تفاصيل/معاينة/طفرات + حفظ `inputHash` وإبطال الاستعلامات)
- [ ] T031 [US2] صفحة القائمة في `src/Web/ClientApp/src/features/assets/opening-assets/pages/OpeningBatchesPage.tsx` (الأعمدة والفلاتر و`StatusBadge` عربي) وفق FR-026
- [ ] T032 [US2] صفحة الإدخال/التعديل في `src/Web/ClientApp/src/features/assets/opening-assets/pages/OpeningImportPage.tsx` ومكوّناتها في `.../shared/` (رأس، شبكة/محرر صف، شريط إجماليات، أخطاء صف/حقل، تعطيل الحفظ حتى بصمة مطابقة، إضافة/حذف) وفق FR-014/FR-015/FR-027
- [ ] T033 [US2] فصل واجهات الإهلاك الدوري وتوحيد المصطلح: فلترة `RunKind = Periodic` في `src/Application/Assets/Depreciation/Queries/GetDepreciationRuns/GetDepreciationRunsQuery.cs`، وعرض السطر الافتتاحي «رصيد افتتاحي» وتوحيد «مجمع الإهلاك» في `src/Web/ClientApp/src/features/assets/asset-depreciation/pages/` و`src/Web/ClientApp/src/features/assets/assets/components/AssetDepreciationTable.tsx` وفق FR-026/FR-028
- [ ] T034 [US2] تسجيل المسارات والتنقل والصلاحية: `src/Web/ClientApp/src/app/routes.tsx`، `src/Web/ClientApp/src/layouts/navigation.ts`، `src/Web/ClientApp/src/shared/constants/permissions.ts` وفق FR-025
- [ ] T035 [US2] إعادة توليد العقد والعميل (`dotnet build src/Web/Web.csproj -p:OpenApiGenerateDocumentsOnBuild=true` ثم `npm run generate-api`) والتزام `src/web-api-client.ts` + `npm run lint`/`design:check`/`design:typography` من `src/Web/ClientApp`

**Checkpoint**: US2 قابلة للاختبار وحدها

---

## Phase 5: User Story 3 - القيد الافتتاحي والترحيل والتفعيل (Priority: P1)

**Goal**: إنشاء مسودة قيد افتتاحي عبر outbox والأمر المنظومي، مع استرداد صريح، ثم دورة الإرسال/الموافقة/الترحيل، وبعد الترحيل: الدفعة `Posted` والأصول `Active`، ومنع عكس قيد الافتتاح.

**Independent Test**: ترحيل دفعة ينتج قيداً متوازناً بمبالغها بلا مصروف إهلاك، وتنتهي `Posted` والأصول `Active`؛ إعادة الطلب لا تكرر القيد، والقيد الملغى يعيد الدفعة `Draft`، والعكس مرفوض.

### Tests for User Story 3 (إلزامية — اكتبها أولاً وتأكد من فشلها)

- [ ] T036 [P] [US3] اختبارات أمر إنشاء القيد والاسترداد (RED) في `tests/Application.UnitTests/Assets/OpeningAssets/CreateOpeningJournalEntryCommandTests.cs`: القيود، `Posting`، الحدث، وإعادة الطلب على `Posting` (بلا قيد/قيد ملغى/قيد قائم) وفق FR-017/FR-033/D17
- [ ] T037 [P] [US3] اختبارات معالج الحدث (RED) في `tests/Application.UnitTests/Assets/OpeningAssets/OpeningAssetsPostedHandlerTests.cs`: مسودة قيد منظومية، تجميع `(AccountId, CurrencyId)`، وسم `AssetDepreciationRunId`، إسقاط الصفري، idempotency وفق FR-017/FR-035/D4
- [ ] T038 [P] [US3] اختبارات الإنهاء (RED) في `tests/Application.UnitTests/Assets/OpeningAssets/JournalEntryPostedHandlerTests.cs`: كشف `RunKind = Opening`، تفعيل `Draft → Active` و`ActivationDate = OpeningDate`، وبقاء سلوك الدورية وفق FR-021
- [ ] T039 [P] [US3] اختبارات منع العكس (RED) في `tests/Application.UnitTests/Accounting/JournalEntries/ReverseJournalEntryOpeningTests.cs`: رفض عكس قيد مرتبط بدفعة برمز مستقر وفق FR-034/D17
- [ ] T040 [P] [US3] اختبار رفض الدفعات الافتتاحية في الدوري (RED) في `tests/Application.UnitTests/Assets/Depreciation/PostDepreciationCommandTests.cs` وفق FR-022

### Implementation for User Story 3

- [ ] T041 [US3] أمر إنشاء القيد في `src/Application/Assets/OpeningAssets/Commands/CreateOpeningJournalEntry/CreateOpeningJournalEntryCommand.cs`: تحقق كامل، حلّ الحسابات (المجموعة + 2822)، وجود طرف غير صفري، `Posting` + الحدث، واسترداد `Posting` (قيد ملغى → `Draft`) وفق FR-016..FR-018/FR-033/FR-035
- [ ] T042 [US3] معالج outbox في `src/Application/Accounting/Integration/Assets/OpeningAssetsPostedHandler.cs`: بناء المسودة عبر `CreateSystemJournalEntryCommand` بتجميع `(AccountId, CurrencyId)`، وسم `AssetDepreciationRunId`، إسقاط الصفري، حلّ السعر عند `OpeningDate`، وidempotency وفق FR-017..FR-019/D4
- [ ] T043 [US3] تمديد الإنهاء في `src/Application/Accounting/Integration/Assets/JournalEntryPostedHandler.cs`: كشف `RunKind = Opening`، تفعيل الأصول و`ActivationDate = OpeningDate`، دون المساس بمسار الدورية وفق FR-021
- [ ] T044 [US3] حارس منع العكس في `src/Application/Accounting/Commands/JournalEntries/ReverseJournalEntry/ReverseJournalEntryCommand.cs` برمز `Assets.OpeningEntryReversalNotAllowed` وفق FR-034/D17
- [ ] T045 [US3] رفض الدفعات الافتتاحية في `src/Application/Assets/Depreciation/Post/Commands/PostDepreciationCommand.cs` (وفق `RunKind`/وسم الطريقة) برمز مستقر وفق FR-022
- [ ] T046 [US3] نقطة نهاية إنشاء القيد `POST /{id}/create-entry` في `src/Web/Endpoints/Assets/OpeningAssets.cs` وفق contracts/api.md (نفس ملف T028 — تسلسل إلزامي)
- [ ] T047 [US3] صفحة التفاصيل في `src/Web/ClientApp/src/features/assets/opening-assets/pages/OpeningBatchDetailPage.tsx`: الحالة/الفترة/الإجماليات/الأسطر/حالة القيد (مسودة/مُرسل/معتمد/مُرحَّل/ملغى)، إجراء الإنشاء للمسودة، وإجراء الاسترداد عند الملغى، وروابط لمعاينة القيد وبطاقة الأصل وفق FR-027/FR-033
- [ ] T048 [US3] اختبارات وظيفية شاملة (Docker) في `tests/Application.FunctionalTests/Assets/OpeningAssets/OpeningAssetsPostingTests.cs`: استيراد ← قيد ← إرسال/موافقة/ترحيل ← `Posted` + `Active`؛ استرداد قيد ملغى؛ منع العكس؛ منع التفعيل قبل الترحيل؛ بوابات (فترة مقفلة/حساب/توازن)؛ idempotent؛ عملة؛ أول إهلاك دوري من البذرة وفق SC-002/SC-003/SC-006
- [ ] T049 [US3] رحلة القبول (Reqnroll + Playwright) في `tests/Web.AcceptanceTests/Features/OpeningAssets.feature` و`tests/Web.AcceptanceTests/StepDefinitions/OpeningAssetsStepDefinitions.cs` وفق SC-001/SC-002/SC-004
- [ ] T050 [US3] إعادة توليد العقد والعميل والتزام `src/web-api-client.ts` + `npm run lint` من `src/Web/ClientApp`

**Checkpoint**: P1 مكتمل — الدورة الكاملة مع الاسترداد والحمايات

---

## Phase 6: User Story 4 - استيراد الأصول الافتتاحية من ملف (Priority: P2)

**Goal**: رفع Excel/CSV بنموذج تنزيل، بمعاينة تعيد الصفوف المحلّلة والأخطاء والإجماليات قبل الحفظ، ثم حفظ دفعة واحدة.

**Independent Test**: ملف صحيح بـ100 سطر يُحفظ دفعة واحدة؛ وملف بأخطاء يبيّن كل الأخطاء ويعيد الصفوف المحلّلة للتصحيح دون إعادة إدخال الصفوف الصحيحة.

### Tests for User Story 4 (إلزامية — اكتبها أولاً وتأكد من فشلها)

- [ ] T051 [P] [US4] اختبارات المحلل (RED) في `tests/Infrastructure.IntegrationTests/Assets/OpeningAssetsFileServiceTests.cs`: قراءة xlsx/csv، ترويسة/عمود/قيمة غير صحيحة، `parsedItems` و`templateVersion`، وتوليد القالب وفق FR-030/SC-005

### Implementation for User Story 4

- [ ] T052 [P] [US4] واجهة الخدمة في `src/Application/Assets/OpeningAssets/Common/IOpeningAssetsFileService.cs` (قراءة/قالب + `parsedItems` + أخطاء الصفوف) وفق D9
- [ ] T053 [US4] التنفيذ في `src/Infrastructure/Services/OpeningAssetsFileService.cs` باستخدام ClosedXML الموجود (بلا حزم جديدة) وتسجيله في `src/Infrastructure/DependencyInjection.cs` وفق D9
- [ ] T054 [US4] نقاط النهاية `POST /import/file/preview` و`GET /import/template` في `src/Web/Endpoints/Assets/OpeningAssets.cs` (multipart بنمط `src/Web/Endpoints/Documents/Documents.cs`، ونفس ملف T046 — تسلسل إلزامي) وفق contracts/api.md
- [ ] T055 [US4] اختبار وظيفي (Docker) في `tests/Application.FunctionalTests/Assets/OpeningAssets/OpeningAssetsFileImportTests.cs`: معاينة ملف (بلا حفظ) ثم حفظ بنفس أمر الاستيراد مع بصمة مطابقة
- [ ] T056 [P] [US4] واجهة الرفع/القالب في `src/Web/ClientApp/src/features/assets/opening-assets/` (دمج الرفع في `OpeningImportPage.tsx` أو `components/OpeningFileImport.tsx`، وعرض `parsedItems` وتصحيحها) وفق FR-030
- [ ] T057 [US4] إعادة توليد العميل والتزام `src/web-api-client.ts` + `npm run lint`/`design:check` من `src/Web/ClientApp`

**Checkpoint**: P2 يعمل دون كسر القصص السابقة

---

## Phase 7: Polish & Cross-Cutting Concerns

**Purpose**: تحققات نهائية عابرة للقصص

- [ ] T058 [P] تأكيد أساس المخطط: `InitialCreate` يحوي `RunKind` والفهارس الجديدة، و`git status` لا يظهر تحريراً يدوياً في `src/Infrastructure/Data/Migrations/`، ولا انحرافاً غير مقصود في `src/Infrastructure/Data/Migrations/ApplicationDbContextModelSnapshot.cs`
- [ ] T059 تشغيل سيناريوهات [quickstart.md](quickstart.md) (المثال القياسي، الدفعة الكاملة، الرفض، العملات، الملف، الاسترداد، منع العكس) وتوثيق النتائج
- [ ] T060 [P] فحص أداء: `src/Application/Assets/Assets/Queries/GetAssets/GetAssetsQuery.cs` يستدعي التقييم مرة واحدة للصفحة، و`src/Application/Assets/OpeningAssets/Queries/GetOpeningBatches/GetOpeningBatchesQuery.cs` يحسب الإجماليات باستعلام مجمّع (بلا N+1) وفق SC-007
- [ ] T061 [P] تحقق تتبّع DEP-032: كل تعديلات القرار (نوع الدورة، نطاق الملف P2، الأمر المنظومي، الاسترداد ومنع العكس، قفل الأصول) ممثّلة في الكود والاختبارات وفي `docs/decision-records/DEP-032-remove-computed-depreciation-fields.md`
- [ ] T062 البوابات النهائية: `dotnet build`، `dotnet test tests\Application.UnitTests`، `dotnet test tests\Application.FunctionalTests`، `dotnet test tests\Web.AcceptanceTests`، و`npm run lint`/`design:check`، ثم علّم مهام `tasks.md` المكتملة

---

## Dependencies & Execution Order

### Phase Dependencies

- **Setup (Phase 1)**: بلا اعتماد — يبدأ فوراً
- **Foundational (Phase 2)**: يعتمد على Setup — يحجب كل القصص (ويشمل تغيير المخطط والأمر المنظومي)
- **User Stories (Phase 3+)**: تعتمد على Foundational
  - US1 مستقلة تماماً
  - US2 مستقلة عن US1 (تُضاف أعمدة القائمة في T014 فقط)
  - US3 تعتمد وظيفياً على US2 للاختبار الشامل (T048)، وكودها في ملفات مختلفة
  - US4 تعتمد على US2 (تعيد استخدام أمر الاستيراد والمعاينة)
- **Polish**: يعتمد على القصص المرغوبة

### User Story Dependencies

- **US1 (P1)**: بلا اعتماد
- **US2 (P1)**: بلا اعتماد على US1
- **US3 (P1)**: تحتاج US2 وظيفياً للاختبار الشامل، والكود مستقل
- **US4 (P2)**: تحتاج US2

### Within Each User Story

- الاختبارات تُكتب وتُشاهد فاشلة قبل التنفيذ (المبدأ XI)
- DTOs/التحقق قبل الأوامر؛ الأوامر قبل الاستعلامات/النقاط؛ النقاط قبل توليد العميل
- `src/Web/Endpoints/Assets/OpeningAssets.cs`: T028 → T046 → T054 (تسلسل إلزامي)
- `src/Application/Assets/Assets/Commands/UpdateAsset/UpdateAssetCommand.cs`: T026 بعد T019 (اختبارات أولاً)

### Parallel Opportunities

- Phase 2: T003–T010 كلها [P] (T011 بعد T005)
- US1: T012 وT014 [P]
- US2: T016–T019 [P] للاختبارات، ثم T020/T021 [P]، ثم T027/T030 [P]
- US3: T036–T040 [P] للاختبارات، ثم T041–T045 بملفات مختلفة بعد التأسيس
- US4: T051/T052 [P]
- Polish: T058/T060/T061 [P]

---

## Parallel Example: User Story 2

```text
# اختبارات RED معاً:
T016 OpeningAssetItemValidatorTests.cs
T017 PreviewOpeningAssetsCommandTests.cs
T018 OpeningBatchCommandsTests.cs
T019 OpeningAssetLockTests.cs

# أدوات مشتركة معاً:
T020 OpeningAssets/Common (DTOs + Normalizer + Totals + InputHash)
T021 OpeningAssetItemValidator.cs

# بعد الأوامر:
T027 Queries + T030 Frontend hooks (ملفات مختلفة)
```

---

## Implementation Strategy

### MVP First (User Story 1 Only)

1. Phase 1 + Phase 2 (إلزامية — تشمل المخطط والأمر المنظومي)
2. Phase 3 (US1) — صحة الحساب المشتق
3. توقف وتحقق: `dotnet test tests\Application.UnitTests`
4. العرض/الدمج إن كان الحساب وحده ذا قيمة

### Incremental Delivery

1. الأساس ← US1 (MVP للصحة) ← US2 (إدخال + حمايات) ← US3 (قيد/ترحيل/استرداد/منع عكس = إصدار P1 كامل) ← US4 (P2 ملفات)
2. كل قصة تُختبر مستقلة قبل الانتقال
3. لا تُدمج قصة قبل خضرة اختباراتها وعدم كسر سابقاتها

### Parallel Team Strategy

1. الفريق ينهي Setup + Foundational
2. بعدها: مطور A للـUS1، مطور B للـUS2، مطور C للـUS3 (بتنسيق `OpeningAssets.cs`)، ثم US4

---

## Notes

- [P] = ملفات مختلفة بلا اعتماد على مهام غير مكتملة
- تسميات [US#] للربط بالمواصفة
- لا تُضعَّف/تُحذف/تُستثنى اختبارات للوصول إلى الأخضر (المبدأ XI)
- لا تحرير يدوي لـ`web-api-client.ts` ولا ملفات `Migrations`/`Designer`/`ModelSnapshot`
- إعادة تأسيس المخطط (T011) محلية فقط وقابلة للإتلاف وفق DEP-032
- بعد كل نقطة توقف: تحقق مستقل، ثم أكمل
