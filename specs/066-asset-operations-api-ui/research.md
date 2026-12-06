# Research — Asset Operations API, Contracts, and UI

**Feature**: `066-asset-operations-api-ui` | **Date**: 2026-12-04
**Input**: [spec.md](spec.md), [plan.md](plan.md), [spec-065 use-case contracts](../../065-asset-operations-redesign/contracts/use-cases.md),
[spec-065 handoff](../../065-asset-operations-redesign/handoff.md), DEP-034, DEP-036.

All unknowns that blocked planning are resolved below. Each entry records the decision,
the evidence in the repository, and the alternatives that were rejected. No entry opens a
new domain rule; the domain rules remain owned by spec 065.

---

## D1 — Cross-type authorization: one shared read permission plus per-type filtering

**Problem.** The eight type-specific `View` policies authorize a row only when the
caller's code matches `AssetOperation.OperationType`. The shared operation list, the shared
review queue, and the generic detail shell are intentionally cross-type, but
`AuthorizationStartupValidator` requires a named policy on every `/api` endpoint and the
policy registry has no any-of/composite policy.

**Decision.** Add `AssetOperations.View` as an ordinary named policy (DEP-036). Use it on
the cross-type routes only. Every type-specific route keeps its exact `{Type}.{Action}`
policy. Shared queries filter rows server-side by the caller's real per-type permission:

- shared list → row included only when the caller holds `{Type}.View`;
- review queue → row included only when the caller holds `{Type}.Approve`;
- generic detail, journal links, operation history → the handler loads the row, resolves
  its type, and requires `{Type}.View` through `AssetOperationAuthorization` or
  `IIdentityService.AuthorizeAsync`.

The check uses the existing `IIdentityService` and fails closed. The shared permission is
added explicitly to `RolePermissionSeedData.GetAllPermissionCodes()` as
`Make("AssetOperations.View")`; the existing AUDITOR/VIEWER `.View` rule and the ASST_MGR
`AssetOperations.*` filter then grant it without new roles.

**Rejected.** Composite any-of policies (would require changing policy registration,
`AuthorizationStartupValidator`, and the permission reflection contract); reusing one
type's policy on the mixed screen (denies legitimate reviewers or leaks rows); trusting a
hidden navigation entry (the server is the sole authority).

**Evidence.** `src/Application/Common/Security/PermissionCodes.cs`,
`src/Infrastructure/Data/Seeds/RolePermissionSeedData.cs:313`,
`src/Web/Security/AuthorizationStartupValidator.cs`,
`src/Application/Assets/Operations/Common/AssetOperationAuthorization.cs`,
`src/Application/Assets/Operations/Queries/GetOperationById/GetOperationByIdQuery.cs:64`.

---

## D2 — Lifecycle routes live under each type group

**Problem.** `SubmitOperation`, `ApproveOperation`, `ReturnOperationForCorrection`,
`CancelOperation`, `ReverseOperation`, and the generic `ExecuteOperation` are type-agnostic
records protected only by `[Authorize]`; the actual `{Type}.{Action}` permission is
resolved from the loaded operation inside the handler.

**Decision.** Map the six lifecycle routes inside each of the eight type groups:
`POST /api/<TypeGroup>/{id}/submit|approve|return|cancel|reverse|execute`. Each route
declares the exact type policy, and the handler re-checks the loaded row. The generic
`ExecuteOperationCommand` is **not** published (see D10). Counts use `CompleteCount` for
`execute`; depreciation uses `PostDepreciation` (D11).

This keeps both authorization layers decisive and satisfies the startup validator without
touching policy infrastructure. The duplicated route mapping is a deliberate trade-off for
exact policies; it is eight small groups, not eight duplicated handlers.

**Rejected.** One shared `/api/AssetOperations/{id}/submit` route with
`AssetOperations.View` (the route check would pass for a user who may not act on the type);
a new composite policy per type (broader security-model change).

**Evidence.** `src/Application/Assets/Operations/Commands/*`,
`src/Application/Assets/Operations/Common/AssetOperationPermissions.cs`,
`src/Web/Security/AuthorizationStartupValidator.cs`.

---

## D3 — Shared operation list query

**Problem.** No query returns operations across types. The per-type list queries filter
only `search/status/from/to` (some add type filters) and cannot satisfy FR-029/FR-030 or
US6's asset/group/organizational-unit filters.

**Decision.** Add `GetAssetOperationsQuery`:

```text
Search? (operation number, reason, notes)
Type?                   Status?
FromDate?               ToDate?        (operation date)
AssetId?                AssetGroupId?
OrganizationalUnitId?   CreatedById?   ApprovedById?
Page = 1                PageSize = 20   (clamp 1..100)
```

It returns `PaginatedList<AssetOperationListResponse>` with operation number, type, status,
date, creator (id + login), approver (id + login), organizational unit, line count, and
last modified. Default sort is newest first by `OperationDate`, then `Id`.

Organizational unit is resolved from `AssetOperation.CreatedBy` → `User.DepartmentId`.
Because `CreatedBy` is a string and `User.Id` is an int, the query first resolves the user
ids for the requested unit and filters `CreatedBy` against the string keys; this avoids an
untranslatable cast per row. Asset and asset-group filters are composed as an `OR` of
`Any()` subqueries across the eight line tables, projecting `AssetOperationId` (and joining
`Assets` for `AssetGroupId`). The query is paged after filtering; no in-memory paging.

**Rejected.** Reusing one per-type query and merging in memory (breaks paging and
authorization); a denormalized asset/group column on `AssetOperations` (schema change and
duplication).

**Evidence.** `src/Application/Assets/*/Queries/Get*Query.cs`, domain line entities in
`src/Domain/Assets/Entities/`, `src/Application/Assets/Assets/Queries/GetAssets`.

---

## D4 — Shared review queue query

**Problem.** No query returns submitted operations across types, and submission time is not
a column on `AssetOperations`.

**Decision.** Add `GetReviewQueueQuery` with `Type?`, `Status?` (default `Submitted`),
`FromDate?`, `ToDate?`, `CreatedById?`, `OrganizationalUnitId?`, `Page`, `PageSize`.
Each row includes operation number, type, status, operation date, creator, submission time,
and organizational unit. Submission time is the latest `ApprovalHistory.DecisionAt` where
`DocumentType = "AssetOperation"`, `DocumentId = operation.Id`, `Action = Submit`.
Default sort is oldest submission first (a queue should surface the oldest waiting item),
then operation id.

Rows are filtered to types whose `{Type}.Approve` the caller holds, using a per-type
`IIdentityService.AuthorizeAsync` cache built once per request. The visible awaiting-decision
count is `TotalCount` from the same filtered query (FR-030).

**Rejected.** Reading approval history per row in a loop (N+1); using
`AssetOperation.ApprovedAt` (null before approval); using audit timestamps (not the
submission decision).

**Evidence.** `src/Application/Assets/Operations/Commands/SubmitOperation/SubmitOperationCommand.cs:88`,
`src/Domain/Security/Entities/ApprovalHistory.cs`.

---

## D5 — Generic detail, journal links, and approval history

**Decision.**

- `GET /api/AssetOperations/{id}` exposes the existing `GetOperationByIdQuery` header and
  derived processing indicator. Route policy `AssetOperations.View`; handler keeps its
  per-type `View` check.
- `GET /api/AssetOperations/{id}/journal-links` exposes `GetOperationJournalLinksQuery`.
  Change its attribute from `AssetRegistrations.View` to `[Authorize]` and enforce the
  loaded operation's `{Type}.View` in the handler (or map it per type). Route policy
  `AssetOperations.View`.
- `GET /api/AssetOperations/{id}/history` exposes a new `GetOperationHistoryQuery` over
  `ApprovalHistory` for `DocumentType = "AssetOperation"`, ordered by `DecisionAt`
  descending. It includes step, action, decision, decider login, decision time, required
  role/permission, reason, and evaluation snapshot (the snapshot is returned as a JSON
  string for display, not parsed on the client). Route policy `AssetOperations.View`;
  handler enforces per-type `View`.

Per-type detail screens continue to use the type-specific detail query for the type
header and paged lines; they reuse the generic history/journal-link routes so those
concerns have one implementation.

**Rejected.** Reusing `Documents.View`-gated generic endpoints (wrong permission and
different document model); adding history columns to `AssetOperations` (duplicates the
insert-only audit record).

**Evidence.** `src/Application/Documents/Queries/GetDocumentApprovals`,
`src/Application/Assets/JournalLinks/Queries/GetOperationJournalLinks`,
`src/Domain/Security/Entities/ApprovalHistory.cs`.

---

## D6 — Processing monitor: failed-only, filtered, paged, oldest first

**Current behavior.** `GetProcessingStatusQuery` returns an unpaged list of all
Approved+Executed operations whose derived state is Pending or NeedsIntervention, ordered
by operation id, and resolves each operation with a separate outbox call (N+1).

**Decision.** Extend the query with:

```text
FailedOnly = true       (default true)
Type?                   Stage?      Effect?
FromDate?               ToDate?     (operation date or last attempt date — choose operation date)
Page = 1                PageSize = 20 (clamp 1..100)
```

Filtering is server-side. `FailedOnly = false` returns retrying plus failed items for
diagnostics; the default is failed-only per FR-023. Ordering is oldest failed attempt
first: the minimum `LastAttemptAt` across stages whose state is `NeedsIntervention`, then
operation id. The response keeps `AssetOperationProcessingStatus` (stage/effect, state,
actual `LastAttemptAt`, stable code, safe Arabic message, trace id, retry count) unchanged.

The query continues to derive state through `IAssetOperationPostingMessage`. N+1 is
accepted only while measured under the FR-039 budget; if a 100-row page exceeds 1 s p95,
batch resolution by operation id is the first optimization (no schema change).

**Rejected.** A materialized processing-status table (violates Principle II and duplicates
outbox truth); filtering in the browser after loading all Approved+Executed operations
(breaks scale and hides failures outside the page).

**Evidence.** `src/Application/Assets/Operations/Queries/GetProcessingStatus/GetProcessingStatusQuery.cs`,
`src/Application/Assets/Operations/Common/AssetOperationPostingMessage.cs`,
`src/Application/Assets/Operations/Commands/ReDriveOperationProcessing`.

---

## D7 — Count start generates registered lines from the frozen scope

**Current behavior.** `StartCountCommand` validates scope, creates the operation and the
`AssetCount` header, and saves. It does not create lines.

**Decision.** In the same transaction, after inserting the count header, select active
assets in the frozen scope (`CountType = Comprehensive` → all active assets;
`Partial` → assets matching the supplied `LocationId` and/or `DepartmentId`), and insert
one `AssetCountLine` per asset with:

- `LineNumber` = stable 1-based sequence in asset-id order;
- `AssetId`, system location/employee/department/condition snapshot from the asset;
- `FoundState = NotExamined`, `IsMatch = null`;
- no counted-by/counted-at, no physical values, no discrepancy notes.

Insert in chunks (5,000 rows) inside one explicit transaction; `SaveChangesAsync` per
chunk so memory stays bounded. The count header, operation, and all lines commit together
or not at all. No line-count cap. The existing duplicate-asset rule continues to reject a
second line for the same asset.

**Rejected.** Generating lines lazily on first page view (scope could drift and the count
would not be reproducible); a background job (the count must be immediately markable and
the operation already waits on one transaction); a cap (violates FR-039/SC-008).

**Evidence.** `src/Application/Assets/Counts/Commands/StartCount/StartCountCommand.cs`,
`src/Application/Assets/Counts/Common/CountGuards.cs`,
`src/Domain/Assets/Entities/AssetCountLine.cs`, `src/Domain/Assets/Entities/Asset.cs`.

---

## D8 — Count-line spreadsheet import

**Decision.**

- Application defines `ICountLineSpreadsheetParser` with a parse method returning row
  values plus a row index and optional row version; it has no ClosedXML dependency.
- Infrastructure implements it with ClosedXML 0.102.1 (already centrally versioned) and
  registers it in `DependencyInjection`.
- Application defines `ImportCountLinesCommand(int AssetOperationId, byte[] Content,
  string FileName)` returning `Result<CountImportResult>`. Web accepts `IFormFile`
  (`.DisableAntiforgery()`, the existing documents-upload pattern), enforces ≤ 5 MB and
  ≤ 1,000 data rows, buffers to `byte[]`, and sends the command.
- The command loads the count, rejects a completed count (`CountAlreadyCompleted`), and
  validates every row before saving anything. Row errors are collected and thrown once as
  a FluentValidation `ValidationException` whose keys are canonical field paths
  (`rows.3.physicalLocationId`); `FieldPathCanonicalizer` normalizes the path.
- Existing generated lines are identified by `LineNumber` and updated only when their
  `RowVersion` matches (per-line optimistic concurrency). Blank `LineNumber`/`RowVersion`
  means a new unregistered-found line. A new line requires
  `UnregisteredDescription` and `PhysicalLocationId`; `CountObservation` remains the
  final authority.
- All valid changes are saved in one transaction. A single invalid row means zero writes.
- A template endpoint (`GET /api/AssetCounts/lines/import-template`, policy
  `AssetCounts.Prepare`) returns an `.xlsx` with the documented columns. The template
  carries `LineNumber` and `RowVersion` so exported existing lines round-trip safely.
- Import is a data-entry convenience, not a bypass: `RecordCountLine`/`UpdateCountLine`
  rules and `CountGuard.EnsureEditable` still apply, and the command calls the same
  validation helpers.

Columns: `LineNumber?`, `AssetCode?`, `UnregisteredDescription?`,
`ObservedSerialNumber?`, `PhysicalLocationId?`, `PhysicalEmployeeId?`,
`PhysicalDepartmentId?`, `PhysicalCondition?`, `FoundState`, `DiscrepancyNotes?`,
`RowVersion?` (base64).

**Rejected.** CSV only (no typed cells or versions); parsing in Web (business validation
in the delivery adapter); client-side parsing (cannot enforce the row limit or concurrency
reliably); partial saves (violates the spec's all-or-nothing import assumption).

**Evidence.** `ClosedXML` in `Directory.Packages.props`, `Documents` upload endpoints,
`FieldPathCanonicalizer`, `CountObservation`, `CountGuard`.

---

## D9 — Count line list filters

**Current behavior.** `GetCountLinesQuery` accepts only `(AssetOperationId, Page,
PageSize)`; page size is clamped to 1–200.

**Decision.** Add `Search?` (asset code/name, unregistered description, serial),
`FoundState?`, `IsMatch?`, `PhysicalLocationId?`, `AssetId?`. Default sort by `LineNumber`
ascending. Keep the page-size clamp and return `PaginatedList<CountLineResponse>`. The
query stays paged at the database; no full-set materialization.

**Rejected.** Browser-side filtering (loads 250,000 rows); separate endpoints per filter
(contract sprawl).

**Evidence.** `src/Application/Assets/Counts/Queries/GetCountLines/GetCountLinesQuery.cs`.

---

## D10 — Missing list queries and the generic execute defect

**Count list.** The legacy frontend hook calls `GET /api/AssetCounts?search&status&page`,
but no `GetCountsQuery` exists. Add `GetCountsQuery` returning the operation identity,
count type, scope label, snapshot time, found/not-found/unverifiable/not-examined totals,
review time, completion time, and row version. A count-specific list is needed because the
scope label and found-state totals are the columns users scan; the shared list remains the
cross-type view.

**Depreciation run list.** The legacy hook calls `GET /api/AssetDepreciation`, but only
`GetDepreciationRunQuery` (by id) and `GetDepreciationLinesQuery` exist. Add
`GetDepreciationRunsQuery` with `Search?`, `Status?`, `FiscalPeriodId?`, `FromDate?`,
`ToDate?`, `Page`, `PageSize`, returning run period, status, processed/line counts, total
amount, and row version. `FiscalPeriodId` replaces the legacy `fiscalYearId` filter
because the run is linked to the operation's fiscal period, not a year.

**Generic execute defect.** `ExecuteOperationCommand.HasLinesAsync` checks only
`AssetReceiptLines`; for other types it can pass without lines. Do **not** publish the
generic command. Each type route calls its own execute command, which has the correct
guards. Record the generic command as unpublished follow-up debt; do not silently fix it
as part of the endpoint work (that would change an existing use case without its own
tests and decision).

**Evidence.** `src/Application/Assets/Operations/Commands/ExecuteOperation/ExecuteOperationCommand.cs`,
`src/Application/Assets/Counts/Queries/GetCountById`, `src/Application/Assets/Depreciation/Queries`.

---

## D11 — Depreciation execute permission mismatch

`PostDepreciationCommand` is protected by `AssetDepreciation.Post`, not
`AssetDepreciation.Execute`. The execute route therefore uses `AssetDepreciation.Post`.
`AssetDepreciation.Execute` remains defined in `PermissionCodes` and the per-type mapping
but is unused by this surface. This is documented rather than silently widening
`Post` or changing the command's declared permission; a future change that makes the
command use `.Execute` must update the route policy and the permission seed together.

**Evidence.** `src/Application/Assets/Depreciation/Commands/PostDepreciation/PostDepreciationCommand.cs:1`,
`src/Application/Assets/Operations/Common/AssetOperationPermissions.cs`.

---

## D12 — Legacy surface removal and frontend compatibility

DEP-034 already authorizes the endpoint-surface reduction and the error-code contract
change. The legacy operation files (`AssetCounts.cs`, `AssetDepreciation.cs`,
`AssetDisposals.cs`, `AssetImpairments.cs`, `AssetRecognitions.cs`, `AssetRevaluations.cs`,
`AssetTransfers.cs`, `OpeningBalances.cs`) are gone from `src/Web/Endpoints/Assets/`; only
`AssetAttributes.cs`, `AssetGroups.cs`, `AssetReceipts.cs`, and `Assets.cs` remain.

**Decision.** Recreate the eight replacement groups plus the shared `AssetOperations`
group. Remove the frontend legacy imports, routes, hooks, and navigation entries for
`/assets/recognitions`, `/assets/improvements`, and `/assets/opening-balances`. Direct
navigation to a removed route must resolve to the SPA fallback or a real API 404; it must
never render a stale page as if the API returned data. The asset register, group, and
attribute journeys are untouched.

**Rejected.** Keeping a compatibility shim that maps legacy URLs to new screens (no legacy
data survives the re-baseline; a shim would preserve dead permission strings); leaving the
legacy navigation entries (FR-034 forbids it).

**Evidence.** `git show c4a87fe^:src/Web/Endpoints/Assets/...`, DEP-034,
`src/Web/ClientApp/src/app/routes.tsx`, `src/Web/ClientApp/src/layouts/navigation.ts`.

---

## D13 — Status, processing, and Arabic badge mapping

**Document statuses** map to the six `StatusBadge` roles:

| Domain status | Base role | Arabic label |
|---|---|---|
| Draft | `draft` | مسودة |
| Submitted | `pending` | مقدّم للمراجعة |
| Approved | `approved` | معتمد |
| Completed | `closed` | مكتمل |
| Cancelled | `closed` | ملغى |
| Reversed | `closed` | معكوس |

**Processing states** are a separate visual channel and never reuse the document badge:

| Processing state | Base role | Arabic label |
|---|---|---|
| Idle | `inactive` | لا يوجد ترحيل |
| Pending | `pending` | بانتظار الترحيل |
| NeedsIntervention | `closed` | فشل الترحيل — يحتاج تدخلاً |
| Complete | `approved` | تم الترحيل |

A failed stage also shows the stage/effect, stable code, safe Arabic message, trace id,
and `LastAttemptAt`. Color is never the only cue; every status has Arabic text. The stale
legacy count mapping (`Draft/InProgress/Completed/Reviewed`) is replaced by the six
lifecycle statuses above.

**Evidence.** `docs/ui-patterns.md` § StatusBadge, `src/Web/ClientApp/src/features/assets/shared/status.ts`,
`src/Web/ClientApp/src/features/assets/asset-counts/shared/status.ts`.

---

## D14 — Frontend data access and multipart

**Decision.** React Query hooks in each feature call the shared `@/shared/api` wrapper for
JSON. Types come from the regenerated `@/web-api-client` where available. For the count
line import, add a small `api.upload`/`FormData` helper (the wrapper currently sets JSON
`Content-Type` unconditionally) and a `download` helper for the template; both preserve the
shared error normalization (HTTP status, code, trace id, field paths). Do not hand-write
endpoint shapes that the generated client already provides; do not edit the generated
client by hand.

**Rejected.** Using raw `fetch` in a page (bypasses the shared error contract); adding a
second HTTP library.

**Evidence.** `src/Web/ClientApp/src/shared/api`, `src/Web/ClientApp/src/web-api-client.ts`,
`Documents` upload endpoint pattern.

---

## D15 — Frontend verification gap

The repository has no frontend unit-test runner (`package.json` has no `test` script and
no Vitest/Jest dependency). Principle XI requires frontend tests; AGENTS.md narrows
frontend verification for this repository, and DEP-029 records the unresolved governance
conflict. This plan follows the recorded override: `npm run lint`, `npm run build`,
`npm run design:check`, and Playwright browser acceptance. It does **not** add a runner
(that is a platform decision with its own decision record) and does **not** claim the gap
is closed. If implementation adopts a runner, record it as DEP-037 and add real component
tests before claiming Principle XI compliance.

**Evidence.** `src/Web/ClientApp/package.json`, DEP-029, AGENTS.md, constitution
Registered Exceptions #4.

---

## D16 — Error contract and field paths

All endpoints return `Result`/`Result<T>` through `ToProblemDetails()`; expected failures
use the existing `ErrorCodes` and `ErrorCategory`. `ValidationException` becomes a
`ValidationProblemDetails` dictionary keyed by canonicalized field paths; business and
conflict failures remain `ProblemDetails` with `code` and `traceId`. The import's row
errors use the same dictionary, with keys `rows.<index>.<field>`. The frontend binds those
keys to the matching row/cell, shows a form-level fallback, preserves input, and
distinguishes 401 (session recovery), 403 (denial), 404 (missing), 409 (conflict), and a
failed query (error state with retry) from empty data.

**Evidence.** `docs/error-handling.md`, `ResultExtensions`,
`ProblemDetailsExceptionHandler`, `FieldPathCanonicalizer`.

---

## D17 — Authorization startup constraints

`AuthorizationStartupValidator` fails startup when an `/api` endpoint has no named policy
(other than `/api/Users/login`), and a valid policy must contain `PermissionRequirement`
and `DenyAnonymousAuthorizationRequirement`. Consequently:

- every new route declares `.RequireAuthorization(PermissionCodes.X)`;
- no route relies on `[Authorize]` alone, even where the handler also checks;
- the generic detail/journal/history routes use `AssetOperations.View` and add the
  per-type check in the handler;
- the type routes use their exact type policies.

**Evidence.** `src/Web/Security/AuthorizationStartupValidator.cs`,
`src/Web/DependencyInjection.cs` policy registration.

---

## D18 — Performance and scale

Targets are inherited from FR-039 and spec 065 and are not re-chosen here. The design
choices that protect them:

- server-side paging and filtering everywhere (shared list, review queue, monitor, count
  lines, depreciation lines);
- page size 100 for line grids, 20 for document lists, clamped server-side;
- count start inserts in 5,000-row chunks inside one transaction;
- import is bounded to 1,000 rows / 5 MB, while total count size is uncapped;
- the monitor is bounded by failures, not estate size;
- N+1 resolution in the monitor is accepted pending measurement; batch resolution is the
  first optimization if p95 exceeds 1 s for a page;
- asset/group filters compose indexed `Any()` subqueries; no in-memory joins.

**Evidence.** spec 065 use-cases §12 service-level objectives, spec 066 FR-039/FR-040.

---

## D19 — Contract generation and endpoint identity

`src/Web/wwwroot/openapi/v1.json` is gitignored and is not produced by a normal build.
After endpoint changes:

1. `dotnet build src/Web/Web.csproj -p:OpenApiGenerateDocumentsOnBuild=true`
2. `npm run generate-api` (from `src/Web/ClientApp`)

Every new endpoint gets an explicit `.WithName("...")` so the generated client has a
stable operation identity (Principle IX). The generated `web-api-client.ts` is committed;
it is never hand-edited. `npm start`/`npm run build` auto-run `generate-api`, so a fresh
clone needs step 1 first.

**Evidence.** AGENTS.md "API Client Codegen", `src/Web/ClientApp/package.json`.

---

## D20 — Test strategy and evidence

- **Unit** (`tests/Application.UnitTests/Assets`): shared-list/review-queue filtering and
  paging rules, count line generation selection and numbering, import row validation, count
  line filter composition, monitor ordering/filtering, and the depreciation/count list
  queries.
- **Functional** (`tests/Application.FunctionalTests/Assets`): authorization row filtering
  with real permissions, count start transaction/line count, import all-or-nothing and
  per-line concurrency, review-before-complete, completed-count immutability, monitor
  failed-only/oldest-first, re-drive no-duplicate-effect, and journal-link/history
  per-type denial.
- **Browser acceptance** (`tests/Web.AcceptanceTests`): six agreed journeys — login/access,
  create/edit draft, submit/review, execute/history, failed-posting re-drive, count
  review/completion — with visible assertions, not placeholders.

**Evidence.** existing `tests/Application.FunctionalTests/Assets`, `tests/Web.AcceptanceTests`,
`PlaywrightSetup`, `TestApp`/`AssetTestFixtures` identity constraints in AGENTS.md.
