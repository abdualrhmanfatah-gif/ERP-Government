---
description: "Task list for Asset Operations API, Contracts, and User Interface"
---

# Tasks: Asset Operations API, Contracts, and User Interface

**Input**: Design documents from `/specs/066-asset-operations-api-ui/`

**Prerequisites**: `plan.md`, `spec.md`, `research.md`, `data-model.md`, `contracts/operations-api.md`, `contracts/ui.md`, `quickstart.md`

**Tests**: Included. The feature specification makes browser acceptance mandatory (FR-036) and the constitution requires unit/functional coverage for new financial and authorization behavior (Principle XI). Backend tests are written per story; the repository has no frontend unit-test runner, so frontend verification is lint/build/`design:check` plus Playwright acceptance (research D15, DEP-029).

**Organization**: Tasks are grouped by user story so each story delivers an independently testable increment. Story order follows spec priority: US1 and US2 are P1, US3–US5 are P2, US6 is P3.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: Can run in parallel (different files, no dependency on an incomplete task)
- **[Story]**: `[US1]`…`[US6]`, matching `spec.md`
- Every task names exact repository-relative file paths.

## Path Conventions

- Backend: `src/Application/`, `src/Infrastructure/`, `src/Web/`
- Frontend: `src/Web/ClientApp/src/`
- Tests: `tests/Application.UnitTests/`, `tests/Application.FunctionalTests/`, `tests/Web.AcceptanceTests/`

---

## Phase 1: Setup (Shared Security and Frontend Foundation)

**Purpose**: Add the one new permission and the shared frontend primitives every story imports.

- [X] T001 [P] Add `AssetOperationsView = "AssetOperations.View"` to `src/Application/Common/Security/PermissionCodes.cs` and append `Make("AssetOperations.View")` to `GetAllPermissionCodes()` in `src/Infrastructure/Data/Seeds/RolePermissionSeedData.cs`; confirm the existing AUDITOR/VIEWER `.View` rule and ASST_MGR `AssetOperations.*` filter grant it without new roles.
- [X] T002 [P] Create `src/Web/ClientApp/src/features/assets/shared/status.ts` with the canonical document-status and processing-state maps from `contracts/ui.md` §4; delete the stale `src/Web/ClientApp/src/features/assets/asset-counts/shared/status.ts` mapping and re-export from the shared module where imported.
- [X] T003 [P] Add multipart `upload` and binary `download` helpers to `src/Web/ClientApp/src/shared/api/index.ts` that reuse `apiFetch` so errors still normalize to `ApiError` with `status`, `code`, `traceId`, and field `errors`; export from `src/Web/ClientApp/src/shared/api/index.ts`.

---

## Phase 2: Foundational (Blocking Prerequisites)

**Purpose**: Shared Application/Web seams used by more than one story. No user-story work starts until these exist.

**CRITICAL**: Complete before Phase 3.

- [X] T004 [P] Add `src/Application/Assets/Operations/Common/AssetOperationAccessFilter.cs`: a per-request cache of `IIdentityService.AuthorizeAsync(userId, AssetOperationPermissions.For(type, action))` per `AssetOperationType`, fail-closed on error, used by the shared list, review queue, and generic detail handlers.
- [X] T005 [P] Add `src/Web/Endpoints/Assets/AssetOperationRequests.cs` with the shared body records `SubmitOperationRequest(byte[] RowVersion)`, `ApproveOperationRequest(byte[] RowVersion, string? Comments)`, `ReturnOperationRequest(byte[] RowVersion, string Reason)`, `CancelOperationRequest(byte[] RowVersion, string Reason)`, `ReverseOperationRequest(byte[] RowVersion, DateOnly EffectiveDate, string Reason)`, and `ReverseOperationResponse(int AssetOperationId)`.
- [X] T006 [P] Add `tests/Application.FunctionalTests/Security/AssetOperationsPermissionTests.cs` asserting `AssetOperations.View` is seeded idempotently, granted through the existing role rules, and resolvable as a named policy containing `PermissionRequirement` and `DenyAnonymousAuthorizationRequirement`.

**Checkpoint**: Permission and shared seams ready; stories can proceed.

---

## Phase 3: User Story 1 — Prepare, save, and submit an operation (Priority: P1) — MVP

**Goal**: Every operation type is reachable through a list, a create/edit screen, and a submit action that saves and reopens drafts without loss.

**Independent Test**: Create a receipt draft with one line, omit the mandatory location, observe the field error, correct it, save, reopen, and submit; the document keeps its header, lines, and version and reaches `Submitted`.

### Tests for User Story 1

- [ ] T007 [P] [US1] Write `tests/Application.FunctionalTests/Assets/Operations/OperationPreparationApiTests.cs`: create draft of each type through its route, add a line, reopen and compare header/lines/`rowVersion`, submit a lined draft, reject submit with no lines for a lines-required type, reject a stale `rowVersion` with 409, and deny a caller without `{Type}.Prepare`.

### Backend for User Story 1

- [ ] T008 [P] [US1] Extend `src/Web/Endpoints/Assets/AssetReceipts.cs`: add `POST /{id}/submit` bound to `SubmitOperationRequest` → `SubmitOperationCommand` with policy `AssetReceipts.Submit`, `.Produces`, and `.WithName("AssetReceipts_Submit")`; add explicit `.WithName(...)` to every existing route.
- [ ] T009 [P] [US1] Create `src/Web/Endpoints/Assets/AssetRegistrations.cs`: `GET /` (`GetRegistrationsQuery`), `GET /{id}` (`GetRegistrationByIdQuery`), `POST /` (`CreateRegistrationCommand`, 201), `POST /{id}/lines` (`AddRegistrationLineCommand`, 201), `POST /{id}/submit`; policies `AssetRegistrations.View`/`Prepare`/`Submit`; all routes `.Produces` + `.WithName("AssetRegistrations_*")`.
- [ ] T010 [P] [US1] Create `src/Web/Endpoints/Assets/AssetTransfers.cs`: `GET /`, `GET /{id}`, `POST /` (`CreateTransferCommand`, 201), `PUT /{id}` (`UpdateTransferCommand`), `POST /{id}/submit`; policies `AssetTransfers.View`/`Prepare`/`Submit`; `.WithName("AssetTransfers_*")`.
- [ ] T011 [P] [US1] Create `src/Web/Endpoints/Assets/AssetDisposals.cs`: `GET /`, `GET /{id}`, `POST /` (`CreateDisposalCommand`, 201), `POST /{id}/submit`; policies `AssetDisposals.View`/`Prepare`/`Submit`; `.WithName("AssetDisposals_*")`.
- [ ] T012 [P] [US1] Create `src/Web/Endpoints/Assets/AssetRevaluations.cs`: `GET /`, `GET /{id}`, `POST /` (`CreateRevaluationCommand`, 201), `POST /{id}/lines` (`AddRevaluationLineCommand`, 201), `POST /{id}/submit`; policies `AssetRevaluations.View`/`Prepare`/`Submit`; `.WithName("AssetRevaluations_*")`.
- [ ] T013 [P] [US1] Create `src/Web/Endpoints/Assets/AssetImpairments.cs`: `GET /`, `GET /{id}`, `POST /` (`CreateImpairmentCommand`, 201), `POST /{id}/lines` (`AddImpairmentLineCommand`, 201), `POST /{id}/submit`; policies `AssetImpairments.View`/`Prepare`/`Submit`; `.WithName("AssetImpairments_*")`.
- [ ] T014 [US1] Add `src/Application/Assets/Depreciation/Queries/GetDepreciationRuns/GetDepreciationRunsQuery.cs` with `Search?`, `Status?`, `FiscalPeriodId?`, `FromDate?`, `ToDate?`, `Page`, `PageSize`, returning `PaginatedList<DepreciationRunListResponse>` per `data-model.md` §3.2.
- [ ] T015 [US1] Create `src/Web/Endpoints/Assets/AssetDepreciation.cs` (depends on T014): `GET /` (`GetDepreciationRunsQuery`), `GET /{id}` (`GetDepreciationRunQuery`), `GET /{id}/lines` (`GetDepreciationLinesQuery`), `GET /schedules/asset/{assetId}` (`GetDepreciationScheduleQuery`), `POST /` (`RunDepreciationCommand`), `POST /preview` (`PreviewDepreciationCommand`), `POST /{id}/submit`; policies `AssetDepreciation.View`/`Run`/`Submit`; `.WithName("AssetDepreciation_*")`.
- [ ] T016 [P] [US1] Create `src/Web/Endpoints/Assets/AssetCounts.cs` with only `GET /{id}` (`GetCountByIdQuery`), `GET /{id}/lines` (`GetCountLinesQuery`), `POST /` (`StartCountCommand`, 201), `POST /{id}/submit`; policies `AssetCounts.View`/`Prepare`/`Submit`; list/review/complete/import routes are added in US5; `.WithName("AssetCounts_*")`.
- [ ] T017 [US1] Regenerate the contract after US1 routes: run `dotnet build src\Web\Web.csproj -p:OpenApiGenerateDocumentsOnBuild=true`, then `npm run generate-api` in `src/Web/ClientApp`, and confirm `src/Web/ClientApp/src/web-api-client.ts` exposes the new type groups.

### Frontend for User Story 1

- [ ] T018 [P] [US1] Build the receipts feature under `src/Web/ClientApp/src/features/assets/asset-receipts/`: `hooks/useReceipts.ts`, `pages/ReceiptsListPage.tsx`, `ReceiptCreatePage.tsx`, `ReceiptDetailPage.tsx`; use `@/shared/api`, the shared `StatusBadge` mapping, `Page`/`FilterBar`/`DataGrid`, and the Arabic labels in `contracts/ui.md` §3.5–3.6.
- [ ] T019 [P] [US1] Build the registrations feature under `src/Web/ClientApp/src/features/assets/asset-registrations/` with the same file shape as T018, including the line editor fields from `contracts/ui.md` §3.6.
- [ ] T020 [P] [US1] Rewrite `src/Web/ClientApp/src/features/assets/asset-transactions/transfers/` to the new endpoints and contract: hooks, list, create/edit tri-state destination editor, detail with paged lines and document status.
- [ ] T021 [P] [US1] Rewrite `src/Web/ClientApp/src/features/assets/asset-transactions/disposals/`: hooks, list, create/detail with decision reference, method, proceeds, cost, recipient, exclusion reference, and paged lines.
- [ ] T022 [P] [US1] Rewrite `src/Web/ClientApp/src/features/assets/asset-transactions/revaluations/`: hooks, list, create/detail with group, measurement basis, accumulated treatment, appraiser/report, and new-value line editor.
- [ ] T023 [P] [US1] Rewrite `src/Web/ClientApp/src/features/assets/asset-transactions/impairments/`: hooks, list, create/detail with action, assessment basis, assessor/report, and impairment line editor.
- [ ] T024 [P] [US1] Rewrite `src/Web/ClientApp/src/features/assets/asset-depreciation/`: hooks for list/detail/lines/preview/run, list page, run page (preview before run), detail page; use `GetDepreciationRunsQuery` and never compute amounts client-side.
- [ ] T025 [P] [US1] Rewrite `src/Web/ClientApp/src/features/assets/asset-counts/`: hooks, `CountsListPage.tsx` (list route deferred to US5), `CountCreatePage.tsx`, and `CountDetailPage.tsx` shell showing header, scope, snapshot, and paged lines; line entry/import/review/complete are added in US5.
- [ ] T026 [US1] Wire the eight type route families in `src/Web/ClientApp/src/app/routes.tsx` using the `contracts/ui.md` §1.2–1.9 paths and `requiredPermission` values (`.Prepare` for create/edit, `.Run` for the depreciation run), and remove the legacy imports for recognitions/improvements/opening-balances.
- [ ] T027 [US1] Add `tests/Web.AcceptanceTests/Features/AssetOperations/PrepareOperation.feature` plus `StepDefinitions/AssetOperations/PrepareOperationSteps.cs` and `Pages/Assets/OperationFormPage.cs` asserting the T007 independent test in Arabic RTL.

**Checkpoint**: All eight types can be created, saved, reopened, and submitted; US1 is independently verifiable.

---

## Phase 4: User Story 2 — Review a submitted operation and decide (Priority: P1)

**Goal**: One shared review queue lists submitted operations across types; reviewers approve or return with a recorded reason, with server-enforced separation of duties.

**Independent Test**: Submit two operations of different types, open the shared queue, approve one and return the other with a reason; the queue shows only permitted types, the decision metadata and reason appear in history, and the creator cannot approve.

### Tests for User Story 2

- [ ] T028 [P] [US2] Write `tests/Application.FunctionalTests/Assets/Operations/ReviewQueueApiTests.cs`: queue includes only types the caller can approve, orders oldest submission first, filters by type/date/unit, records approval metadata, requires a return reason, rejects creator self-approval, and lets exactly one of two concurrent decisions win.

### Backend for User Story 2

- [ ] T029 [US2] Add `src/Application/Assets/Operations/Queries/GetReviewQueue/GetReviewQueueQuery.cs` per `data-model.md` §3.3: `Type?`, `Status = Submitted`, dates, `CreatedById?`, `OrganizationalUnitId?`, paging; submission time = latest `ApprovalHistory` `Submit` decision; filter by `{Type}.Approve` through T004.
- [ ] T030 [US2] Add `src/Application/Assets/Operations/Queries/GetOperationHistory/GetOperationHistoryQuery.cs` returning `OperationHistoryItemResponse` ordered by `DecisionAt` descending, enforcing the loaded operation's `{Type}.View`.
- [ ] T031 [US2] Create `src/Web/Endpoints/Assets/AssetOperations.cs` with `GET /api/AssetOperations/review-queue` (`AssetOperations.View`) and `GET /api/AssetOperations/{id}/history` (`AssetOperations.View`); `.WithName("AssetOperations_GetReviewQueue")` / `"AssetOperations_GetHistory"`.
- [ ] T032 [P] [US2] Add `POST /{id}/approve`, `POST /{id}/return`, `POST /{id}/cancel` to `src/Web/Endpoints/Assets/AssetReceipts.cs` using T005 bodies → `ApproveOperationCommand` / `ReturnOperationForCorrectionCommand` / `CancelOperationCommand`; policies `AssetReceipts.Approve` / `.ReturnForCorrection` / `.Cancel`.
- [ ] T033 [P] [US2] Add the same three routes to `src/Web/Endpoints/Assets/AssetRegistrations.cs` with `AssetRegistrations.*` policies.
- [ ] T034 [P] [US2] Add the same three routes to `src/Web/Endpoints/Assets/AssetTransfers.cs` with `AssetTransfers.*` policies.
- [ ] T035 [P] [US2] Add the same three routes to `src/Web/Endpoints/Assets/AssetDisposals.cs` with `AssetDisposals.*` policies.
- [ ] T036 [P] [US2] Add the same three routes to `src/Web/Endpoints/Assets/AssetRevaluations.cs` with `AssetRevaluations.*` policies.
- [ ] T037 [P] [US2] Add the same three routes to `src/Web/Endpoints/Assets/AssetImpairments.cs` with `AssetImpairments.*` policies.
- [ ] T038 [P] [US2] Add the same three routes to `src/Web/Endpoints/Assets/AssetDepreciation.cs` with `AssetDepreciation.*` policies.
- [ ] T039 [P] [US2] Add the same three routes to `src/Web/Endpoints/Assets/AssetCounts.cs` with `AssetCounts.*` policies.
- [ ] T040 [US2] Add `tests/Application.UnitTests/Assets/Operations/ReviewQueueQueryTests.cs` covering type permission filtering, submission-time projection, default `Submitted` status, oldest-first ordering, and unit filtering.
- [ ] T041 [US2] Regenerate OpenAPI and the client (`dotnet build src\Web\Web.csproj -p:OpenApiGenerateDocumentsOnBuild=true`; `npm run generate-api`).

### Frontend for User Story 2

- [ ] T042 [US2] Build the review queue page at `src/Web/ClientApp/src/features/assets/operations/pages/ReviewQueuePage.tsx` with `hooks/useReviewQueue.ts`: filters type/status/date/unit, oldest-first grid, awaiting-decision count in the header, Arabic labels from `contracts/ui.md` §3.2.
- [ ] T043 [US2] Add shared review dialogs in `src/Web/ClientApp/src/features/assets/operations/components/ApproveDialog.tsx` and `ReturnDialog.tsx` (reason mandatory, field error bound, 403 denial vs 409 conflict handling) and reuse them in the generic and type detail pages.
- [ ] T044 [US2] Wire `/assets/operations/review` in `src/Web/ClientApp/src/app/routes.tsx` with `requiredPermission: 'AssetOperations.View'`.
- [ ] T045 [US2] Add `tests/Web.AcceptanceTests/Features/AssetOperations/ReviewOperation.feature` with steps asserting queue visibility, approval metadata, return reason in history, missing-reason field error, and creator self-approval refusal.

**Checkpoint**: US1 and US2 both work independently; approvals unblock execution.

---

## Phase 5: User Story 3 — Execute approved work and inspect the result (Priority: P2)

**Goal**: Approved operations execute through their type-specific command, stay approved while posting is pending, become completed only after confirmation, and expose history and journal links.

**Independent Test**: Approve a financially effective operation, execute it, see awaiting-posting while the document stays approved, wait for confirmation, then verify completion, journal link, and asset history; reversal creates a linked operation and refuses double reversal.

### Tests for User Story 3

- [ ] T046 [P] [US3] Write `tests/Application.FunctionalTests/Assets/Operations/ExecutionApiTests.cs`: execute each type through its route, assert approval→pending→completed, multi-effect partial confirmation not completed, reversal creates a linked operation, double reversal refused, and concurrent cancel/execute has exactly one winner with no ledger entry for the cancelled side.

### Backend for User Story 3

- [ ] T047 [US3] Extend `src/Web/Endpoints/Assets/AssetOperations.cs` with `GET /api/AssetOperations/{id}` (`GetOperationByIdQuery`, `AssetOperations.View`, handler per-type check) and `GET /api/AssetOperations/{id}/journal-links`; change `src/Application/Assets/JournalLinks/Queries/GetOperationJournalLinks/GetOperationJournalLinksQuery.cs` from the fixed `AssetRegistrations.View` attribute to bare `[Authorize]` with per-type `View` enforcement in the handler.
- [ ] T048 [P] [US3] Add `POST /{id}/execute` (`ExecuteReceiptCommand`) and `POST /{id}/reverse` (`ReverseOperationCommand`, 201 `ReverseOperationResponse`) to `src/Web/Endpoints/Assets/AssetReceipts.cs` with `AssetReceipts.Execute` / `.Reverse`.
- [ ] T049 [P] [US3] Add execute (`ExecuteRegistrationCommand`) and reverse to `src/Web/Endpoints/Assets/AssetRegistrations.cs`.
- [ ] T050 [P] [US3] Add execute (`ExecuteTransferCommand`) and reverse to `src/Web/Endpoints/Assets/AssetTransfers.cs`.
- [ ] T051 [P] [US3] Add execute (`ExecuteDisposalCommand`) and reverse to `src/Web/Endpoints/Assets/AssetDisposals.cs`.
- [ ] T052 [P] [US3] Add execute (`ExecuteRevaluationCommand`) and reverse to `src/Web/Endpoints/Assets/AssetRevaluations.cs`.
- [ ] T053 [P] [US3] Add execute (`ExecuteImpairmentCommand`) and reverse to `src/Web/Endpoints/Assets/AssetImpairments.cs`.
- [ ] T054 [P] [US3] Add execute (`PostDepreciationCommand`, policy `AssetDepreciation.Post`) and reverse to `src/Web/Endpoints/Assets/AssetDepreciation.cs`.
- [ ] T055 [US3] Add only `POST /{id}/reverse` to `src/Web/Endpoints/Assets/AssetCounts.cs`; count execution (`CompleteCountCommand`) is added in US5 (T079).
- [ ] T056 [US3] Add `tests/Application.UnitTests/Assets/JournalLinks/JournalLinkAuthorizationTests.cs` and `tests/Application.UnitTests/Assets/Operations/OperationHistoryQueryTests.cs` covering per-type journal-link denial and history ordering.
- [ ] T057 [US3] Regenerate OpenAPI (`src/Web/wwwroot/openapi/v1.json`) and the committed client (`src/Web/ClientApp/src/web-api-client.ts`); confirm the execute/reverse routes appear.

### Frontend for User Story 3

- [ ] T058 [US3] Build `src/Web/ClientApp/src/features/assets/operations/pages/OperationDetailPage.tsx` and `hooks/useOperationDetail.ts`: header, separate document and processing badges, summary card, and tabs للسطور/الترحيل/القيود/السجل; the lines tab links to the type detail.
- [ ] T059 [US3] Add lifecycle action controls and panels in `src/Web/ClientApp/src/features/assets/operations/components/`: `ExecuteButton`, `ReverseDialog`, `CancelDialog`, `JournalLinksPanel`, `HistoryPanel`; enforce status + permission availability per `contracts/ui.md` §5.
- [ ] T060 [US3] Wire `/assets/operations/:id` in `src/Web/ClientApp/src/app/routes.tsx` with `requiredPermission: 'AssetOperations.View'`.
- [ ] T061 [US3] Add `tests/Web.AcceptanceTests/Features/AssetOperations/ExecuteOperation.feature` with steps asserting awaiting-posting, completed-after-confirmation, journal link, asset history, and reversal refusal.

**Checkpoint**: US3 delivers truthful execution state and reversal behavior.

---

## Phase 6: User Story 4 — Investigate and re-drive a failed posting (Priority: P2)

**Goal**: A failed-only monitor shows the affected stage/effect, safe code/message/trace/last attempt, and re-drives only the failed stage.

**Independent Test**: Force a confirmation failure, open the monitor, verify the failed stage details and ordering, re-drive, and confirm the state updates without a second journal entry.

### Tests for User Story 4

- [ ] T062 [P] [US4] Write `tests/Application.FunctionalTests/Assets/Operations/ProcessingMonitorApiTests.cs`: default failed-only, oldest-failed-first ordering, type/stage/effect/date filters, paging, re-drive resets only the failed stage, non-failed/missing/ambiguous targets refused, no duplicate entry.

### Backend for User Story 4

- [ ] T063 [US4] Extend `src/Application/Assets/Operations/Queries/GetProcessingStatus/GetProcessingStatusQuery.cs` with `FailedOnly = true`, `Type?`, `Stage?`, `Effect?`, `FromDate?`, `ToDate?`, `Page`, `PageSize`; order by oldest `NeedsIntervention` attempt then id; return `PaginatedList<ProcessingStatusItem>`; keep derivation through `IAssetOperationPostingMessage`.
- [ ] T064 [US4] Add `GET /api/AssetOperations/processing` and `POST /api/AssetOperations/{id}/processing/redrive` to `src/Web/Endpoints/Assets/AssetOperations.cs` with `AssetOperations.ReDriveProcessing`; bind redrive to `{ stage, effect }` → `ReDriveOperationProcessingCommand`; `.WithName("AssetOperations_GetProcessing")` / `"AssetOperations_ReDriveProcessing"`.
- [ ] T065 [US4] Add `tests/Application.UnitTests/Assets/Operations/ProcessingMonitorQueryTests.cs` covering default filter, ordering, paging clamps, and stage/effect composition.

### Frontend for User Story 4

- [ ] T066 [US4] Regenerate OpenAPI (`src/Web/wwwroot/openapi/v1.json`) and the committed client (`src/Web/ClientApp/src/web-api-client.ts`); confirm the processing list/re-drive routes appear.
- [ ] T067 [US4] Build `src/Web/ClientApp/src/features/assets/operations/pages/ProcessingMonitorPage.tsx` and `hooks/useProcessingMonitor.ts`: failed-only toggle, type/stage/effect/date filters, oldest-first grid, safe message/code/trace/last-attempt expansion, Arabic labels from `contracts/ui.md` §3.3.
- [ ] T068 [US4] Build `src/Web/ClientApp/src/features/assets/operations/components/ProcessingPanel.tsx` and `ReDriveButton.tsx`, used on the monitor and the operation detail; refetch after success so the old state is not left on screen.
- [ ] T069 [US4] Wire `/assets/operations/processing` in `src/Web/ClientApp/src/app/routes.tsx` with `requiredPermission: 'AssetOperations.ReDriveProcessing'`.
- [ ] T070 [US4] Add `tests/Web.AcceptanceTests/Features/AssetOperations/ReDrivePosting.feature` asserting failed-only ordering, stage/effect/code/message/trace/last attempt, no raw exception text, and visible state change after re-drive.

**Checkpoint**: US4 makes terminal posting failures recoverable without direct data repair.

---

## Phase 7: User Story 5 — Conduct, review, and complete a physical count (Priority: P2)

**Goal**: Counts generate registered lines from a frozen scope, support marking and bounded spreadsheet import at scale, require review before completion, and become immutable when completed.

**Independent Test**: Start a count, record a found and an unregistered-found line, fail completion before review, review, complete, then confirm edits are refused and a registration can cite the completed count line.

### Tests for User Story 5

- [ ] T071 [P] [US5] Write `tests/Application.FunctionalTests/Assets/Counts/CountApiTests.cs`: count start creates header + generated lines in one transaction, duplicate asset refused, import is all-or-nothing with `rows.{index}.{field}` errors, review recorded without a new status, completion requires review, completed count immutable, and 100k-line pagination stays server-side.

### Backend for User Story 5

- [ ] T072 [US5] Add `CountImportFileRequired`, `CountImportFileTooLarge`, `CountImportTooManyRows`, `CountImportTemplateInvalid` to `src/Application/Common/Errors/ErrorCodes.cs` and mirror the Arabic messages and status mapping in `docs/error-handling.md`.
- [ ] T073 [US5] Extend `src/Application/Assets/Counts/Commands/StartCount/StartCountCommand.cs`: after inserting the header, select active assets in the frozen scope and insert one `AssetCountLine` per asset (`NotExamined`, `IsMatch = null`, stable `LineNumber`) in 5,000-row chunks inside one explicit transaction; no line cap.
- [ ] T074 [P] [US5] Add `src/Application/Assets/Counts/Queries/GetCounts/GetCountsQuery.cs` returning `PaginatedList<CountListResponse>` per `data-model.md` §3.2.
- [ ] T075 [P] [US5] Extend `src/Application/Assets/Counts/Queries/GetCountLines/GetCountLinesQuery.cs` with `Search?`, `FoundState?`, `IsMatch?`, `PhysicalLocationId?`, `AssetId?`; keep the 1–200 page clamp and `LineNumber` ordering.
- [ ] T076 [US5] Add `src/Application/Assets/Counts/Common/ICountLineSpreadsheetParser.cs` with `CountLineImportRow` (line number, asset code, unregistered description, serial, physical location/employee/department/condition, found state, notes, `RowVersion`) and no ClosedXML dependency.
- [ ] T077 [US5] Implement `src/Infrastructure/Assets/Counts/ClosedXmlCountLineSpreadsheetParser.cs` using ClosedXML 0.102.1 and register it in `src/Infrastructure/DependencyInjection.cs`.
- [ ] T078 [US5] Add `src/Application/Assets/Counts/Commands/ImportCountLines/ImportCountLinesCommand.cs` + handler: validate every row, update existing lines only on matching `RowVersion`, create unregistered lines with mandatory description/location, collect row errors, throw one `ValidationException` with canonical `rows.{index}.{field}` keys, save all-or-nothing.
- [ ] T079 [US5] Update `src/Web/Endpoints/Assets/AssetCounts.cs`: add `GET /` (`GetCountsQuery`), `GET /lines/import-template`, `POST /{id}/lines/import` (`IFormFile`, `.DisableAntiforgery()`, 5 MB/1,000-row guard → `ImportCountLinesCommand`), `POST /{id}/review` (`ReviewCountCommand`), `POST /{id}/execute` (`CompleteCountCommand`); add `FoundState`/`IsMatch`/`PhysicalLocationId`/`AssetId`/`Search` query params to `GET /{id}/lines`; policies `AssetCounts.View`/`Prepare`/`Review`/`Execute`.
- [ ] T080 [US5] Add `tests/Application.UnitTests/Assets/Counts/CountGenerationTests.cs`, `CountImportValidationTests.cs`, and `CountLineFilterTests.cs` covering scope selection, numbering, row validation, all-or-nothing, and filter composition.
- [ ] T081 [US5] Regenerate OpenAPI (`src/Web/wwwroot/openapi/v1.json`) and the committed client (`src/Web/ClientApp/src/web-api-client.ts`); confirm the count list/import/review/execute routes appear.

### Frontend for User Story 5

- [ ] T082 [US5] Build the count detail workspace in `src/Web/ClientApp/src/features/assets/asset-counts/`: paged/filterable line grid, mark found/not-found, unregistered-found dialog, edit/delete with `rowVersion`, review and complete actions, import modal with row-error binding, template download, and read-only completed state.
- [ ] T083 [US5] Build `CountsListPage.tsx` and `CountCreatePage.tsx` against `GetCountsQuery`/`StartCountCommand`, with scope selection, scope label, snapshot, found-state totals, and review/completion timestamps.
- [ ] T084 [US5] Wire `/assets/counts`, `/assets/counts/create`, `/assets/counts/:id` in `src/Web/ClientApp/src/app/routes.tsx` with `AssetCounts.View`/`Prepare`.
- [ ] T085 [US5] Add `tests/Web.AcceptanceTests/Features/AssetOperations/CountReview.feature` asserting generated lines, unregistered field errors, completion refused before review, review recorded, completion, and immutability.

**Checkpoint**: US5 satisfies the count scale, import, and review-before-completion rules.

---

## Phase 8: User Story 6 — Browse operations and asset history (Priority: P3)

**Goal**: A read-only user browses a cross-type operation list with all launch filters, opens details with only permitted actions, and follows an asset's history as of a date.

**Independent Test**: Filter the shared list by type, status, date, asset/group, unit, creator, and approver; open a completed operation; open an asset history as of a past date and confirm reversals and carrying value appear with no mutating action.

### Tests for User Story 6

- [ ] T086 [P] [US6] Write `tests/Application.FunctionalTests/Assets/Operations/SharedOperationsListApiTests.cs`: rows filtered by the caller's per-type `View`, asset/group/unit/creator/approver filters, newest-first default, paging, and generic detail/journal-links denying a type the caller cannot read.

### Backend for User Story 6

- [ ] T087 [US6] Add `src/Application/Assets/Operations/Queries/GetAssetOperations/GetAssetOperationsQuery.cs` returning `PaginatedList<AssetOperationListResponse>` per `data-model.md` §3.2; resolve organizational unit through `AssetOperation.CreatedBy` → `User.DepartmentId`, compose asset/group filters as indexed `Any()` subqueries, filter rows through T004, sort by `OperationDate` then id descending.
- [ ] T088 [US6] Add `GET /api/AssetOperations` (`GetAssetOperationsQuery`, `AssetOperations.View`) to `src/Web/Endpoints/Assets/AssetOperations.cs`; `.WithName("AssetOperations_GetList")`; confirm the generic detail and journal-links routes from US3 remain under the shared group.
- [ ] T089 [US6] Add `tests/Application.UnitTests/Assets/Operations/SharedOperationsListQueryTests.cs` covering per-type filtering, org-unit resolution, asset/group subqueries, sort, and page clamps.

### Frontend for User Story 6

- [ ] T090 [US6] Regenerate OpenAPI (`src/Web/wwwroot/openapi/v1.json`) and the committed client (`src/Web/ClientApp/src/web-api-client.ts`); confirm the shared operations list route appears.
- [ ] T091 [US6] Build `src/Web/ClientApp/src/features/assets/operations/pages/OperationsListPage.tsx` and `hooks/useOperationsList.ts`: all launch filters, newest-first paged grid, empty vs no-results vs error states, and permissioned "create" menu entries.
- [ ] T092 [US6] Add the **سجل الحركات** tab with an **كما في تاريخ** picker to `src/Web/ClientApp/src/features/assets/assets/pages/AssetDetailPage.tsx` using `GetAssetHistoryQuery`, read-only, including reversed originals and carrying value.
- [ ] T093 [US6] Wire `/assets/operations` in `src/Web/ClientApp/src/app/routes.tsx` with `AssetOperations.View`.
- [ ] T094 [US6] Add `tests/Web.AcceptanceTests/Features/AssetOperations/BrowseOperations.feature` covering login/access to the shared list, filter visibility, read-only action suppression, and asset history as of a past date.

**Checkpoint**: All six user stories are independently functional.

---

## Phase 9: Polish and Cross-Cutting Concerns

**Purpose**: Remove the legacy surface, finalize navigation, regenerate the contract, and run the delivery gates.

- [ ] T095 [P] Delete the legacy frontend features and all references: `src/Web/ClientApp/src/features/assets/asset-transactions/recognitions/`, `.../improvements/`, `.../opening-balances/`; remove their imports/routes from `src/Web/ClientApp/src/app/routes.tsx` and any remaining hooks/types.
- [ ] T096 [P] Rewrite the **الأصول** group in `src/Web/ClientApp/src/layouts/navigation.ts` with the 14 permissioned entries from `contracts/ui.md` §2; confirm removed routes are unlinked, not disabled.
- [ ] T097 [P] Add `tests/Application.FunctionalTests/Security/EndpointAuthorizationTests.cs` asserting every new `/api/AssetOperations*`, `/api/AssetReceipts*`, `/api/AssetRegistrations*`, `/api/AssetTransfers*`, `/api/AssetDisposals*`, `/api/AssetRevaluations*`, `/api/AssetImpairments*`, `/api/AssetDepreciation*`, and `/api/AssetCounts*` route resolves a named permission policy and has a unique `.WithName`.
- [ ] T098 Final contract generation: `dotnet build src\Web\Web.csproj -p:OpenApiGenerateDocumentsOnBuild=true`, then `npm run generate-api` in `src/Web/ClientApp`; confirm the generated client is staged and no generated file was hand-edited.
- [ ] T099 Backend gate: run `dotnet build` and `dotnet test`; fix warnings/errors at the cause and confirm the owning asset suites pass.
- [ ] T100 Frontend gate: run `npm run lint`, `npm run build`, and `npm run design:check` in `src/Web/ClientApp`; fix failures without disabling typography or token checks.
- [ ] T101 Validate `quickstart.md` manually end to end (sections 6.1–6.9) and record the evidence path in the delivery note; confirm a removed legacy path never renders stale markup.
- [ ] T102 Update `specs/066-asset-operations-api-ui/tasks.md` checkboxes, tick the spec's Definition of Done, and verify `git status` shows only intended files (no generated-file hand edits, no unrelated changes).

---

## Dependencies & Execution Order

### Phase Dependencies

- **Setup (Phase 1)**: starts immediately.
- **Foundational (Phase 2)**: depends on Setup; blocks every story.
- **US1 (Phase 3)**: after Foundational. Creates the eight endpoint group files and the type feature folders that later stories extend.
- **US2 (Phase 4)**: after US1 (the endpoint group files and type detail pages must exist; `AssetOperations.cs` is created here).
- **US3 (Phase 5)**: after US2 (extends `AssetOperations.cs` and the eight groups; reuses review dialogs).
- **US4 (Phase 6)**: after US3 (reuses the detail shell and `AssetOperations.cs`).
- **US5 (Phase 7)**: after US1 and US2 (count group, lifecycle routes, and count list query); it also adds the count execute route deferred by US3.
- **US6 (Phase 8)**: after US1–US3 (shared group and detail exist; adds the shared list and asset history).
- **Polish (Phase 9)**: after all desired stories.

### Within Each Story

- Functional/unit tests first; they define the expected behavior.
- Application query/command before its endpoint.
- Endpoint before regeneration; regeneration before frontend hooks consume generated types.
- Frontend feature before its route; route before acceptance.
- Acceptance last; it asserts the finished behavior.

### Same-File Sequencing

`src/Web/Endpoints/Assets/AssetOperations.cs` is created in T031, extended in T047/T064, and extended in T088 — never edit it in parallel. Each of the eight type group files is created in US1, edited in US2, US3, and (count) US5; parallel markers apply only within the same story across different files.

---

## Parallel Opportunities

- **Setup/Foundational**: T001–T006 are all `[P]` (different files).
- **US1 backend**: T008–T014 and T016 are `[P]` (different files); T015 waits on T014.
- **US1 frontend**: T018–T025 are `[P]` (different feature folders); T026 waits on all of them.
- **US2**: T032–T039 are `[P]` (eight different endpoint files).
- **US3**: T048–T054 are `[P]` (seven different files); T055 touches the count file.
- **US5**: T074/T075 and T076 are `[P]`; T073, T077, T078, T079 are sequential.
- **US6**: T087 and T089 can overlap with T091/T092 after T090; T088/T093 are wiring.
- **Polish**: T095/T096/T097 are `[P]`.

### Parallel Example — US1 Backend

```text
Task: "T008 extend AssetReceipts.cs with submit"
Task: "T009 create AssetRegistrations.cs"
Task: "T010 create AssetTransfers.cs"
Task: "T011 create AssetDisposals.cs"
Task: "T012 create AssetRevaluations.cs"
Task: "T013 create AssetImpairments.cs"
Task: "T016 create AssetCounts.cs"
```

### Parallel Example — US2 Lifecycle Routes

```text
Task: "T032 add approve/return/cancel to AssetReceipts.cs"
Task: "T033 add approve/return/cancel to AssetRegistrations.cs"
...
Task: "T039 add approve/return/cancel to AssetCounts.cs"
```

---

## Implementation Strategy

### MVP First (US1)

1. Complete Phase 1 Setup.
2. Complete Phase 2 Foundational.
3. Complete Phase 3 US1.
4. **STOP and validate** the US1 independent test and acceptance scenario.
5. Demo the eight-type create/save/reopen/submit journey.

### Incremental Delivery

1. US1 → prepare/save/submit works for all eight types.
2. US2 → shared review queue and decisions; approvals unblock execution.
3. US3 → truthful execution, reversal, history, journal links.
4. US4 → failed-only monitor and safe re-drive.
5. US5 → count generation, import, review-before-completion.
6. US6 → cross-type browsing, all launch filters, asset history.
7. Polish → legacy removal, navigation, final codegen, full gates.

Each increment leaves earlier stories working. Do not start a story until its prerequisites are green.

### Notes

- Run the OpenAPI/client regeneration task at the end of each story before its frontend tasks; the generated client is committed and never hand-edited.
- Do not publish `ExecuteOperationCommand`; each execute route uses its type-specific command (`HasLinesAsync` is receipt-only — tracked debt).
- Depreciation execute uses `AssetDepreciation.Post`; `.Execute` remains unused.
- Count execution is `CompleteCountCommand`; count review does not change document status.
- Every mutating request carries `rowVersion`; every new `/api` route carries a named permission policy.
- No raw exception text reaches the browser; use `traceId` for diagnostics.
- Tests reset state via Respawn; use `AssetTestFixtures` identity rules from AGENTS.md.
