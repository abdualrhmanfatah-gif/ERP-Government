# Tasks: إشعار استلام — إغلاق الفجوات

## Tests First (TDD)

- [X] T001 اختبارات وحدة: GRN-001 اشتقاق الكميات/التكلفة + ReceivedBy
- [X] T002 اختبارات وحدة: GRN-002 رفض الزائد عند الإنشاء + بند لا يتبع الأمر
- [X] T003 اختبارات وحدة: GRN-003 اشتقاق المقبول/المرفوض + رفض عدم الاتساق
- [X] T004 اختبارات وحدة: GRN-004 رفض الزائد عند التأكيد (المتبقي الحي)
- [X] T005 اختبارات وحدة: GRN-005 الاحتساب بالمقبول وحالات PO
- [X] T006 اختبارات وحدة: GRN-006 ترحيل StockTransaction
- [X] T007 اختبارات وحدة: GRN-007 تحرير الالتزام
- [X] T008 اختبارات وحدة: GRN-009/010 المطابقة الثلاثية (إنشاء + مطابقة)

## Backend

- [X] T009 CreateGRNCommandHandler
- [X] T010 ConfirmGRNCommandHandler (تحقق حي + مخزون + التزام + سجل)
- [X] T011 RejectGRNCommandHandler سجل حالة
- [X] T012 تسلسل StockTransaction (PrefixMap + Seed)
- [X] T013 المطابقة الثلاثية في إنشاء/مطابقة فاتورة المورد

## Frontend

- [X] T014 GRNCreatePage: ربط إلزامي بأمر شراء + إرسال grnDate (مُنفَّذ مع تحسين منتقي أوامر الشراء)
- [X] T015 GRNDetailPage: حوار تأكيد
- [X] T016 routes.tsx: صلاحيات المسارات
- [X] T017 PurchaseOrderDetailPage: زر إنشاء إشعار

## Docs

- [X] T018 DEP-031 للقرارات Q1–Q5
- [X] T019 تصحيح حالة T060/T162/T163/T164 في specs/047

## Verification Notes

- `dotnet test tests/Application.UnitTests` → 446/447 (فشل واحد سابق غير متعلق: `GetBalanceSheetQueryHandlerTests`).
- `dotnet test tests/Domain.UnitTests` → 10/10.
- Functional/Integration/Acceptance **لم تُشغَّل**: Docker متوقف و`tests/TestAppHost` لا يُبنى (خطأ `AddSqlServer` سابق).
- الواجهة: `design:check` + eslint (الملفات المعدلة) + `tsc --noEmit` (لا أخطاء في الملفات المعدلة) + `vite build`.
