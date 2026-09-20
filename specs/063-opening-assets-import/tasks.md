# Tasks: إدخال الأصول الافتتاحية (Opening Assets Import)

**Input**: Design documents from `/specs/063-opening-assets-import/`
**Prerequisites**: plan.md, spec.md, research.md, data-model.md, contracts/, quickstart.md
**Tests**: MANDATORY — Constitution XI requires TDD (red-green) for every behavior; test tasks are not optional.
**Organization**: Grouped by user story; each story independently testable. TDD order inside every story: tests FAIL first, then implementation, then green.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: parallelizable (different files, no dependencies)
- **[Story]**: US1–US4 map to spec.md user stories
- Exact file paths in every description

---

## Phase 1: Setup (Shared Infrastructure)

**Purpose**: Governance gate + clean baseline before any code

- [X] T001 Write DEP-033 decision record from research.md (D2–D9) in docs/decision-records/DEP-033-opening-assets-import.md; must read Accepted before implementation tasks begin
- [X] T002 Verify DEP-032 baseline: `dotnet build` clean plus existing asset valuation/depreciation suites green via `dotnet test tests/Application.UnitTests --filter "FullyQualifiedName~AssetValuation|FullyQualifiedName~AssetDepreciationRun"`

---

## Phase 2: Foundational (Blocking Prerequisites)

**Purpose**: Domain/schema/shared building blocks every story needs

**⚠️ CRITICAL**: No user-story work until this phase is complete

- [ ] T003 [P] Create `AssetDepreciationRunKind` enum (`Periodic = 0`, `Opening = 1`) in src/Domain/Assets/Enums/AssetDepreciationRunKind.cs
- [ ] T004 [P] Create `DepreciationMethods` constants with `OpeningBalance` in src/Domain/Assets/Constants/DepreciationMethods.cs
- [ ] T005 [P] Create `OpeningAssetsPosted` outbox event (mirrors `DepreciationPosted`) in src/Domain/Events/Assets/OpeningAssetsPosted.cs
- [ ] T006 [P] Create `AssetOpeningSettings` entity (`OpeningBalancesEquityAccountId` FK, `IsActive`, `RowVersion`) in src/Domain/FinancialSettings/Entities/AssetOpeningSettings.cs
- [ ] T007 Add `RunKind` (default `Periodic`) to `AssetDepreciationRun` in src/Domain/Assets/Entities/AssetDepreciationRun.cs (depends on T003)
- [ ] T008 [P] Update EF config: `RunKind` column + unique index `(FiscalYearId, FiscalPeriodId, RunKind)` in src/Infrastructure/Data/Configurations/Assets/AssetDepreciationRunConfiguration.cs
- [ ] T009 [P] Update EF config: scoped unique index `(AssetId, FiscalPeriodId, DepreciationRunId)` in src/Infrastructure/Data/Configurations/Assets/DepreciationScheduleLineConfiguration.cs
- [ ] T010 [P] Add EF config for settings + DbSets: new src/Infrastructure/Data/Configurations/FinancialSettings/AssetOpeningSettingsConfiguration.cs; edit src/Infrastructure/Data/ApplicationDbContext.cs and src/Application/Common/Interfaces/IApplicationDbContext.cs
- [ ] T011 Re-baseline `InitialCreate` via scripts/reset-ef-database.ps1 (local dev only — destroys local DB) then `dotnet build` clean (depends on T007–T010)
- [ ] T012 [P] Add `AssetDepreciation.Import = "AssetDepreciation.Import"` to the Assets block in src/Application/Common/Security/PermissionCodes.cs
- [ ] T013 [P] Add opening-import error codes (duplicate opening, invalid opening row, missing equity setting) to the Assets group in src/Application/Common/Errors/ErrorCodes.cs
- [ ] T014 [P] Seed default `AssetOpeningSettings` row: new src/Infrastructure/Data/Seeds/AssetOpeningSettingsSeedData.cs wired in src/Infrastructure/Data/ApplicationDbContextInitialiser.cs

**Checkpoint**: Foundation ready — `dotnet build` clean, migration re-baselined, stories can proceed

---

## Phase 3: User Story 1 — عرض القيمة المتراكمة الصحيحة (Priority: P1) ⭐ MVP

**Goal**: Valuation adds the first posted line's opening balance to posted amounts (spec FR-011, research D7)

**Independent Test**: Standard example — asset 100,000 / opening 40,000 / periodic 2,000 → accumulated 42,000, net book 58,000; legacy assets without opening lines value identically to today

### Tests for User Story 1 (TDD — write FIRST, FAIL before implementation)

- [ ] T015 [P] [US1] Unit tests: standard example, first-line-only rule, `asOfDate` exclusion, draft-line exclusion, legacy parity in tests/Application.UnitTests/Assets/Depreciation/OpeningBalanceValuationTests.cs

### Implementation for User Story 1

- [ ] T016 [US1] Modify `GetValuesAsync` (opening from first posted line by `(DepreciationDate, Id)` + `SUM(Amount)`) in src/Application/Common/Services/AssetValuationService.cs (depends on T015)
- [ ] T017 [US1] Run green: new tests plus existing suites via `dotnet test tests/Application.UnitTests --filter "FullyQualifiedName~Valuation"` (depends on T016)

**Checkpoint**: US1 independently functional — correct values with zero schema/behavior change for legacy data

---

## Phase 4: User Story 2 — إدخال دفعة الأرصدة الافتتاحية (Priority: P1)

**Goal**: Manual-grid batch import → Draft assets + one Opening run + zero-amount opening lines + reviewable totals (spec FR-001–FR-006, FR-012, FR-014)

**Independent Test**: Save a valid batch → Draft assets with per-asset opening lines and correct totals, no journal entry yet; invalid rows rejected with Arabic field errors; duplicate opening rejected

### Tests for User Story 2 (TDD — write FIRST, FAIL before implementation)

- [ ] T018 [P] [US2] Validator unit tests (negative opening, exceeds depreciable base, `OpeningDate < DepreciationStartDate`, duplicate opening) in tests/Application.UnitTests/Assets/Depreciation/Opening/ImportOpeningAssetsValidatorTests.cs
- [ ] T019 [P] [US2] Functional import test (Draft assets + opening run + lines + totals; fully-depreciated asset accepted) in tests/Application.FunctionalTests/Assets/Opening/ImportOpeningAssetsTests.cs (requires Docker)

### Implementation for User Story 2

- [ ] T020 [US2] Implement `ImportOpeningAssetsCommand` + handler + FluentValidation validator (single transaction, scoped-index guards) in src/Application/Assets/Depreciation/Opening/Commands/ImportOpeningAssets/ImportOpeningAssetsCommand.cs (depends on T018)
- [ ] T021 [P] [US2] Implement totals + row-error preview query (no persistence) in src/Application/Assets/Depreciation/Opening/Queries/PreviewOpeningImport/PreviewOpeningImportQuery.cs
- [ ] T022 [P] [US2] Implement opening-batch detail query in src/Application/Assets/Depreciation/Opening/Queries/GetOpeningRunById/GetOpeningRunByIdQuery.cs
- [ ] T023 [US2] Implement endpoints `POST /import/preview`, `POST /import`, `GET /{id}` with `RequireAuthorization(AssetDepreciation.Import)` in src/Web/Endpoints/Assets/AssetDepreciationOpening.cs (depends on T020–T022)
- [ ] T024 [US2] Build Arabic RTL import screen (editable grid + review totals + row errors, React Query hooks, design tokens only, light/dark) under src/Web/ClientApp/src/features/assets/opening/ (depends on T023 + regenerated client)
- [ ] T025 [US2] Regenerate OpenAPI + API client (`dotnet build src/Web/Web.csproj -p:OpenApiGenerateDocumentsOnBuild=true`, then `npm run generate-api` in src/Web/ClientApp) and run `npm run lint` — verify src/Web/ClientApp/src/web-api-client.ts only via regeneration, never hand-edit
- [ ] T026 [US2] Add frontend tests for the import screen in the configured runner, colocated under src/Web/ClientApp/src/features/assets/opening/
- [ ] T027 [US2] Run green: `dotnet test tests/Application.UnitTests --filter "FullyQualifiedName~Opening"` plus functional `dotnet test tests/Application.FunctionalTests --filter "FullyQualifiedName~Opening.Import"` (depends on T020–T026)

**Checkpoint**: US1 + US2 independently functional — import works, values display correctly

---

## Phase 5: User Story 3 — القيد الافتتاحي والترحيل والتفعيل (Priority: P1)

**Goal**: Post batch → outbox event → aggregated balanced Opening entry via accounting commands → standard journal lifecycle → run Posted + assets Active (spec FR-007–FR-010, FR-013; research D3, D8)

**Independent Test**: Posting yields a balanced Opening entry (debits = opening + net-book credits); locked-period post rejected with stable code; retry never duplicates the entry; afterwards run is Posted and assets Active with `LastDepreciationDate = OpeningDate`

### Tests for User Story 3 (TDD — write FIRST, FAIL before implementation)

- [ ] T028 [P] [US3] Functional post test (balanced entry, posting-gate rejection, idempotent retry, finalization incl. foreign-currency conversion) in tests/Application.FunctionalTests/Assets/Opening/PostOpeningRunTests.cs (requires Docker)

### Implementation for User Story 3

- [ ] T029 [US3] Implement `PostOpeningRunCommand` (Draft + unlocked/active period + Open year + totals > 0 → `Posting` + `OpeningAssetsPosted` event, same transaction) in src/Application/Assets/Depreciation/Opening/Commands/PostOpeningRun/PostOpeningRunCommand.cs (depends on T028)
- [ ] T030 [US3] Implement `OpeningAssetsPostedHandler`: idempotency check (FindExistingEntry pattern) then Draft `Opening` entry via `CreateJournalEntryCommand` + aggregated `CreateJournalEntryLineCommand`s by `(AccountId, CurrencyId)` with resolver-based FX in src/Application/Accounting/Integration/Assets/OpeningAssetsPostedHandler.cs (depends on T029)
- [ ] T031 [US3] Extend finalization on journal Posted (run → `Posted`, imported assets → `Active`, `LastDepreciationDate = OpeningDate`) in src/Application/Accounting/Integration/Assets/JournalEntryPostedHandler.cs (depends on T030)
- [ ] T032 [US3] Wire `POST /{id}/post` + frontend post/review actions in src/Web/Endpoints/Assets/AssetDepreciationOpening.cs and src/Web/ClientApp/src/features/assets/opening/, then regen client + `npm run lint` (depends on T029–T031)
- [ ] T033 [US3] Run green: `dotnet test tests/Application.FunctionalTests --filter "FullyQualifiedName~Opening.Post"` (depends on T029–T032)

**Checkpoint**: US1–US3 independently functional — full lifecycle from import to active depreciating assets

---

## Phase 6: User Story 4 — استيراد الأصول الافتتاحية من ملف (Priority: P2)

**Goal**: Excel/CSV upload → parse → preview with row errors → confirm reuses batch validation + downloadable template (spec FR-002; research D5)

**Independent Test**: 100-row clean file saves in one batch; file with errors reports every row/field in Arabic before anything persists; fixing and re-uploading saves without duplicating clean rows

### Tests for User Story 4 (TDD — write FIRST, FAIL before implementation)

- [ ] T034 [P] [US4] Excel-reader unit tests (valid rows, per-row errors, malformed file, missing column) in tests/Application.UnitTests/Assets/Depreciation/Opening/OpeningAssetsExcelReaderTests.cs
- [ ] T035 [P] [US4] Functional file-import test (upload → preview errors → fix → single save) in tests/Application.FunctionalTests/Assets/Opening/ImportOpeningAssetsFileTests.cs (requires Docker)

### Implementation for User Story 4

- [ ] T036 [US4] Define `IOpeningAssetsFileReader` abstraction (Application-owned) in src/Application/Assets/Depreciation/Opening/Import/IOpeningAssetsFileReader.cs (depends on T034)
- [ ] T037 [US4] Implement ClosedXML reader + DI registration (no new packages) in src/Infrastructure/Services/OpeningAssetsExcelReader.cs (depends on T036)
- [ ] T038 [US4] Add `POST /import/file/preview` (multipart, `DisableAntiforgery`) + `GET /import/template` in src/Web/Endpoints/Assets/AssetDepreciationOpening.cs (depends on T037)
- [ ] T039 [US4] Add upload + template-download UI with Arabic error display, plus frontend tests, regen client, `npm run lint` under src/Web/ClientApp/src/features/assets/opening/ (depends on T038)
- [ ] T040 [US4] Run green: unit suite tests/Application.UnitTests/Assets/Depreciation/Opening/OpeningAssetsExcelReaderTests.cs + functional suite tests/Application.FunctionalTests/Assets/Opening/ImportOpeningAssetsFileTests.cs (depends on T036–T039)

**Checkpoint**: All user stories independently functional

---

## Phase 7: Polish & Cross-Cutting Concerns

**Purpose**: Docs, verification gates, and Definition of Done per AGENTS.md

- [ ] T041 [P] Update schema docs for new/changed tables in docs/database-schema.md
- [ ] T042 [P] Mark DEP-033 Accepted and tick off tasks in specs/063-opening-assets-import/tasks.md
- [ ] T043 Execute quickstart.md scenarios 1–3 end-to-end and record evidence in specs/063-opening-assets-import/quickstart.md
- [ ] T044 Full verification: `dotnet build` clean, `dotnet test tests/Application.UnitTests`, `dotnet test tests/Application.FunctionalTests`, import-journey acceptance suite in tests/Web.AcceptanceTests (requires Docker)
- [ ] T045 [P] Run frontend `design:check` (tokens/typography) and `npm run lint` for the new screen in src/Web/ClientApp

---

## Dependencies & Execution Order

### Phase Dependencies

- **Setup (Phase 1)**: no dependencies — start immediately; T001 (DEP-033 Accepted) gates implementation phases
- **Foundational (Phase 2)**: depends on Setup — BLOCKS all user stories
- **User Stories (Phases 3–6)**: depend on Foundational; story order US1 → US2 → US3 → US4 (priority + data flow)
- **Polish (Phase 7)**: depends on all shipped stories

### User Story Dependencies

- **US1 (P1)**: after Foundational only — no story dependencies; behavior-preserving for legacy data
- **US2 (P1)**: after Foundational; uses US1 formula for displayed totals (independently testable on stored lines/totals)
- **US3 (P1)**: after US2 (needs a saved opening batch to post)
- **US4 (P2)**: after US2 (reuses batch validation + persistence)

### Within Each User Story

- Tests FAIL first (red), then implementation (green), then refactor — never weaken/skip/delete tests
- Commands/validators before endpoints; endpoints before UI; client regen + lint before done
- `git status` clean of unrelated files before finishing; never commit unless explicitly asked

### Parallel Opportunities

- Phase 2: T003–T006, T008–T010, T012–T014 can run in parallel (different files)
- Per story: validator/reader/handler unit tests [P] run parallel with each other
- US1 can be built in parallel with Phase 2 tail (different files) once T003–T011 shape is fixed — preferred: sequential
- T041, T042, T045 can run in parallel in Phase 7

---

## Parallel Example: User Story 2

```text
Parallel batch 1 (tests, all [P]):
Task: "Validator unit tests in tests/Application.UnitTests/Assets/Depreciation/Opening/ImportOpeningAssetsValidatorTests.cs"
Task: "Functional import test in tests/Application.FunctionalTests/Assets/Opening/ImportOpeningAssetsTests.cs"

Parallel batch 2 (queries, all [P], after tests):
Task: "Preview query in .../Opening/Queries/PreviewOpeningImport/PreviewOpeningImportQuery.cs"
Task: "Detail query in .../Opening/Queries/GetOpeningRunById/GetOpeningRunByIdQuery.cs"
```

---

## Implementation Strategy

### MVP First (User Story 1 Only)

1. Complete Phase 1 (Setup) + Phase 2 (Foundational)
2. Complete Phase 3 (US1 valuation)
3. **STOP and VALIDATE**: standard-example valuation + legacy parity, independently
4. Deploy/demo if ready — zero user-facing change, correctness unlocked

### Incremental Delivery

1. Setup + Foundational → foundation ready
2. + US1 → correct values (MVP)
3. + US2 → import + review (usable with manual journal posting path if needed)
4. + US3 → one-click post + activation (full lifecycle)
5. + US4 → bulk file intake (scale)

### Parallel Team Strategy

1. Team completes Setup + Foundational together
2. Then: Developer A → US1 + US3 (valuation + posting chain); Developer B → US2 + US4 (import surfaces)
3. US3 starts after US2's command contract (T020) is fixed; US4 after T020–T022

---

## Notes

- [P] = different files, no dependencies; [USx] = story traceability
- 45 tasks total: Setup 2 · Foundational 12 · US1 3 · US2 10 · US3 6 · US4 7 · Polish 5
- Functional tests need Docker (Aspire SQL Server container); unit tests run anywhere
- `reset-ef-database.ps1` is local-dev only — never against a shared database
- Stop at any checkpoint to validate the story independently
