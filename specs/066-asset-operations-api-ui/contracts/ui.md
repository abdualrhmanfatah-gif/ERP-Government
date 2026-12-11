# Contract — Asset Operations Arabic UI

**Feature**: `066-asset-operations-api-ui` | **Date**: 2026-12-04
**Status**: Phase 1 contract (authoritative for implementation)
**Companions**: [operations-api.md](operations-api.md), [data-model.md](../data-model.md),
[`docs/ui-patterns.md`](../../../docs/ui-patterns.md), [`DESIGN.md`](../../../DESIGN.md),
[DEP-036](../../../docs/decision-records/DEP-036-asset-operations-shared-read-permission.md).

This contract fixes the browser surface: routes, navigation, screens, Arabic labels, status
presentation, action availability, and state handling. All data comes from the routes in
`operations-api.md`; all visual primitives come from the existing design system. No new
component primitive, token, or status alias is introduced.

---

## 1. Route tree

Routes live under the existing authenticated `AppLayout`. Every route carries
`protected: true` and `requiredPermission` from the table below. Type-specific routes keep
their type's `View`/`Prepare` permission; shared routes use `AssetOperations.View` or
`AssetOperations.ReDriveProcessing`.

### 1.1 Shared routes (new)

| Path | Screen | `requiredPermission` |
|---|---|---|
| `/assets/operations` | عمليات الأصول — shared list | `AssetOperations.View` |
| `/assets/operations/review` | قائمة المراجعة | `AssetOperations.View` |
| `/assets/operations/processing` | متابعة الترحيل | `AssetOperations.ReDriveProcessing` |
| `/assets/operations/:id` | تفاصيل العملية — generic shell | `AssetOperations.View` |

### 1.2 Receipts (new route group)

| Path | Screen | `requiredPermission` |
|---|---|---|
| `/assets/receipts` | إيصالات الاستلام | `AssetReceipts.View` |
| `/assets/receipts/create` | إيصال استلام جديد | `AssetReceipts.Prepare` |
| `/assets/receipts/:id` | تفاصيل إيصال الاستلام | `AssetReceipts.View` |
| `/assets/receipts/:id/edit` | تعديل إيصال الاستلام | `AssetReceipts.Prepare` |

### 1.3 Registrations (new route group)

| Path | Screen | `requiredPermission` |
|---|---|---|
| `/assets/registrations` | تسجيل الأصول | `AssetRegistrations.View` |
| `/assets/registrations/create` | تسجيل أصول جديد | `AssetRegistrations.Prepare` |
| `/assets/registrations/:id` | تفاصيل تسجيل الأصل | `AssetRegistrations.View` |
| `/assets/registrations/:id/edit` | تعديل تسجيل الأصل | `AssetRegistrations.Prepare` |

### 1.4 Transfers (rewrite existing routes)

| Path | Screen | `requiredPermission` |
|---|---|---|
| `/assets/transfers` | تحويل الأصول | `AssetTransfers.View` |
| `/assets/transfers/create` | تحويل أصول جديد | `AssetTransfers.Prepare` |
| `/assets/transfers/:id` | تفاصيل التحويل | `AssetTransfers.View` |
| `/assets/transfers/:id/edit` | تعديل التحويل | `AssetTransfers.Prepare` |

### 1.5 Disposals (rewrite existing routes)

| Path | Screen | `requiredPermission` |
|---|---|---|
| `/assets/disposals` | استبعاد الأصول | `AssetDisposals.View` |
| `/assets/disposals/create` | استبعاد أصول جديد | `AssetDisposals.Prepare` |
| `/assets/disposals/:id` | تفاصيل الاستبعاد | `AssetDisposals.View` |
| `/assets/disposals/:id/edit` | تعديل الاستبعاد | `AssetDisposals.Prepare` |

### 1.6 Revaluations (rewrite existing routes)

| Path | Screen | `requiredPermission` |
|---|---|---|
| `/assets/revaluations` | إعادة تقييم الأصول | `AssetRevaluations.View` |
| `/assets/revaluations/create` | إعادة تقييم جديدة | `AssetRevaluations.Prepare` |
| `/assets/revaluations/:id` | تفاصيل إعادة التقييم | `AssetRevaluations.View` |
| `/assets/revaluations/:id/edit` | تعديل إعادة التقييم | `AssetRevaluations.Prepare` |

### 1.7 Impairments (rewrite existing routes)

| Path | Screen | `requiredPermission` |
|---|---|---|
| `/assets/impairments` | هبوط قيمة الأصول | `AssetImpairments.View` |
| `/assets/impairments/create` | هبوط قيمة جديد | `AssetImpairments.Prepare` |
| `/assets/impairments/:id` | تفاصيل هبوط القيمة | `AssetImpairments.View` |
| `/assets/impairments/:id/edit` | تعديل هبوط القيمة | `AssetImpairments.Prepare` |

### 1.8 Depreciation (rewrite existing routes)

| Path | Screen | `requiredPermission` |
|---|---|---|
| `/assets/depreciation` | الإهلاك | `AssetDepreciation.View` |
| `/assets/depreciation/run` | تشغيل الإهلاك | `AssetDepreciation.Run` |
| `/assets/depreciation/:id` | تفاصيل تشغيل الإهلاك | `AssetDepreciation.View` |

The run screen calls `POST /api/AssetDepreciation/preview` before
`POST /api/AssetDepreciation`; it never computes amounts in the browser.

### 1.9 Counts (rewrite existing routes)

| Path | Screen | `requiredPermission` |
|---|---|---|
| `/assets/counts` | الجرد الفعلي | `AssetCounts.View` |
| `/assets/counts/create` | جرد فعلي جديد | `AssetCounts.Prepare` |
| `/assets/counts/:id` | تفاصيل الجرد وخطوطه | `AssetCounts.View` |

Line entry, import, review, and completion are actions on the detail screen, not separate
routes. Review uses `AssetCounts.Review`; completion uses `AssetCounts.Execute`.

### 1.10 Asset register (unchanged, extended)

| Path | Screen | `requiredPermission` |
|---|---|---|
| `/assets` | سجل الأصول | `Assets.View` |
| `/assets/create` | أصل جديد | `Assets.Create` |
| `/assets/:id` | تفاصيل الأصل | `Assets.View` |
| `/assets/:id/edit` | تعديل الأصل | `Assets.Update` |

The asset detail adds a **سجل الحركات** tab (asset history as of a date) using
`GetAssetHistoryQuery`; the existing register/edit journeys are untouched (FR-037).

### 1.11 Removed routes

Delete the route definitions, imports, pages, hooks, and navigation entries for:

- `/assets/recognitions` (including `create` and `:id`)
- `/assets/improvements` (including `create` and `:id`)
- `/assets/opening-balances` (including `create` and `:id`)

A direct visit to a removed path must resolve to the SPA fallback or a working screen —
never stale page markup or a call to a removed endpoint (FR-034, SC-002).

---

## 2. Navigation

The existing **الأصول** module group is rewritten:

| Order | Label | Path | Permission |
|---|---|---|---|
| 1 | سجل الأصول | `/assets` | `Assets.View` |
| 2 | مجموعات الأصول | `/assets/asset-groups` | `AssetGroups.View` |
| 3 | خصائص الأصول | `/assets/attributes` | `AssetGroups.View` |
| 4 | عمليات الأصول | `/assets/operations` | `AssetOperations.View` |
| 5 | قائمة المراجعة | `/assets/operations/review` | `AssetOperations.View` |
| 6 | متابعة الترحيل | `/assets/operations/processing` | `AssetOperations.ReDriveProcessing` |
| 7 | إيصالات الاستلام | `/assets/receipts` | `AssetReceipts.View` |
| 8 | تسجيل الأصول | `/assets/registrations` | `AssetRegistrations.View` |
| 9 | تحويل الأصول | `/assets/transfers` | `AssetTransfers.View` |
| 10 | الإهلاك | `/assets/depreciation` | `AssetDepreciation.View` |
| 11 | استبعاد الأصول | `/assets/disposals` | `AssetDisposals.View` |
| 12 | إعادة تقييم الأصول | `/assets/revaluations` | `AssetRevaluations.View` |
| 13 | هبوط قيمة الأصول | `/assets/impairments` | `AssetImpairments.View` |
| 14 | الجرد الفعلي | `/assets/counts` | `AssetCounts.View` |

Navigation filtering uses `usePermission` and is convenience only; the server remains the
authority (FR-031). The entries for `AssetRecognitions`, `AssetImprovements`, and
`AssetOpeningBalances` are removed, not disabled.

---

## 3. Screen inventory

### 3.1 Shared operations list — `/assets/operations`

List recipe: `Page` → `FilterBar` → `DataGrid` → `Pagination`.

| Column | Arabic header |
|---|---|
| `operationNumber` | رقم العملية |
| `operationType` | نوع العملية |
| `status` | الحالة (`StatusBadge`) |
| `operationDate` | تاريخ العملية |
| `createdByName` | المُعد |
| `approvedByName` | المُعتمد |
| `organizationalUnitName` | الوحدة التنظيمية |
| `lineCount` | عدد السطور |
| `lastModified` | آخر تعديل |

Filters: `FilterSearch` (رقم العملية أو السبب أو الملاحظات), نوع العملية, الحالة,
الفترة الزمنية, الأصل/مجموعة الأصول, الوحدة التنظيمية, المُعد, المُعتمد. Default sort
newest first. Row opens `/assets/operations/:id`.

Primary action: none cross-type (creation belongs to each type list). The page may expose a
secondary "إنشاء" menu whose entries are filtered by each type's `Prepare` permission; it
must not invent a cross-type create endpoint.

### 3.2 Review queue — `/assets/operations/review`

Same list recipe. Default filter `status = Submitted`, default sort oldest submission
first. Columns: رقم العملية, نوع العملية, الحالة, تاريخ العملية, المُعد, تاريخ التقديم,
الوحدة التنظيمية, عدد السطور. The page header shows the visible awaiting-decision count
from `totalCount` (FR-030). Row opens the document; the detail owns approve/return.

### 3.3 Processing monitor — `/assets/operations/processing`

Failed-only by default. Columns: رقم العملية, نوع العملية, المرحلة, الأثر, الحالة
(`StatusBadge` processing role), آخر محاولة, رمز الخطأ, الرسالة, معرّف التتبع, عدد
المحاولات, إجراء. Row action **إعادة المحاولة** is `ghost` + confirmation and is shown only
with `AssetOperations.ReDriveProcessing`. A details expansion shows the safe Arabic message,
stable code, `traceId`, and `lastAttemptAt`; raw exception text is never rendered (FR-026).

Filters: `failedOnly` toggle (default on, labelled عرض المتعثرات فقط), نوع العملية,
المرحلة/الأثر, الفترة الزمنية.

### 3.4 Generic operation detail — `/assets/operations/:id`

Document/transaction detail recipe:

```
Page
├── title — "عملية أصل {operationNumber}"
├── onBack → /assets/operations
├── actions — lifecycle actions allowed by status + permission
├── toolbar — StatusBadge (document) + processing StatusBadge (separate)
├── summary Card — type, date, creator, approver, fiscal period, reason, notes
├── Tabs
│   ├── السطور — type-specific paged grid (links to the type detail)
│   ├── الترحيل — processing stages (stage, effect, state, last attempt, code, message, trace)
│   ├── القيود — journal links
│   └── السجل — approval history
└── status banner — failed processing, if any
```

The generic shell never duplicates the type-specific line grid: the **السطور** tab links to
`/assets/<type>/:id` for full line editing. Approve/return are available here when the
caller holds the type's `Approve` permission, because the route policy is shared but the
API enforces the type.

### 3.5 Type list screens (eight)

Shared list recipe. Columns vary by type but always include رقم العملية, الحالة, تاريخ
العملية, المُعد, عدد السطور, آخر تعديل. Primary action **إنشاء** is enabled only with the
type's `Prepare` permission and links to `/<type>/create`.

| Type | Title | Extra filters | Extra columns |
|---|---|---|---|
| Receipt | إيصالات الاستلام | المصدر | الموقع, المستلم |
| Registration | تسجيل الأصول | المصدر, طريقة المحاسبة | الدورة/الفترة, عدد السطور |
| Transfer | تحويل الأصول | — | عدد الأصول |
| Disposal | استبعاد الأصول | — | مرجع القرار, عدد الأصول |
| Revaluation | إعادة تقييم الأصول | مجموعة الأصول | المُقيّم, رقم التقرير |
| Impairment | هبوط قيمة الأصول | الإجراء (إثبات/استرداد) | المُقيّم, رقم التقرير |
| Depreciation | الإهلاك | الفترة المالية | الفترة, المبلغ الإجمالي |
| Count | الجرد الفعلي | — | نوع الجرد, نطاق الجرد, المجود/غير المجود |

### 3.6 Type detail / prepare screens

Document/detail recipe for saved operations; create/edit form recipe for drafts. Each type
shows its own header fields, a paged line grid (`DataGrid`), and the shared **السجل**,
**القيود**, and **التنفيذ** panels through the generic routes.

| Type | Create form fields (Arabic labels) | Line editor |
|---|---|---|
| Receipt | تاريخ العملية, المصدر, الموقع *, المستلم *, أمر الشراء, المورد, مرجع التسليم, ملاحظات | description *, serial, inspection (قبول/رفض) |
| Registration | تاريخ العملية, المصدر, طريقة المحاسبة, الحساب المقابل, رقم المستند, ملاحظات | asset *, source, acquisition type; fields customised by acquisition type (DEP-042): `Purchase` shows read-only facts derived from the receipt/purchase order plus one exception amount field when no receipt exists, other types show «مبلغ التقييم» (`MeasurementAmount`, DEP-041), party, date and document; opening accumulators, available-for-use (DEP-040: base currency only, no currency/rate fields or columns). No «مسار القيمة» selector. |
| Transfer | تاريخ العملية, السبب, ملاحظات | asset *, الموقع/الموظف/الإدارة الوجهة (tri-state: إبقاء/إفراغ/تعيين) |
| Disposal | مرجع القرار *, تاريخ العملية, السبب, ملاحظات | asset *, طريقة الاستبعاد, proceeds/currency/rate, disposal cost, recipient, exclusion doc |
| Revaluation | مجموعة الأصول *, أساس القياس *, معالجة المجمعات *, المُقيّم *, رقم التقرير *, تاريخ التقرير *, تاريخ العملية | asset *, القيمة الإجمالية الجديدة *, مجمع الإهلاك الجديد *, مجمع الهبوط الجديد *, القيمة الدفترية الجديدة * |
| Impairment | الإجراء *, أساس التقييم *, المُقيّم *, رقم التقرير *, تاريخ التقرير *, تاريخ العملية | asset *, مبلغ الهبوط *, المبلغ القابل للاسترداد *, سقف الاسترداد, السبب * |
| Depreciation | تشغيل الإهلاك: من/إلى الفترة *, سياسة الفترات الفائتة, مجموعة الأصول, وحدات الإنتاج | preview grid before running |
| Count | تاريخ العملية, نوع الجرد *, الموقع/الإدارة, ملاحظات | generated line grid + import |

`*` = mandatory. Field labels are identical across list/detail/form (ui-patterns § Identity
header).

### 3.7 Count detail — `/assets/counts/:id`

Document detail recipe plus a line-entry workspace:

```
Page
├── title — "جرد {operationNumber}"
├── actions — استيراد من ملف, تنزيل القالب, تسجيل صنف غير مسجل, مراجعة الجرد, إكمال الجرد
├── toolbar — StatusBadge (document) + review badge (تمت المراجعة / لم تتم المراجعة)
├── summary — نوع الجرد, نطاق الجرد, وقت اللقطة, المجود/غير المجود/غير المؤكد/غير المفحوص
├── FilterBar — بحث, حالة الوجود, مطابقة, الموقع الفعلي, الأصل
├── DataGrid (paged) — رقم السطر, الأصل, الوصف, الموقع الفعلي, الحالة, المطابقة, الرقم التسلسلي, ملاحظات الفرق
└── row actions — تعديل, حذف (draft only, Prepare permission, row version)
```

Import is a modal/file picker that posts `multipart/form-data`, shows row-level errors bound
to `rows.{index}.{field}`, preserves the chosen file, and saves nothing when any row fails.
The template download is offered next to the import action. Reviewer, review time, and
completion time are read-only once set; a completed count renders the whole workspace
read-only (FR-016).

### 3.8 Asset history — `/assets/:id` → **سجل الحركات**

Tab with an **كما في تاريخ** date picker (default today). Renders every operation touching
the asset, including reversed originals and their reversal, with type, number, date, status,
and derived carrying value at that date. Read-only.

---

## 4. Status presentation

Document status uses `StatusBadge` with the six base roles; processing status uses a
separate badge channel and never reuses the document badge (FR-028, ui-patterns § Semantic
Status Roles).

| Document status | Variant | Arabic label |
|---|---|---|
| `Draft` | `draft` | مسودة |
| `Submitted` | `pending` | مقدّم للمراجعة |
| `Approved` | `approved` | معتمد |
| `Completed` | `closed` | مكتمل |
| `Cancelled` | `closed` | ملغى |
| `Reversed` | `closed` | معكوس |

| Processing state | Variant | Arabic label |
|---|---|---|
| `Idle` | `inactive` | لا يوجد ترحيل |
| `Pending` | `pending` | بانتظار الترحيل |
| `NeedsIntervention` | `closed` | فشل الترحيل — يحتاج تدخلاً |
| `Complete` | `approved` | تم الترحيل |

Mapping lives in `src/Web/ClientApp/src/features/assets/shared/status.ts` and is imported by
every operation feature. The stale count mapping (`Draft/InProgress/Completed/Reviewed`) is
deleted. Unknown values degrade to the closest base role with the raw label, never an
unstyled badge.

Count review is **not** a document status. It renders as a metadata `Badge` or inline text:
**تمت المراجعة** / **لم تتم المراجعة**, not a lifecycle badge.

---

## 5. Action availability

Actions are shown only when both the permission and the lifecycle state allow them; a
disabled action shows why. Server enforcement is independent (FR-031).

| Status | Available actions (given permission) |
|---|---|
| `Draft` | تعديل (Prepare), حفظ (Prepare), تقديم (Submit), إلغاء (Cancel) |
| `Submitted` | اعتماد (Approve), إرجاع للتصحيح (ReturnForCorrection, reason required), إلغاء (Cancel) |
| `Approved` | تنفيذ (Execute), إلغاء (only when no posting started and no execution) |
| `Completed` | عكس (Reverse, new linked operation) |
| `Cancelled` | none |
| `Reversed` | none |

Processing adds:

| Processing state | Action |
|---|---|
| `Idle` / `Pending` / `Complete` | none |
| `NeedsIntervention` | إعادة المحاولة (`AssetOperations.ReDriveProcessing`) from monitor **and** detail |

Count additionally: **مراجعة الجرد** (`AssetCounts.Review`) when approved and not yet
reviewed; **إكمال الجرد** (`AssetCounts.Execute`) when approved and reviewed. Completion
without review is disabled with the reason **يجب مراجعة الجرد قبل الإكمال**.

Buttons use the hierarchy in ui-patterns § Button Action Hierarchy: one `primary` per
context (submit on a draft, approve on a submitted doc, execute on an approved doc), others
`outline`/`ghost`; cancel/reverse are `destructive` with a reason dialog and confirmation.

---

## 6. States

| State | Presentation |
|---|---|
| Loading (page dependency) | `Page loading` |
| Loading (grid refresh/paging) | `DataGrid loading` |
| Empty dataset | "لا توجد عمليات أصول بعد" / per-type "لا توجد [نوع] بعد" |
| Filters return nothing | "لا توجد نتائج مطابقة لمعايير البحث" |
| Query failed | `Page`/`DataGrid` `error` + `onRetry`, never an empty table |
| Not found (detail) | "العملية غير موجودة أو تم حذفها" with back to list |
| Form validation failure | field errors bound to full path + root alert; input preserved |
| Conflict (409) | Arabic conflict message, input preserved, **إعادة تحميل** offered |
| Denied (403) | denial message, not session expiry |
| Session expiry (401) | shared session-recovery path (`apiFetch`) |
| Failed processing | separate banner/card with stage, effect, code, message, trace id, last attempt |
| Re-drive result | inline success/retry state update; the page refetches so the old state never lingers |

The generic detail distinguishes not-found, empty lines, and failed query (FR-032, US6-4).
Every server failure flows through the shared `api` normalizer; pages never construct their
own error toasts for mutations (`docs/error-handling.md`).

---

## 7. RTL, theming, and accessibility

- `dir="rtl"` is provided by the app shell; all spacing uses logical utilities (`ms-`,
  `me-`, `ps-`, `pe-`, `start`, `end`).
- Arabic-first: every visible label, column, status, action, empty state, and error is
  Arabic. No English fallback strings in the UI.
- Tokens only: classes come from the generated Tailwind theme / CSS variables; no raw hex
  or px. Typography uses the semantic roles (`text-headline-*`, `text-body-*`,
  `text-label-*`) without restating weight/line-height.
- Light and dark mode both verified. Forced-colors/grayscale: status, required, disabled,
  and action hierarchy remain readable (text/label, not color alone).
- `StatusBadge` has `role="status"`; field errors use `role="alert"` and `aria-invalid`;
  icon-only buttons have Arabic `aria-label`.
- Keyboard: all actions reachable with Tab, visible focus ring, reason dialogs trap and
  restore focus, no focus obscured by sticky bars.
- Responsive: grids collapse to `MobileCard` below `md`; primary action stays reachable;
  filter bars wrap; no page-level horizontal scrolling.

---

## 8. Browser acceptance coverage

`tests/Web.AcceptanceTests` (Reqnroll + Playwright, Chromium) must cover the six agreed
journeys with visible assertions.

| # | Journey | Route(s) | Visible assertions |
|---|---|---|---|
| 1 | Login and access | login → `/assets` → `/assets/operations` | authenticated Arabic shell; list renders or denied state for a user lacking permission |
| 2 | Create and edit a draft | `/assets/receipts/create` → save → reopen → correct field error → save | unique `ASOP-…` number, draft badge, field error bound to the exact field, saved header/lines/version restored |
| 3 | Submit and review | receipt draft → submit → `/assets/operations/review` → approve; second operation → return with reason | submitted badge and queue row; approved badge and decision metadata; returned document back to draft with reason in history; creator cannot approve |
| 4 | Execute and inspect history | approved operation → execute → detail → `/assets/:id` history | awaiting-posting badge while approved; completed only after confirmation; journal link and asset history visible; reversal refusal on a reversal |
| 5 | Failed-posting re-drive | `/assets/operations/processing` → open failed item → re-drive | failed-only list ordered oldest first; stage/effect/code/message/trace/last attempt shown; no raw exception; state updates after re-drive with no duplicate entry |
| 6 | Count review and completion | `/assets/counts/create` → generated lines → record found/unregistered → complete before review → review → complete | scope label and snapshot shown; generated lines present; field errors for a missing unregistered location; completion refused before review with the Arabic reason; completed count read-only |

Each scenario asserts a visible outcome; placeholder or comment-only steps fail review
(FR-036, SC-013). Regression coverage for `/assets`, `/assets/asset-groups`, and
`/assets/attributes` remains green (FR-037, SC-014).

---

## 9. Frontend data access

- One React Query hook module per feature under `features/assets/<feature>/hooks/`.
- JSON via `@/shared/api`; DTO types from the regenerated `@/web-api-client`; view-only
  composition types may live in feature `shared/types.ts` but must not reshape a server DTO.
- Count import uses a new multipart helper on the shared API wrapper (and a binary download
  helper for the template) so errors still normalize to `ApiError` with `status`, `code`,
  `traceId`, and field `errors`.
- Query keys include every filter and the page so a filter change cannot serve stale rows.
- Mutations invalidate the list, detail, queue, and monitor keys they affect; a successful
  lifecycle action refetches the document so status and processing never disagree.

---

## 10. Non-goals

- Print, PDF, and Excel export of operation documents (deferred by the spec).
- Attachment upload (deferred with spec 065; the document reference is text + notes).
- New roles, role-assignment UI, or permission model changes.
- A separate count review queue or per-type queues.
- Pending-only or completed-items monitoring.
- A frontend unit-test runner (recorded governance gap; see research D15).
