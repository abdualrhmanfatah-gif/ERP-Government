# Quickstart — Asset Operations API and UI

**Feature**: `066-asset-operations-api-ui` | **Date**: 2026-12-04
**Purpose**: run and validate the delivered contracts and Arabic UI end to end.

This is a validation guide, not an implementation guide. Contract details are in
[contracts/operations-api.md](contracts/operations-api.md) and
[contracts/ui.md](contracts/ui.md); DTOs and filters are in
[data-model.md](data-model.md). Read those instead of re-deriving shapes here.

---

## 1. Prerequisites

| Requirement | Notes |
|---|---|
| .NET 10 SDK | pinned by `global.json`; `dotnet --version` must satisfy it |
| Node.js + npm | for `src/Web/ClientApp` |
| Docker Desktop | required by Aspire and by every functional/acceptance test (SQL Server container) |
| Global `dotnet-ef` | only needed for EF work; not required to run the app |
| Chromium | installed by Playwright for browser acceptance |
| PowerShell 7 | the scripts under `.specify/scripts/powershell` and `scripts/` are PowerShell |

The local SQL Express database used by `dotnet ef` is **not** the Aspire container database.
This feature needs no migration, so no EF command is required.

---

## 2. Build

From the repository root:

```powershell
dotnet build
```

Warnings are errors (`TreatWarningsAsErrors`), so a clean build is part of done. If the
build fails on an unrelated project, fix the cause; do not silence it.

---

## 3. Regenerate the API contract and client

The OpenAPI document is gitignored and is **not** produced by a normal build:

```powershell
dotnet build src\Web\Web.csproj -p:OpenApiGenerateDocumentsOnBuild=true
```

Then, from `src\Web\ClientApp`:

```powershell
npm install
npm run generate-api
```

This writes `src\Web\ClientApp\src\web-api-client.ts`, which is generated and committed —
never hand-edit it. `npm start` and `npm run build` re-run `generate-api`, so a fresh clone
must run the OpenAPI build first or those commands fail.

Confirm the new operations surface is present in the generated client (search, do not read
the whole file):

```powershell
Select-String -Path src\Web\ClientApp\src\web-api-client.ts -Pattern "AssetOperations|AssetRegistrations|AssetCounts" | Select-Object -First 5
```

---

## 4. Run the application

```powershell
dotnet run --project src\AppHost
```

Aspire starts the SQL Server container, applies migrations, seeds data (including the
additive `AssetOperations.View` permission), starts the API, and serves the SPA. Open the
Aspire dashboard URL, then the web frontend URL it prints.

**Startup gate**: if an `/api` endpoint is missing a named permission policy,
`AuthorizationStartupValidator` fails startup. A successful start is evidence that the new
routes all declare a policy containing `PermissionRequirement` and
`DenyAnonymousAuthorizationRequirement`.

---

## 5. Automated tests

Run the whole suite (Docker must be running):

```powershell
dotnet test
```

Targeted runs:

```powershell
# unit rules for the new shared list, queue, monitor, count generation/import
dotnet test tests\Application.UnitTests --filter "FullyQualifiedName~Assets"

# functional authorization, row filtering, count transaction, monitor, re-drive
dotnet test tests\Application.FunctionalTests --filter "FullyQualifiedName~Assets"

# browser acceptance (Reqnroll + Playwright)
dotnet test tests\Web.AcceptanceTests
```

Frontend gates (from `src\Web\ClientApp`):

```powershell
npm run lint
npm run build
npm run design:check
```

`design:check` lints `DESIGN.md`, checks the token diff, and runs the typography guard.
There is **no frontend unit-test runner** in this repository; that gap is recorded in
research D15 and DEP-029, and browser acceptance plus these gates are the agreed
verification for this feature.

---

## 6. Manual verification

Sign in with a user that holds the prepare/review/execute permissions for the types you
want to exercise. Use Arabic RTL throughout; switch light/dark mode and re-check each
screen.

### 6.1 Login and access

1. Open `/assets/operations`.
2. Expect the Arabic list with filter bar, paged grid, and no English labels.
3. Sign in as a user without `AssetOperations.View` and open the same URL.
4. Expect a denied state, **not** a session-expired redirect; the API returns 403.

### 6.2 Create, edit, and submit a draft

1. Open `/assets/receipts/create`; submit with the mandatory location empty.
2. Expect a field error bound to **الموقع** and no saved document.
3. Fill the header and one line; save; expect a unique `ASOP-0000NN` number and **مسودة**.
4. Reopen `/assets/receipts/{id}`; expect the same header, lines, and version.
5. Submit; expect **مقدّم للمراجعة** and appearance in the review queue.
6. Open the same draft in two sessions, save stale in one; expect a 409 conflict, preserved
   input, and a reload action.

### 6.3 Review and decide

1. Open `/assets/operations/review`; expect submitted rows across types, oldest first, and
   the awaiting-decision count in the header.
2. Approve one; expect **معتمد** and decision metadata in **السجل**.
3. Return another with a reason; expect **مسودة** and the reason in **السجل**.
4. Try returning without a reason; expect a field error.
5. As the creator, try approving your own submission; expect a separation-of-duties 403
   message.
6. Approve and return the same operation from two sessions; expect exactly one winner and a
   conflict on the other.

### 6.4 Execute and inspect history

1. Execute an approved financial operation; expect a **بانتظار الترحيل** processing badge
   while the document stays **معتمد**.
2. Refresh after confirmation; expect **مكتمل**, completion time, a journal link in
   **القيود**, and the effect in the asset's **سجل الحركات**.
3. Execute a multi-effect operation with one confirmation outstanding; expect it not to show
   **مكتمل** and the outstanding effect to remain visible.
4. Reverse a completed operation; expect a new linked operation and the original still
   visible. Reversing a reversal or an already reversed operation is refused.
5. Cancel an approved operation whose posting has started; expect refusal with the
   posting-in-progress message.

### 6.5 Failed posting and re-drive

1. Open `/assets/operations/processing`; expect failed items only, oldest failed attempt
   first, with type/stage/effect/date filters.
2. Open a failed item; expect the affected stage and effect, stable code, safe Arabic
   message, trace id, and actual last-attempt time — and no raw exception text.
3. Re-drive from the monitor and from the detail; expect only the failed stage to reset, the
   visible state to update after retry, and no second journal entry.
4. Re-drive a non-failed or missing target; expect a stable refusal and no reset.

### 6.6 Count review and completion

1. Open `/assets/counts/create`, choose a scope, and start; expect a frozen scope label,
   snapshot time, and generated registered lines.
2. Mark a line found, mark another not found, and add an unregistered-found line without a
   location; expect a field error and no invented system data.
3. Download the import template; upload a batch with one bad row; expect row errors keyed by
   row/field and zero saved rows.
4. Try completing before review; expect **يجب مراجعة الجرد قبل الإكمال** and the count stays
   open.
5. Review the count; expect reviewer and time recorded without a new document status.
6. Complete it; expect **مكتمل** and a read-only workspace. Later edits are refused.
7. Open a count with a large line set; expect paged lines with filters, no truncation, and a
   page load under the 1 s p95 target.

### 6.7 Read-only browsing and asset history

1. As a read-only user, filter the shared list by type, status, date, asset/group,
   organizational unit, creator, and approver; expect server-side filtering and newest-first
   default sort.
2. Open an operation; expect header, type data, paged lines, status, processing indicator,
   journal links, and only permitted actions.
3. Open `/assets/{id}` → **سجل الحركات** with a past **كما في تاريخ**; expect every touching
   operation, including reversed originals and reversals, plus the derived carrying value.

### 6.8 Removed legacy routes

1. Navigate directly to `/assets/recognitions`, `/assets/improvements`, and
   `/assets/opening-balances`.
2. Expect the SPA fallback or a working screen — never stale page markup and never a call to
   a removed endpoint.
3. Confirm the navigation no longer lists those entries, and the Network tab shows no 404
   storm from removed operation APIs during normal journeys.

### 6.9 Token and theme checks

1. Inspect a list, form, and detail in light and dark mode; expect correct contrast, status
   colors, focus rings, and Arabic labels.
2. Confirm no hardcoded colors/spacing and no overridden typography roles were introduced
   (`npm run design:check` must pass).

---

## 7. Expected results

| Check | Expected |
|---|---|
| `dotnet build` | clean, zero warnings |
| Startup | API + SPA start; no authorization-validator failure |
| `GET /api/AssetOperations` as a one-type user | only that type's rows |
| `GET /api/AssetOperations/review-queue` | only types the caller can approve |
| Generic detail for an unreadable type | 403, no body data |
| Count start | one transaction; header + all generated lines, or nothing |
| Count import with one bad row | 400 `ValidationProblemDetails`, zero writes |
| Complete without review | 400 with `Assets.CountReviewRequired` |
| Monitor default | failed only, oldest first |
| Re-drive | failed stage reset only; no duplicate entry |
| Removed legacy path | SPA fallback or working screen, never fake data |
| Frontend gates | `lint`, `build`, `design:check` pass |

---

## 8. Troubleshooting

| Symptom | Cause / action |
|---|---|
| `generate-api` fails on a fresh clone | run the OpenAPI build in §3 first; `v1.json` is gitignored |
| Startup fails in `AuthorizationStartupValidator` | a new route is missing `.RequireAuthorization(PermissionCodes.X)` |
| User sees no rows despite the shared permission | expected: rows are filtered by the caller's per-type `View`/`Approve` |
| Count start slow on a large estate | expected: chunked insert inside one transaction; check the 5,000-row batch and the transaction boundary |
| Re-drive does not clear the state | the target may be missing, ambiguous, or not failed; the response carries the stable code |
| Monitor shows nothing | default is failed-only; toggle **عرض المتعثرات فقط** off for pending items |
| `npm start` fails | run the OpenAPI build and `npm run generate-api` first |
| Docker errors in tests | start Docker Desktop; Aspire and functional/acceptance tests need it |
