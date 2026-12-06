# Research: الأصول الافتتاحية ومجمع الإهلاك المشتق (063-opening-assets-import)

**Date**: 2026-09-20 | **Spec**: [spec.md](spec.md) | **Plan**: [plan.md](plan.md) | **Decision record**: DEP-032

## D1 — تدقيق DEP-032 (بوابة ما قبل العمل)

**القرار**: إزالة الحقول المخزنة منفَّذة فعلاً؛ لا بقايا إلزامية قبل البناء، ويقتصر التدقيق على تأكيدها في المهام.

**الأدلة**:
- `src/Domain/Assets/Entities/Asset.cs:8-39` — لا `AccumulatedDepreciation`/`CurrentValue`/`IsFullyDepreciated`.
- `src/Domain/Assets/Entities/DepreciationScheduleLine.cs:5-19` — فقط `OpeningAccumulatedDepreciation` و`Amount` (بجانب المفاتيح والتواريخ و`Method`).
- `src/Infrastructure/Data/Configurations/Assets/AssetConfiguration.cs:34-38` — لا أعمدة مشتقة؛ `decimal(23,2)` للقيمة الأصلية.
- `src/Application/Common/Services/AssetValuationService.cs:26-32` — التجميع الحالي من السطور المرحّلة، وينقصه الرصيد الافتتاحي (العمل المتبقي).
- القراء يمرّون جميعاً عبر `IAssetValuationService` (Run/Preview/GetAssetById/Disposal/Impairment).

**البدائل**: لا شيء — تحقق فقط.

## D2 — تمييز الدفعة الافتتاحية بنوع دورة (إعادة قرار بعد مراجعة)

**القيود المتحقق منها**:
- `AssetDepreciationRunConfiguration.cs:20` — فريد `(FiscalYearId, FiscalPeriodId)` حاليًا (بعد العودة عن `RunKind`).
- `DepreciationScheduleLineConfiguration.cs:31` — فريد `(AssetId, FiscalPeriodId)`.
- `FiscalPeriod` بلا مفهوم افتتاحي، والفترات متجاورة 1–12 مع تحقق عدم التداخل (`BulkGeneratePeriodsCommand.cs:52`, `CreateFiscalPeriodCommand.cs:71-98`).

**القرار (يُلغي العودة السابقة)**: يُعاد إدخال `AssetDepreciationRunKind` (`Periodic = 0`, `Opening = 1`) مع فهرس فريد `(FiscalYearId, FiscalPeriodId, RunKind)` للدورة وفهرس فريد `(AssetId, FiscalPeriodId, DepreciationRunId)` للسطر. يختار المستخدم سنة وفترة قائمتين، ويشترط الخادم انتماء الفترة للسنة و`OpeningDate` داخل حدودها؛ ويمكن للدفعة الافتتاحية مشاركة أول فترة تشغيلية مع الإهلاك الدوري دون حجبها.

**سبب إعادة القرار**: البديل «فترة سابقة/مخصصة» غير قابل للتطبيق في حالتين واقعيتين: (أ) بدء التشغيل في أول يوم من السنة المالية حيث لا فترة سابقة تحتوي `OpeningDate`؛ (ب) استخدام الفترة الأولى يستهلك خانتها الوحيدة ويمنع إهلاكها الدوري. تمييز النوع يحل الحالتين بتغيير مخطط محدود ومحدّد.

**البدائل**: (أ) فترة سابقة إلزامية — مرفوضة للحالتين أعلاه؛ (ب) إسقاط تفرد الدورة كليًا — يُفقد حماية «دورة دورية واحدة لكل فترة»؛ (ج) صف فترة افتتاحية مخصص — مرفوض لعدم وجود مجال زمني غير متداخل.

## D3 — صيغة التقييم وتنفيذها المجمّع

**القرار**: `AccumulatedDepreciation = OpeningSeed + SUM(Amount)` للسطور المؤهلة: دورة `Posted`، `DepreciationDate <= asOfDate`، و`OpeningSeed` من أول سطر مرتب بـ`(DepreciationDate, Id)`. يُنفَّذ بلا استعلام لكل أصل: استعلام واحد يُسقط السطور المؤهلة لمجموعة المعرّفات ثم تجميع في الذاكرة (أو استعلامان مجمّعان: مجموع + مفتاح أول سطر). تُكرَّر القاعدة لكل مسارات القراءة.

**الثابت الهيكلي**: لا يمكن لسطر دوري أن يسبق السطر الافتتاحي لأن الأصول لا تصبح `Active` إلا بعد ترحيل قيد الافتتاح (`DepreciationEligibilityFilter.cs:9` يشترط `Active`، و`RunDepreciationCommand.cs:51-55`).

**البدائل**: جمع `ClosingAccumulatedDepreciation` — العمود أُزيل (DEP-032)؛ جمع لقطات كل سطر — يكرر العدّ (مرفوض في DEP-032).

## D4 — مسار إنشاء القيد الافتتاحي والإنهاء

**القرار (وفق استيضاح Q1 = B + معالجة مراجعة)**:
1. أمر `CreateOpeningJournalEntryCommand` (الدفعة `Draft` — أو `Posting` وفق قواعد الاسترداد في D17 — سطور > 0، الحسابات محلولة، بصمة مدخلات مطابقة): يضبط `Status = Posting` ويضيف `OpeningAssetsPosted` (outbox) في نفس المعاملة.
2. معالج تكامل غير متزامن يحوّل الحدث إلى **أمر محاسبي داخلي موثوق** `CreateSystemJournalEntryCommand` (جديد في Accounting): لا يحمل `[Authorize]` ولا يتطلب مستخدم HTTP، ويضبط `IsSystemGenerated = true` و`CreatedBy = "System"`، ويقبل سطوراً مجمّعة بـ`(AccountId, CurrencyId)` موسومة بـ`AssetDepreciationRunId` — لأن `CreateJournalEntryCommand`/`CreateJournalEntryLineCommand` الحاليين للمستخدم التفاعلي (`[Authorize]`, `IsSystemGenerated = false`, بلا وسوم) ولا يصلحان للاستدعاء من معالج الـoutbox.
3. التجميع: مدين حساب تكلفة المجموعة، دائن حساب مجمع إهلاك المجموعة، دائن الحساب 2822؛ **تُسقَط الأطراف الصفرية بعد التجميع** ويُرفض القيد إن لم يتبقَّ طرف غير صفري (D15). Idempotency بالربط `run.JournalEntryId` + البحث بـ`AssetDepreciationRunId`/`DepreciationScheduleLineId` على السطور (نمط `DepreciationPostedHandler.cs:86-100`).
4. يمر القيد بمسارات الإرسال/الموافقة/الترحيل القائمة (`SubmitJournalEntryCommand` → `ApproveJournalEntryCommand` → `PostJournalEntryCommand`) بصلاحيات المحاسبة.
5. يُمدَّد `JournalEntryPostedHandler.cs` للإنهاء: إذا كانت الدورة `RunKind == Opening` → `run.Status = Posted`، والأصول `Draft → Active`، و`ActivationDate = OpeningDate`. لا يُضبط `LastDepreciationDate` (ليس إهلاكاً؛ يُستخدم للعرض فقط في `PreviewDepreciationCommand.cs:80`). ويُحدَّد الكشف بـ`RunKind` بدل استنتاج الطريقة من السطور.

**البدائل**: (أ) ترحيل تلقائي فوري — رُفض باستيضاح Q1؛ (ب) استدعاء أوامر المستخدم من المعالج — غير قابل للعمل (مصادقة + `IsSystemGenerated=false`)؛ (ج) كتابة `JournalEntry` مباشرة في المعالج — مرفوضة لصالح الأمر المنظومي الموثوق.

## D5 — حلّ الحسابات

**القرار**: حساب تكلفة الأصل = `AssetGroup.AssetAccountId`، مجمع الإهلاك = `AssetGroup.AccumulatedDepreciationAccountId` (قائمان ومستخدمان في `DepreciationPostedHandler.cs:48-49`). حساب الأرصدة الافتتاحية يُحلّ بكود فريد `2822` من `Accounts` نشطاً وقابلاً للترحيل (`AccountConfiguration.cs:32` فريد الكود؛ البذرة `AccountSeedData.cs:125`)، ويُعرَّف الكود كثابت نطاق واحد (`OpeningBalancesAccount.EquityAccountCode`). غيابه/عدم قابليته للترحيل ⇒ رمز مستقر بلا إنشاء قيد.

**البدائل**: كيان `AssetOpeningSettings` — حُذف بقرار المستخدم؛ حساب على مستوى المجموعة — مرفوض لاختلاف الحبيبية وسابق رفضه بحثياً.

## D6 — هوية الأصل ومنع التكرار

**القرار (وفق استيضاح Q2)**: يلزم لكل صف واحد على الأقل من `AssetTag`/`Barcode`/`SerialNumber`؛ ويُرفض التكرار **بعد تطبيع** (إزالة الفراغات الطرفية + مقارنة غير حساسة لحالة الأحرف — `ToUpperInvariant` عند المقارنة وإسقاط المجموعات) داخل الدفعة ومع `Assets` القائمة. تُكرَّر التحققات الداخلية الموجودة في `CreateAssetCommand.cs:92-117`. قاعدة «دفعة واحدة لكل فترة» حماية إضافية (D2) لا بديل.

**البدائل**: قيد فريد على القيم المطبَّعة على مستوى قاعدة البيانات — يتطلب أعمدة محسوبة/ترتيباً ويؤثر في كل مسارات إنشاء الأصول؛ مرفوض دفعة أولى (التحقق التطبيقي يطابق النمط القائم)؛ حقل «رمز قديم» — لم يُطلب.

## D7 — دورة حياة الدفعة المسودة (تعديل/حذف/قفل)

**القرار (وفق استيضاح Q3 = A)**: `UpdateOpeningAssetsCommand` يطابق الصفوف بـ`AssetId` (صفوف جديدة بلا معرّف) ويطبّق: تحديث الأصل، إنشاء أصول/سطور للجديد، حذف المزال (سطر + قيم الخصائص ثم الأصل) — كل ذلك ذريّاً في معاملة واحدة وبعد معاينة مطابقة. `DeleteOpeningBatchCommand` يحذف الدفعة المسودة بالكامل قبل إنشاء القيد. يُشترط: `Status == Draft` و`JournalEntryId == null`. بعد إنشاء القيد: رفض التعديل/الحذف.

**البدائل**: استبدال كامل بإعادة الإنشاء — يُغيّر أكواد الأصول ويُلغي استقرارها؛ لا تعديل — رُفض باستيضاح Q3.

## D8 — المعاينة والإجماليات

**القرار**: `PreviewOpeningAssetsCommand` (بلا حفظ) يتحقق صفاً صفاً ويعيد `RowError {rowIndex, field, code, messageAr}` + الإجماليات (عدد، إجمالي التكلفة، إجمالي الافتتاحي، إجمالي صافي القيمة، الصحيح/الخاطئ) والقيم المشتقة لكل صف (`ResidualValue`, `NetBookValue`, `IsFullyDepreciated`) + **بصمة مدخلات `inputHash`** محسوبة على الرأس والصفوف المطبَّعة. يرفض الحفظ/التحديث إذا غابت البصمة أو اختلفت (`Assets.OpeningPreviewStale`)، مع إعادة تحقق خادمية كاملة عند الحفظ (FR-015). نفس الأمر يخدم المعاينة اليدوية ومعاينة الملف (P2). الحفظ يستدعي `ImportOpeningAssetsCommand` مرة واحدة للدفعة كاملة.

**البدائل**: حفظ مباشر بلا معاينة — يخالف FR-014/015؛ معاينة عميل فقط — تخالف المبدأ III؛ رمز معاينة موقّع (HMAC) — أمن أقوى لكنه يتطلب مفتاحاً وإدارة صلاحية ولا يضيف حماية صحة لأن الخادم يعيد التحقق كاملاً، فاختيرت البصمة مع إعادة التحقق.

## D9 — استيراد الملف والقالب (P2)

**القرار**: واجهة `IOpeningAssetsFileService` في Application، تنفيذ في Infrastructure باستخدام ClosedXML الموجود (`ExcelReportExporter.cs` سابق استخدام): قراءة `.xlsx`، وCSV بتحليل مباشر (بلا حزم جديدة)، وإنتاج قالب `.xlsx` بعناوين عربية. نقطة نهاية multipart بنمط `src/Web/Endpoints/Documents/Documents.cs:81` مع `DisableAntiforgery`؛ **وتعيد المعاينة الصفوف المحلّلة `parsedItems` مع الإجماليات والأخطاء و`templateVersion`** ليعرضها المستخدم ويصحح الخاطئ ثم يرسلها إلى أمر الاستيراد (وإلا تعذّر الحفظ بعد التصحيح)، مع `inputHash` مطابق.

**البدائل**: CsvHelper — حزمة جديدة مرفوضة؛ تجاهل الملف — يخالف استيضاح النطاق (مع ملاحظة تعارض نص DEP-032 المذكورة في spec assumptions).

## D10 — الصلاحيات

**القرار**: إضافة `AssetDepreciationImport = "AssetDepreciation.Import"` إلى `PermissionCodes.cs` (تُسجّل آلياً عبر `PermissionCodes.All` في `Web/DependencyInjection.cs` ويتحقق منها `AuthorizationStartupValidator`)، وتُطلَب على كل نقاط الدفعة وحالات الاستخدام، وتُضاف إلى خريطة صلاحيات الواجهة. الترحيل المحاسبي بصلاحيات المحاسبة القائمة (وفق Q1=B).

**البدائل**: صلاحيات منفصلة عرض/إدخال/إنشاء قيد — رُفضت للتبسيط كما في DEP-032 («صلاحية واحدة ما لم يتطلب النموذج الأمني غير ذلك»).

## D11 — الواجهة الأمامية

**القرار**: `features/assets/opening-assets/` (hooks + pages + shared) ومسارات `/assets/opening-assets`, `/assets/opening-assets/import`, `/assets/opening-assets/:id`، وعنصر تنقل «الأصول الافتتاحية». إعادة استخدام حقول/خطافات الأصل دون نموذج الإنشاء الكامل؛ شبكة صفوف متجاوبة ومحرر صف ضيق؛ شريط إجماليات دائم؛ تعطيل الحفظ حتى معاينة مطابقة؛ حالات (تحميل/فراغ/خطأ/صلاحية/إنشاء/نجاح/فشل). القيم المشتقة في قائمة الأصول تُضاف إلى استجابة القائمة (استدعاء `GetValuesAsync` لمعرّفات الصفحة مرة واحدة — `GetAssetsQuery.cs:59-69`). التسمية «مجمع الإهلاك» و`StatusBadge` وRTL والوضع الداكن والتوكينات.

**البدائل**: صفحة تحرير كاملة منفصلة — تتجاوز الأنماط القائمة؛ `AssetForm` الكامل — غير مناسب (تبويبات/مرفقات).

## D12 — الاختبارات والتحقق

**القرار**:
- وحدة: تحديث/توسيع `AssetValuationServiceTests` (بذرة أول سطر، `asOfDate`، عدم جمع اللقطات، استبعاد المسودة)، اختبارات أمر الاستيراد/التحديث/الحذف، تطبيع الهوية، معاينة وإجماليات.
- وظيفية (Docker + Respawn): استيراد → أصول مسودة وسطور، تكرار/تحققات، إنشاء مسودة القيد عبر outbox، دورة الإرسال/الاعتماد/الترحيل، البوابات (فترة مقفلة/حساب غير قابل للترحيل/عدم توازن)، الإنهاء (Posted + تفعيل)، إعادة المحاولة بلا تكرار، العملات.
- قبول (Playwright): رحلة افتتاح كاملة عبر الواجهة + رفض التكرار + قائمة/تفاصيل.
- واجهة: `npm run lint` + `design:check` + رحلة القبول (لا مشغّل وحدات — موثّق في Complexity Tracking).
- توليد: OpenAPI ثم `npm run generate-api`.

**البدائل**: الاكتفاء باختبارات الوحدة — يخالف المبدأ XI والـ Definition of Done.

## D13 — رموز الأخطاء والعقود

**القرار**: إضافة رموز مستقرة في `ErrorCodes.Assets`: `OpeningBatchNotFound`, `OpeningBatchLocked`, `OpeningBatchEmpty`, `InvalidOpeningBalance`, `DuplicateOpeningBalance`, `DuplicateAssetIdentifier`, `OpeningAssetIdentifierRequired`, `OpeningPeriodInvalid`, `OpeningEquityAccountNotConfigured`, `OpeningPreviewStale`, `OpeningAssetLocked`, `OpeningBatchZeroValue`, `OpeningEntryReversalNotAllowed`. رسائل عربية + `ErrorCategory` مناسب + حقل الصف/الحقل في أخطاء المعاينة، عبر عقد problem-details القائم.

**البدائل**: رسائل نصية فقط — تخالف المبدأ XIII.

## D14 — التسلسلات والثوابت

**القرار**: إعادة استخدام المفاتيح القائمة: `"Asset"` (كود الأصل — `CreateAssetCommand.cs:42`)، `"AssetDepreciationRun"` (رقم الدفعة — `RunDepreciationCommand.cs:72`)، `"JournalEntry"` (رقم القيد). ثابت `DepreciationMethods.OpeningBalance` في `Domain/Assets/Constants` وثابت كود الحساب الافتتاحي. لا تغيير في البذور أو `PrefixMap`.

**البدائل**: مفاتيح/بادئات جديدة — تتطلب تعديل البذور بلا حاجة.

## D15 — الأصول والقيم الصفرية محاسبياً

**القيود المتحقق منها**: `CreateJournalEntryLineCommand.cs:54-55` يرفض سطراً مدينه ودائنه صفر، و`JournalEntry` يتطلب سطراً واحداً على الأقل.

**القرار**: يُقبل الأصل ذو `OriginalValue = 0` بشرط أن يكون `OpeningAccumulatedDepreciation = 0` (فتكون كل قيمه صفراً) ولا يُنتج أي طرف محاسبي؛ وبعد **تجميع** سطور القيد تُسقَط الأطراف الصفرية (مثل طرف حساب الأرصدة الافتتاحية لأصل متهالك كلياً)، ويُرفض إنشاء القيد إذا لم يتبقَّ أي طرف غير صفري برمز `Assets.OpeningBatchZeroValue`. يبقى الأصل سجلاً رئيسياً قابلاً للتفعيل (ويُستبعد من الإهلاك الدوري).

**البدائل**: رفض الأصل الصفري كلياً — يمنع إدخال أصول رمزية/تذكارية مشروعة؛ تمرير أطراف صفرية — يرفضه أمر سطر القيد ويتعارض مع صحة القيد.

## D16 — قفل الأصول الافتتاحية أمام المسارات العادية

**القيود المتحقق منها**: `UpdateAssetCommand.cs:40-45` يسمح `Draft → Active`، و`DeactivateAssetCommand` يغيّر الحالة مباشرة، ولا قيد حالي يمنع تعديل أصل مرتبط بدفعة.

**القرار**: في `UpdateAssetCommand` (والمسارات المشابهة كإلغاء التفعيل): إذا كان للأصل سطر افتتاحي (`Method = OpeningBalance`) في دورة بحالة غير `Posted` → يُرفض أي انتقال إلى `Active` وأي تعديل على الحقول الجوهرية (المجموعة، القيمة الأصلية، التواريخ، العملة) برمز `Assets.OpeningAssetLocked`؛ بعد `Posted` تعود الصيانة الطبيعية. الكشف باستعلام مجمّع على `DepreciationScheduleLines` + `AssetDepreciationRuns.RunKind`.

**البدائل**: الاعتماد على الواجهة فقط — يخالف المبدأ III (الخادم هو المرجع)؛ قفل دائم بعد الافتتاح — يمنع الصيانة المشروعة.

## D17 — الاسترداد ومنع عكس قيود الافتتاح

**القيود المتحقق منها**: `EntryStatus` يشمل `Cancelled`/`Reversed`، و`CancelJournalEntryCommand` و`ReverseJournalEntryCommand` موجودان، ولا حدث نطاق للإلغاء.

**القرار**:
- **استرداد `Posting`**: إعادة استدعاء `CreateOpeningJournalEntryCommand` على دفعة `Posting` مدعومة: إذا كان `JournalEntryId` فارغاً (فشل تسليم outbox) → إعادة إصدار الحدث (المعالج idempotent)؛ إذا كان القيد المرتبط `Cancelled` → تُعاد الدفعة إلى `Draft` مع تفريغ الربط ثم تُنشأ مسودة جديدة؛ إذا كان القيد في Draft/Submitted/Approved/Posted → نجاح idempotent بلا إصدار جديد. لا تبقى دفعة عالقة، والواجهة تعرض حالة القيد لتوجيه الإجراء.
- **منع العكس**: في `ReverseJournalEntryCommand`، إذا كان القيد مرتبطاً بدفعة افتتاحية (`AssetDepreciationRunId` على سطوره أو `RunKind = Opening`) → يُرفض برمز `Assets.OpeningEntryReversalNotAllowed`، لأن عكسه يخالف سجل الأصول بلا آلية مزامنة. التصحيحات بقيد تسوية يدوي موثّق.

**البدائل**: عكس منظومي يعيد الدفعة ويلغي السطور — يوسّع النطاق ويحتاج تصميم أثر على الأصول النشطة؛ تجاهل العكس — يسمح بتباعد الأستاذ عن سجل الأصول (رفضته المراجعة).
