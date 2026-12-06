# Data Model: الأصول الافتتاحية ومجمع الإهلاك المشتق (063-opening-assets-import)

> **⚠️ SUPERSEDED**: هذا الملف مستبدل بمجموعة 064-asset-recognition-separation. لا تنفيذ لأي بند هنا. راجع [064/data-model.md](../064-asset-recognition-separation/data-model.md) للنموذج النافذ.

**Source**: [spec.md](spec.md) · [research.md](research.md) (D2–D7, D13, D14) · DEP-032

**لا كيانات جديدة ولا جداول جديدة.** تُعاد استخدام الكيانات القائمة (بما فيها المخطط الحالي) مع ثوابت وحدث ورموز أخطاء وصلاحية جديدة.

## Reused Entities

### `Asset` (`Assets`) — بلا تغيير مخطط

| Field | Type | ملاحظات هذه الميزة |
|-------|------|---------------------|
| `Code` | string(50), unique | مولّد خادمياً من تسلسل `"Asset"` — لا يُدخل من الاستيراد (D14) |
| `Name`, `AssetGroupId`, `LocationId?`, `EmployeeId?` | — | بيانات أساسية من صف الاستيراد |
| `AssetTag` / `Barcode` / `SerialNumber` | string(100)? | **واحد على الأقل إلزامي للافتتاحي**؛ تُقارن مطبَّعةً لمنع التكرار (D6) |
| `CurrencyId`, `ExchangeRateId?` | — | تُستخدم في سطور القيد وحلّ السعر وقت الترحيل (D5/D3) |
| `OriginalValue` | decimal(23,2) | أساس التحقق `OpeningAccumulatedDepreciation ≤ OriginalValue − ResidualValue` |
| `AcquisitionCost?`, `PurchaseDate?`, `DepreciationStartDate?` | — | تُقبل من صف الاستيراد |
| `UsefulLifeYears?` | — | يُقبل؛ وإلا يرث افتراضي المجموعة |
| `ActivationDate?` | date | تُضبط = `OpeningDate` عند التفعيل بعد ترحيل القيد (D4) |
| `LastDepreciationDate?` | date | **لا تُضبط بالافتتاح** (ليست إهلاكاً)؛ تبقى للإهلاك الدوري |
| `Status` | string(50) | `Draft` عند الاستيراد → `Active` عند الإنهاء |
| `IsActive`, `RowVersion` | — | قيود قائمة |

### `AssetDepreciationRun` (`AssetDepreciationRuns`) — رأس دفعة الافتتاح

| Field | Type | ملاحظات |
|-------|------|---------|
| `RunNumber` | string(30), unique | تسلسل `"AssetDepreciationRun"` |
| `RunKind` | `AssetDepreciationRunKind` (`Periodic = 0`, `Opening = 1`) | **جديد**: يُميّز دفعة الافتتاح ويقود الفهارس والحراسة والإنهاء |
| `FiscalYearId`, `FiscalPeriodId` | int | الفترة المختارة؛ فريد مركّب مع النوع (D2) |
| `DepreciationDate` | date | = `OpeningDate` (داخل حدود الفترة — تحقق خادمي) |
| `Status` | `AssetDepreciationRunStatus` | `Draft → Posting → Posted` (D4) |
| `JournalEntryId?` | int?, unique-filtered | يُربط عند إنشاء مسودة القيد؛ مرساة idempotency |
| `Notes?`, `PostedAt?`, `PostedBy?`, `RowVersion` | — | قائمة |
| `MissedPeriodsPolicy?` | string? | لا يُستخدم للافتتاح |

**التمييز عن الدورية**: `RunKind = Opening` على رأس الدفعة، و`Method = OpeningBalance` على سطورها؛ ويُقيد التفرد بـ`(FiscalYearId, FiscalPeriodId, RunKind)` للدورة وبـ`(AssetId, FiscalPeriodId, DepreciationRunId)` للسطر، فيمكن أن تتشارك الدفعة والفترة نفسها مع الإهلاك الدوري (D2).

### `DepreciationScheduleLine` (`DepreciationScheduleLines`) — السطر الافتتاحي

| Field | Type | قيمة الافتتاح |
|-------|------|----------------|
| `DepreciationRunId`, `AssetId` | int | روابط قائمة؛ فريد `(AssetId, FiscalPeriodId, DepreciationRunId)` يمنع ازدواج السطر داخل الدورة نفسها مع السماح بسطر افتتاحي وسطر دوري في الفترة ذاتها |
| `FiscalYearId`, `FiscalPeriodId` | int | من رأس الدفعة |
| `DepreciationDate` | date | `OpeningDate` |
| `Method` | string(50) | `DepreciationMethods.OpeningBalance` (ثابت واحد — D14) |
| `OpeningAccumulatedDepreciation` | decimal(23,6) | الرصيد التاريخي المستورد — **حقيقة مخزّنة لا تُعاد حسابها** |
| `Amount` | decimal(23,6) | `0` دائماً في الافتتاحي؛ دورة الإهلاك الدوري تشترط `Sum(Amount) > 0` وترفض الدفعات الافتتاحية (FR-022) |
| `RowVersion` | — | قائم |

### `JournalEntry` / `JournalEntryLine` — القيد الافتتاحي

- يُنشأ **مسودة** عبر الأمر المحاسبي الداخلي الموثوق `CreateSystemJournalEntryCommand` (D4): `EntryType = Opening` (`MoveEntryType.Opening = 4`)، `IsSystemGenerated = true`، `Ref = RunNumber`، السرد عربي، رقم من تسلسل `"JournalEntry"`.
- السطور **مجمّعة بـ`(AccountId, CurrencyId)`** وموسومة بـ`AssetDepreciationRunId` (كل سطر يحمل معرّف الدفعة، فيبقى التتبع كاملاً على مستوى الدفعة)، مع `DepreciationScheduleLineId` اختياري حين يقابل السطر المجمّع سطر جدول واحداً. تُسقَط الأطراف الصفرية بعد التجميع (D15)، ويُرفض إنشاء القيد إن لم يتبقَّ طرف غير صفري. كشف الإنهاء في `JournalEntryPostedHandler` يتم عبر `RunKind = Opening` لا عبر استنتاج الطريقة.
- `CurrencyId = asset.CurrencyId`، و`ExchangeRate` يُحلّ عند `OpeningDate` عبر `IExchangeRateResolver` ويُثبت على السطر؛ التوازن النهائي بالعملة الأساس وقت الترحيل عبر `ICurrencyConversionService` (`PostJournalEntryCommand.cs:88-119`).

### `Account` — حساب الأرصدة الافتتاحية

- يُحلّ بـ`Code == "2822"` (فريد — `AccountConfiguration.cs:32`) مع `IsActive && IsPostable`؛ `NormalBalance = Credit` (بذرة `AccountSeedData.cs:125`).
- لا يُنشأ كيان إعدادات جديد (قرار المستخدم).

## New Domain Constant & Event (بلا مخطط)

| Element | Location | Shape |
|---------|----------|-------|
| `DepreciationMethods.OpeningBalance` | `src/Domain/Assets/Constants/DepreciationMethods.cs` | `const string OpeningBalance = nameof(OpeningBalance)` |
| `OpeningBalancesAccount.EquityAccountCode` | `src/Domain/...Constants` (Accounting/Assets) | `const string = "2822"` |
| `OpeningAssetsPosted` | `src/Domain/Events/Assets/OpeningAssetsPosted.cs` | `{ SourceEntityId (run id), PeriodId, OccurredAt }`, `IHasSourceEntity` |

## State Transitions

```text
AssetDepreciationRun: Draft ──(CreateOpeningJournalEntry)──▶ Posting ──(JournalEntryPosted)──▶ Posted
AssetDepreciationRun: Posting ──(قيد ملغى / إعادة طلب idempotent)──▶ Draft (استرداد، D17)
Asset:               Draft ──(same JournalEntryPosted finalizer)─────────────────────────────▶ Active
JournalEntry:        Draft ──Submit──▶ Submitted ──Approve──▶ Approved ──Post──▶ Posted
```

- التعديل/الحذف مسموح فقط في `Draft` **وبشرط `JournalEntryId == null`** (FR-031).
- `Posting` حالة عبور مع استرداد صريح (D17): إعادة الطلب idempotent، والقيد الملغى يعيد الدفعة إلى `Draft`؛ ولا تبقى دفعة عالقة.
- عكس قيد افتتاحي مرتبط بدفعة **مرفوض** في هذا الإصدار (`Assets.OpeningEntryReversalNotAllowed`)؛ التصحيحات بقيد تسوية يدوي (D17).

## Validation Rules (خادم أولاً — FR-011/012/014)

| Rule | Message target |
|------|----------------|
| `OpeningAccumulatedDepreciation ≥ 0` | الصف + الحقل |
| `OpeningAccumulatedDepreciation ≤ OriginalValue − ResidualValue` (المتبقية من نسبة المجموعة) | الصف + الحقل |
| `OpeningDate ≥ DepreciationStartDate` | الصف + الحقل |
| `NetBookValue = OriginalValue − OpeningAccumulatedDepreciation ≥ ResidualValue` | الصف + الحقل |
| واحد على الأقل من الوسم/الباركود/الرقم التسلسلي | الصف + الحقل |
| لا تكرار مطبَّع داخل الدفعة ومع الأصول القائمة | الصف + الحقل |
| الصفوف غير فارغة؛ الخصائص الإلزامية للمجموعة مكتملة | الصف/الدفعة |
| الفترة تنتمي للسنة و`OpeningDate` داخل حدودها | الرأس |
| بصمة المعاينة (`inputHash`) موجودة ومطابقة للمدخلات عند الحفظ/التحديث | الرأس (`Assets.OpeningPreviewStale`) |
| القيمة الأصلية صفر تستلزم رصيداً افتتاحياً صفراً؛ وتُسقَط الأطراف الصفرية ويُرفض قيد بلا طرف غير صفري | الدفعة (`Assets.OpeningBatchZeroValue`) |
| لا تفعيل/تعديل جوهري لأصل افتتاحي قبل ترحيل قيده من المسارات العادية | الأصل (`Assets.OpeningAssetLocked`) |
| الحسابات الثلاثة موجودة وقابلة للترحيل عند إنشاء/ترحيل القيد | الرأس/رمز مستقر |

## Invariants

1. السطر الافتتاحي هو أول سطر مرحّل للأصل دائماً (الأصول مسودة حتى الترحيل؛ الأهلية تشترط `Active`).
2. `OpeningAccumulatedDepreciation` للسطور اللاحقة لقطات تفسيرية لا تُجمع (القاعدة في خدمة التقييم فقط).
3. كل مبالغ الدفعة الافتتاحية `Amount = 0`؛ ولا تدخل مسار الإهلاك الدوري.
4. دفعة افتتاح واحدة لكل `(سنة، فترة)` بحسب النوع، ويمكن لدورة إهلاك دورية مشاركة الفترة نفسها؛ ويظل سطر واحد لكل أصل في الدورة الواحدة.
5. كل قيد افتتاحي متوازن بالعملة الأساس عند الترحيل، ومنظومي ومتتبَّع للدفعة.

## Schema Delivery

- **تغيير مخطط مطلوب ومحدود**: `AssetDepreciationRun.RunKind` (تخزين نصي بقيمة `Opening`/`Periodic`)، وفهرس الدورة الفريد `(FiscalYearId, FiscalPeriodId, RunKind)` بدل `(FiscalYearId, FiscalPeriodId)`، وفهرس السطر الفريد `(AssetId, FiscalPeriodId, DepreciationRunId)` بدل `(AssetId, FiscalPeriodId)`. لا كيانات أو أعمدة أخرى (وسوم `JournalEntryLine` موجودة أصلاً).
- التسليم وفق دورة عمل المستودع: تعديل الكيانات/التهيئة ← بناء ناجح ← إعادة تأسيس `InitialCreate` محلياً عبر `scripts/reset-ef-database.ps1` (تطوير محلي فقط) ← التحقق من عدم وجود انحراف إضافي في `ModelSnapshot`.
- لا تحرير يدوي لملفات `Migrations`/`Designer`/`ModelSnapshot` (AGENTS.md).
