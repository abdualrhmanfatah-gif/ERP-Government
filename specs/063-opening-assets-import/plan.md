# Implementation Plan: الأصول الافتتاحية ومجمع الإهلاك المشتق

> **⚠️ SUPERSEDED**: هذا الملف مستبدل بمجموعة 064-asset-recognition-separation. لا تنفيذ لأي بند هنا. راجع [064/plan.md](../064-asset-recognition-separation/plan.md) للخطة النافذة.

**Branch**: `063-opening-assets-import` | **Date**: 2026-09-20 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `/specs/063-opening-assets-import/spec.md`

**Decision record**: DEP-032 (Opening Asset Import sections; amended 2026-09-20)

## Summary

اعتماد مجمع الإهلاك قيمةً مشتقة في `IAssetValuationService` (رصيد أول سطر مرحّل + مجموع المبالغ المرحّلة حتى تاريخ الاعتبار)، وإضافة مسار إدخال أصول افتتاحية (`ImportOpeningAssetsCommand`) ينشئ أصولاً مسودة وعملية افتتاح واحدة وسطور افتتاح بمبلغ صفر، ثم واجهات عربية (قائمة/إدخال يدوي/تفاصيل) ومسار ملف Excel/CSV (P2). تُمنح الدفعة نوع دورة مستقلاً (`RunKind = Opening`) لتمكين مشاركة الفترة مع الإهلاك الدوري وبدء التشغيل في أول السنة، وعند طلب القيد تُنشأ **مسودة** قيد افتتاحي عبر **أمر محاسبي داخلي موثوق للقيود المنظومية** من خلال حدث خارجي (outbox)، ثم يمر القيد بمسار الإرسال ← الموافقة ← الترحيل القائم، وبعد الترحيل تُنهى الدفعة `Posted` وتُفعَّل الأصول مع حماية خادمية تمنع تفعيلها من الشاشات العادية قبل ذلك. يتطلب ذلك تغيير مخطط محدد (نوع الدورة + الفهارس) وإعادة تأسيس `InitialCreate` محلياً.

## Technical Context

**Language/Version**: C# 13 / .NET 10 (`global.json`) — backend؛ TypeScript 5.9 + React 19 + Vite 8 + Tailwind 3 — frontend

**Primary Dependencies**: MediatR 14، FluentValidation، EF Core 10 (SQL Server)، AutoMapper؛ React Query 5، react-router 7، react-hook-form + zod، shadcn/ui؛ ClosedXML (استيراد/نموذج الملف — موجودة مسبقاً)؛ NSwag لتوليد العميل

**Storage**: SQL Server عبر EF Core — إعادة استخدام `Assets` و`AssetDepreciationRuns` و`DepreciationScheduleLines` و`JournalEntries/Lines`؛ لا كيانات جديدة، لكن **تغيير مخطط مطلوب**: `AssetDepreciationRun.RunKind` (Opening/Periodic) وفهرس الدورة الفريد `(FY, Period, RunKind)` وفهرس السطر `(AssetId, Period, RunId)`، ويُسلَّم عبر إعادة تأسيس `InitialCreate` محلياً (بيانات التطوير قابلة للإتلاف وفق DEP-032)

**Testing**: NUnit 4 + Moq + Shouldly (`tests/Domain.UnitTests`, `tests/Application.UnitTests`)، Reqnroll + Playwright (`tests/Web.AcceptanceTests`)، FunctionalTests عبر Aspire TestAppHost + Respawn (تتطلب Docker). لا يوجد مشغّل اختبارات وحدات للواجهة في المستودع؛ تحقق الواجهة عبر `npm run lint` + `design:check` + رحلة Playwright

**Target Platform**: ASP.NET Core API + SPA عربية RTL (تطوير محلي Windows؛ SQL Server عبر Aspire/Container)

**Project Type**: تطبيق ويب (backend + frontend) داخل Clean Architecture أحادي المستودع

**Performance Goals**: قراءات مجمّعة بلا N+1؛ قائمة الأصول تستدعي تقييم الأصول للصفحة في طلب واحد؛ دفعة 100+ سطر تُحفظ في معاملة واحدة؛ preview ومعالجة أخطاء بزمن تفاعلي

**Constraints**: MediatR pipeline (Authorization → Validation)، بوابات الترحيل المحاسبية، Optimistic concurrency (`RowVersion`) على تحديثات الدفعة، لا حزم NuGet جديدة، عميل OpenAPI مولّد لا يُحرَّر يدوياً

**Scale/Scope**: دفعة افتتاح واحدة لكل (سنة، فترة) بحسب النوع؛ دفعات بعشرات إلى مئات الأصول؛ 3 مسارات واجهة و9 نقاط نهاية API؛ تغيير مخطط محدود (نوع الدورة + فهارس) يُسلَّم بإعادة تأسيس `InitialCreate`

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

| Principle | Gate | Pre-Research | Post-Design |
|-----------|------|--------------|-------------|
| I. Layered integrity | Use cases in Application، parser/template في Infrastructure، endpoints رفيعة في Web؛ تنفيذ التقييم في Application | PASS | PASS |
| II. Bounded contexts & outbox | إنشاء القيد عبر حدث `OpeningAssetsPosted` في الـ outbox ثم **أمر محاسبي داخلي موثوق للقيود المنظومية** (`CreateSystemJournalEntryCommand`، بلا مستخدم HTTP، `IsSystemGenerated = true`، موسوم بـ`AssetDepreciationRunId`)؛ مستهلك idempotent | PASS | PASS |
| III. Server-side rules | كل التحققات والهوية والإجماليات على الخادم؛ الواجهة عرض فقط | PASS | PASS |
| IV. Financial integrity | قيد متوازن ببوابات الترحيل، منظومي ومتتبَّع، لا يمس مصروف الإهلاك، ولا تعديل على مُرحَّل (تصحيح بعكس) | PASS | PASS |
| V. Budget control | لا علاقة (لا إنفاق ولا ارتباط) | N/A | N/A |
| VI. Data integrity | تغيير مخطط محدود ومراجَع (نوع الدورة + الفهارس) يُسلَّم بإعادة تأسيس `InitialCreate` وفق دورة عمل المستودع؛ FKs Restrict قائمة؛ `RowVersion`؛ الحذف للمسودات فقط | PASS | PASS |
| VII. Authorization | صلاحية جديدة `AssetDepreciation.Import` على كل نقطة نهاية وحالة استخدام + `AuthorizationStartupValidator`؛ الترحيل المحاسبي بصلاحياته القائمة | PASS | PASS |
| VIII. Approval & audit | دورة حياة القيد القائمة تسجل الاعتماد؛ الدفعة قابلة للتتبع للقيد والسطور | PASS | PASS |
| IX. API/frontend contract | إضافات فقط للعقود (أعمدة مشتقة في قائمة الأصول)؛ إعادة توليد OpenAPI والعميل؛ أخطاء problem-details | PASS | PASS |
| X. UI & design system | Tokens وStatusBadge ومكوّنات مشتركة؛ عربية RTL ووضع داكن؛ عرض نقدي موحّد | PASS | PASS |
| XI. Testing & evidence | وحدة + وظيفية (Docker) + قبول Playwright؛ لا مشغّل وحدات واجهة في المستودع (انظر Complexity Tracking)؛ حماية التفعيل والاسترداد ومنع العكس مغطاة باختبارات | PASS مع ملاحظة | PASS مع ملاحظة |
| XII. Controlled change | لا تغيير طبقات/وحدات/أمن؛ DEP-032 يغطي القرار؛ لا استثناءات جديدة | PASS | PASS |
| XIII. Error handling | رموز مستقرة + رسائل عربية + حقول مستهدفة عبر `docs/error-handling.md`؛ استرداد وإعادة محاولة آمنة | PASS | PASS |

**Failure paths (XIII)** — المسارات المتأثرة: preview/الحفظ (أخطاء صف/حقل)، تكرار الهوية، إنشاء القيد (فشل outbox/إعادة تسليم)، بوابات الترحيل (فترة/سنة/حساب/توازن)، إعادة المحاولة (لا تكرار). التصنيفات: Validation/NotFound/Conflict/Internal حسب `ErrorCodes`، والعرض عبر عقد problem-details القائم، والملكية: الإشعار مرة واحدة لكل إجراء، والاسترداد عبر إعادة تشغيل الدفعة الآمنة. لا استثناءات تصديق جديدة.

## Project Structure

### Documentation (this feature)

```text
specs/063-opening-assets-import/
├── plan.md              # This file (/speckit.plan command output)
├── research.md          # Phase 0 output
├── data-model.md        # Phase 1 output
├── quickstart.md        # Phase 1 output
├── contracts/api.md     # Phase 1 output
└── tasks.md             # Phase 2 output (/speckit.tasks — NOT created here)
```

### Source Code (repository root)

```text
src/
├── Domain/Assets/
│   ├── Constants/DepreciationMethods.cs           # + OpeningBalance (constant واحد)
│   ├── Constants/OpeningBalancesAccount.cs        # + كود 2822
│   ├── Enums/AssetDepreciationRunKind.cs          # Periodic / Opening (تغيير مخطط)
│   └── Events/Assets/OpeningAssetsPosted.cs       # حدث outbox جديد
├── Application/
│   ├── Assets/
│   │   ├── OpeningAssets/
│   │   │   ├── Common/                            # DTOs، تطبيع الهوية، بصمة المدخلات، الإجماليات
│   │   │   ├── Commands/
│   │   │   │   ├── ImportOpeningAssets/           # إنشاء دفعة (أصول مسودة + run + سطور)
│   │   │   │   ├── UpdateOpeningAssets/           # تعديل مسودة (FR-031)
│   │   │   │   ├── DeleteOpeningBatch/            # حذف مسودة فقط
│   │   │   │   ├── CreateOpeningJournalEntry/     # Posting + حدث + استرداد idempotent
│   │   │   │   └── PreviewOpeningAssets/          # معاينة بلا حفظ + inputHash
│   │   │   └── Queries/                           # قائمة، تفاصيل، سطور الدفعة
│   │   ├── Assets/Common/AssetResponse.cs         # + عمودان مشتقان للقائمة
│   │   ├── Assets/Commands/UpdateAsset/           # + قفل الأصول الافتتاحية (FR-032)
│   │   └── Depreciation/Post/Commands/PostDepreciationCommand.cs  # رفض دفعات الافتتاح
│   ├── Accounting/
│   │   ├── Commands/JournalEntries/CreateSystemJournalEntry/  # أمر داخلي موثوق منظومي
│   │   ├── Commands/JournalEntries/ReverseJournalEntry/       # منع عكس قيود الافتتاح (FR-034)
│   │   └── Integration/Assets/
│   │       ├── OpeningAssetsPostedHandler.cs      # outbox → مسودة قيد بالأمر المنظومي
│   │       └── JournalEntryPostedHandler.cs       # تمديد الإنهاء: تفعيل الأصول
│   ├── Common/Errors/ErrorCodes.cs                # + رموز الأصول الافتتاحية
│   ├── Common/Security/PermissionCodes.cs         # + AssetDepreciationImport
│   └── Common/Services/AssetValuationService.cs   # + البذرة الافتتاحية
├── Infrastructure/
│   ├── Services/OpeningAssetsFileService.cs       # Excel/CSV + القالب (P2، ClosedXML)
│   └── Data/Migrations/                           # إعادة تأسيس InitialCreate (RunKind + الفهارس)
└── Web/
    ├── Endpoints/Assets/OpeningAssets.cs          # RoutePrefix=/api/AssetDepreciation/Opening
    └── ClientApp/src/features/assets/opening-assets/
        ├── hooks/                                 # React Query (key-سلسلة ثابتة)
        ├── pages/                                 # OpeningBatchesPage، OpeningImportPage، OpeningBatchDetailPage
        ├── shared/                                # types، مكوّنات الصفوف، الإجماليات
        └── routes + nav + permission map          # التسجيل في راوتر ونافذة الأصول
```

**Structure Decision**: تُبنى الحالات في `Application.Assets.OpeningAssets` ضمن وحدة الأصول، ويتكامل إنشاء القيد عبر تكامل `Application.Accounting.Integration.Assets` (حدث outbox + الأمر المحاسبي الداخلي `CreateSystemJournalEntryCommand`)، وحماية التفعيل ومنع العكس في مساري `UpdateAssetCommand` و`ReverseJournalEntryCommand`، وواجهات الرفع/القالب في Infrastructure لأن ClosedXML لا يُشارك مع Application (المبدأ I)، ونقاط النهاية عبر `IEndpointGroup` مع بادئة مسار مخصصة، والواجهة داخل `features/assets/opening-assets`.

## Complexity Tracking

| Violation | Why Needed | Simpler Alternative Rejected Because |
|-----------|------------|-------------------------------------|
| لا اختبارات وحدات للواجهة (لا مشغّل مُهيّأ في المستودع) | Constitution XI يطلب اختبارات واجهة في المشغّل المُهيّأ، ولا يوجد مشغّل وحدات (المشغّل المتاح هو Reqnroll + Playwright) | تحقق الواجهة عبر رحلة قبول Playwright + `npm run lint` + `design:check` وفق Definition of Done في AGENTS.md؛ الفجوة قائمة على مستوى المستودع لا تُعالج في هذه الميزة |
