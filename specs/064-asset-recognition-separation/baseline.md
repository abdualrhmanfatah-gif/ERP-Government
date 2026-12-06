# P0 Baseline — حالة المستودع ونقطة المقارنة قبل التنفيذ (T001)

**التاريخ:** 2026-09-20 · **الفرع:** `064-asset-recognition-separation` · **HEAD:** `9d7b6a3 chore: upload current workspace state`

هذا الملف دليل P0 فقط: يوثّق حالة `git status` قبل أي تعديل، ملكية التغييرات القائمة، وقائمة القراءات/الكتابات المالية القديمة كنقطة مقارنة. **لا يُلغى أو يُغيَّر أي تغيير مستخدم، ولا يُنفَّذ stash/checkout/reset.**

## 1. لقطة `git status` (29 مدخلًا قبل تنفيذ هذه الحزمة)

| المجموعة | المدخلات | المالك/التفسير |
|---|---|---|
| قرارات ومهاجرات 063/DEP-032 (مستخدم) | `M docs/decision-records/DEP-032-*.md`، `D docs/decision-records/DEP-033-*.md`، `D src/Domain/Assets/Constants/DepreciationMethods.cs`، `D src/Domain/Assets/Enums/AssetDepreciationRunKind.cs`، `D src/Domain/Events/Assets/OpeningAssetsPosted.cs`، `D src/Domain/FinancialSettings/Entities/AssetOpeningSettings.cs`، `M src/Domain/Assets/Entities/AssetDepreciationRun.cs`، `M src/Infrastructure/Data/Configurations/Assets/{AssetDepreciationRun,DepreciationScheduleLine}Configuration.cs`، `M src/Application/Common/{Errors/ErrorCodes,Security/PermissionCodes}.cs` | تعديلات مستخدم سابقة (تفكيك تخزين الافتتاح القديم). **لا تُلغى ولا تُعاد.** |
| مواصفات 063 | `D specs/063-opening-assets-import/*` (staged) + `?? specs/063-opening-assets-import/` (نسخة عمل) | مستخدم — T002 يوثّق الاستبدال فقط. |
| المهاجرات | `D 20260920010258_InitialCreate.*` (عمل)، `?? 20260920151836_InitialCreate.*` (جديد) | إعادة تأسيس baseline محلية سابقة. لا تحرير يدوي. |
| Seeds | `M src/Infrastructure/Data/Seeds/{Account,BankAccount,JournalEntry}SeedData.cs` | مستخدم. |
| غير متتبع | `?? src.zip` (أرشيف عمل، خارج نطاق الميزة)، `?? specs/064-...` (هذه الحزمة) | لا يُلمس `src.zip`. |
| أُضيف في هذه الجلسة | `?? .dockerignore` | متطلب تحقق إعداد المشروع في `/speckit.implement`. |

**الخلاصة:** تعديلات 063/DEP-032 والمهاجرات مملوكة للمستخدم وتُعامل كأساس انتقالي؛ حذف الأنواع القديمة متسق مصدريًا — `rg` لم يجد أي مرجع متبقٍ إلى `AssetDepreciationRunKind|OpeningAssetsPosted|AssetOpeningSettings|DepreciationMethods` في `src` أو `tests`.

## 2. جرد القراءات/الكتابات المالية القديمة (نقطة مقارنة)

الأمر المرجعي (يُعاد تشغيله بعد التنفيذ ويجب أن تنخفض النتائج):

```powershell
rg -n "OriginalValue|AcquisitionCost|PurchaseDate|AcquisitionType|LastDepreciationDate|IsActive" `
  src/Application/Assets src/Domain/Assets src/Web/Endpoints/Assets `
  src/Infrastructure/Data/Configurations/Assets `
  src/Application/Common/Services/AssetValuationService.cs `
  src/Application/Accounting/Integration/Assets --glob "*.cs"
```

النتيجة الحالية: **30 ملفًا** — أبرز نقاط التحويل:

| الملف | الدور الحالي | الهدف |
|---|---|---|
| `src/Domain/Assets/Entities/Asset.cs` | يحمل `OriginalValue/AcquisitionCost/PurchaseDate/AcquisitionType/LastDepreciationDate/IsActive` | إزالتها بعد نقل المستهلكين (T072) |
| `src/Application/Assets/Assets/Commands/{Create,Update}Asset` | كتابة مالية في البطاقة | بيانات البطاقة فقط (T029) |
| `src/Application/Assets/Assets/Common/{AssetResponse,MappingExtensions}.cs` | عرض القيم من البطاقة | من التقييم/المصدر (T035) |
| `src/Application/Common/Services/AssetValuationService.cs` | يبدأ من `OriginalValue` | أساس حسب المصدر (T045) |
| `src/Domain/Assets/Services/{DepreciationCalculator,DepreciationEligibilityFilter}.cs` | قراءة البطاقة و`IsActive` | مدخل قيمة صريح (T047) |
| `src/Application/Assets/Depreciation/{Run,Post}` | قراءات البطاقة | مدخل Application (T047–T049) |
| `src/Application/Accounting/Integration/Assets/*` | كتابة قيود مباشرة | بوابة المحاسبة (T025/T027/T053) |
| `src/Web/Endpoints/Assets/Assets.cs` | عقد قديم | عقود جديدة (T061) |
| `src/Infrastructure/Data/Configurations/Assets/AssetConfiguration.cs` | أعمدة قديمة | إزالتها (T072) |

## 3. حالة البناء والبيئة عند T006 (نتيجة التحقق)

- SDK: `10.0.400` ✓ · Node `24.14.0` ✓ · npm `11.9.0` ✓ · `dotnet-ef 10.0.5` ✓
- Docker: **غير متاح** (الخادم غير مشغّل) → اختبارات Infrastructure/Functional/Acceptance مؤجلة حتى تشغيله.
- مشاريع `src` (Domain/Application/Infrastructure/Web/AppHost) تُبنى بنجاح، وكذلك `Web.AcceptanceTests` و`Domain.UnitTests` و`Application.UnitTests`.
- **أُصلح في هذه الجلسة (بموافقة المستخدم، خارج نطاق 064 لكنه مانع بناء):**
  1. `tests/TestAppHost/TestAppHost.csproj` — أُضيفت `Aspire.Hosting.SqlServer` (13.2.0 من `Directory.Packages.props`).
  2. `tests/Infrastructure.IntegrationTests/OutboxRecoveryTests.cs` — أُزيل: ملف يتيم (xUnit في مشروع NUnit، بلا مراجع مشاريع، يستدعي `CustomWebApplicationFactory` غير الموجودة، ويستدعي `ClaimMessageAsync`/`RecoverStalledMessagesAsync` وهما `private` حاليًا). تغطية بديلة مسجلة في T026.
- **مانع قائم مسبقًا لم يُصلح (خارج نطاق 064):** `tests/Application.FunctionalTests` به **172 خطأ بناء** في HEAD عبر Budgeting/Procurement/Accounting/Assets (أنواع محذوفة مثل `BudgetTransactionLineRequest`). التفعيل الوظيفي/التحقق من V01–V37 عبره **مؤجل** حتى إصلاح المجموعة.
- `tests/Application.UnitTests`: **451/452** — الفشل الوحيد سابق وخارج النطاق: `Handle_FiscalPeriodCapsAsOfDateToPeriodEnd` (NullReference في `Accounting/TestAsyncQueryProvider.cs`).
- `tests/Domain.UnitTests`: **18/18** خضراء (بعد اختبارات T007).
