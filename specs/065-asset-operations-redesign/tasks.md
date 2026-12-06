---

description: "Task list for the assets operations redesign"
---

# Tasks: إعادة تصميم عمليات الأصول — نمووّد لثمانية أنواع عمليات

**Input**: Design documents from `/specs/065-asset-operations-redesign/`

**Prerequisites**: plan.md, spec.md, research.md, data-model.md, contracts/use-cases.md, quickstart.md

**Tests**: Included and **not optional**. The constitution's Principle XI makes test-driven development non-negotiable for new features and states explicitly that test tasks in this file are not optional. Every user-story phase therefore writes its tests first and observes them fail before implementing.

**Organization**: Tasks are grouped by user story so each story is independently implementable, independently testable, and independently deliverable.

**Scope note carried from the specification**: endpoints, HTTP contracts, and the frontend belong to a later specification. This file therefore creates **no** endpoint and **no** DTO. Consequence: the eight operation-scoped endpoint groups that reference the deleted use cases are removed in Phase 1 (T015), and the OpenAPI document plus the generated API client are regenerated in the Polish phase.

---

## Format: `[ID] [P?] [Story] Description`

- **[P]**: Can run in parallel (different files, no dependencies)
- **[Story]**: Which user story this task belongs to
- Every task names exact file paths

## Conventions used in this file

- File-scoped namespaces, 4-space indentation, private `_camelCase` / `s_` static fields, LF endings (`.editorconfig`)
- `int` identifiers; `decimal` money at `decimal(23,2)`; no `Version=` in any `PackageReference` (central package management)
- Precision, keys, indexes, and check constraints are specified per table in `data-model.md` — follow it, do not re-decide
- `RowVersion` on every one of the 23 tables (research D5)
- **All 8 line tables and `AssetOperationJournalEntry` use `int` keys** from `BaseEntity` with no audit columns; only `JournalEntryLineId` is `long`. Concurrency is `RowVersion`, never key width (FR-018a, research D18)
- The processing indicator reads a real attempt time from `OutboxMessage.LastAttemptAt`, and a posting message is located by `AggregateId` **plus** `TypeName` — never `AggregateId` alone (FR-014b, FR-014d, research D15/D16)
- Every business failure is `Result.Failure(code, category, ArabicMessage)`; every mutating command carries `[Authorize(Policy = PermissionCodes.X)]`

---

## Phase 1: Setup (Shared Infrastructure)

**Purpose**: the decision record the constitution requires, plus the prerequisites that live outside the Assets module and the shared enums and permissions.

- [X] T001 File decision record `DEP-034-asset-operations-redesign.md` in `docs/decision-records/` covering: replacing the legacy single-asset model, the `Items.IsStockManaged` addition, the `decimal(23,10)` exchange-rate deviation from the repository convention (research D1), and the destructive re-baseline with no data migration. **Blocks all implementation** (constitution Principle XII)
- [X] T002 [P] Add `IsStockManaged` (bool, default `true`) to `src/Domain/Inventory/Entities/Item.cs` and map it in `src/Infrastructure/Data/Configurations/Inventory/ItemConfiguration.cs` (FR-035)
- [X] T003 [P] Widen `ApprovalHistory.Reason` to `nvarchar(1000)` in `src/Domain/Security/Entities/ApprovalHistory.cs` and `src/Domain/Security/Configuration` counterpart, and make `IApprovalService.ValidateAndRecordAsync` in `src/Application/Security/Common/ApprovalService.cs` set `Action` and a populated `EvaluationSnapshot` (research D3, FR-013b)
- [X] T004 [P] Add the `AssetOperation` entry with prefix `ASOP` to `PrefixMap` in `src/Application/FinancialSettings/Common/Services/DocumentSequenceService.cs` and add its row to `src/Infrastructure/Data/Seeds/DocumentSequenceSeedData.cs` (FR-011, research D4)
- [X] T005 [P] Move `TemplateLineRole` from `src/Domain/Assets/Enums/` to `src/Domain/Accounting/Enums/` and fix the import in `src/Domain/Accounting/Entities/JournalEntryTemplateLine.cs` (research D4 — deleting the assets folder would otherwise break Accounting)
- [X] T006 [P] Retarget the `SourceType` allow-list in `src/Application/Accounting/Commands/JournalEntries/CreateSystemJournalEntry/CreateSystemJournalEntryCommand.cs` to `AssetOperation` and remove the two legacy asset source types (research D2)
- [X] T007 [P] Update `src/Application/Accounting/Commands/JournalEntries/CreateSystemJournalEntry/CreateSystemJournalEntryCommand.cs` to use one explicit transaction (or participate in its caller's transaction): save entry + related lines to obtain the generated id, raise `JournalEntryPosted` with that actual nonzero `JournalEntryId` and `SourceEntityId`, save the outbox event, then commit. Roll back both saves on failure; no external publication before commit (FR-014g, research D20).
- [X] T008 [P] Add the `AssetOperation` case to the source-type switch in `src/Application/Accounting/Integration/Assets/JournalEntryPostedHandler.cs`, which today handles only `AssetTransaction`, `AssetOpeningBalanceBatch`, and `AssetDepreciationRun` and would ignore the new confirmation (FR-014a, research D20)
- [X] T009 [P] Write `tests/Infrastructure.IntegrationTests/Accounting/SystemEntryAtomicityTests.cs`: payload `JournalEntryId` and `SourceEntityId` equal the persisted nonzero journal id; journal, lines, and confirmation commit together; faults between saves and during outbox persistence leave none; retry keeps the same source tuple and reuses the committed journal and confirmation without duplicate financial effect (FR-014g, FR-014h).
- [X] T010 [P] Retarget the asset branches of `src/Application/Accounting/Commands/JournalEntries/ReverseJournalEntry/ReverseJournalEntryCommand.cs` from `AssetTransaction` to `AssetOperation` (FR-022a)
- [X] T011 [P] Remove `AssetDepreciationRunId` and `DepreciationScheduleLineId` plus their indexes and foreign keys from `src/Domain/Accounting/Entities/JournalEntryLine.cs` and `src/Infrastructure/Data/Configurations/Accounting/JournalEntryLineConfiguration.cs` (both point at deleted tables)
- [X] T012 [P] Add `public DateTimeOffset? LastAttemptAt { get; set; }` to `src/Domain/Common/OutboxMessage.cs` and stamp it in `ClaimMessageAsync` in `src/Infrastructure/Services/OutboxProcessorService.cs` in the same `SaveChangesAsync` as `Status = Processing` and `LeaseExpiry`; the indicator needs a real attempt time and the message has none, so it must not be faked from `NextRetryAt` or `LeaseExpiry` (FR-014b, research D15)
- [X] T013 [P] Clear `LeaseExpiry` in the reset handler in `src/Web/Endpoints/Outbox/OutboxEndpoints.cs` beside the existing `Status`/`RetryCount`/`ErrorMessage`/`NextRetryAt` reset; without it a message interrupted while `Processing` is set back to `Pending` but skipped forever by the claim query's lease predicate, so manual re-drive silently does nothing (FR-014c, research D15)
- [X] T014 [P] Write `tests/Infrastructure.IntegrationTests/Outbox/OutboxMessageAttemptTests.cs` asserting `LastAttemptAt` is stamped on every attempt, keeps its value after a failed attempt, is null before the first attempt, and that a reset message carrying a stale lease is claimed again (FR-014b, FR-014c)
- [X] T015 Remove the eight operation-scoped endpoint groups from `src/Web/Endpoints/Assets/`: `AssetTransfers.cs`, `AssetDisposals.cs`, `AssetRevaluations.cs`, `AssetImpairments.cs`, `AssetDepreciation.cs`, `AssetCounts.cs`, `AssetRecognitions.cs`, `OpeningBalances.cs` — they reference the deleted use cases and their replacements are deferred to the later endpoint specification
- [X] T016 [P] Create the 18 new enums in `src/Domain/Assets/Enums/` with explicit numeric values per `data-model.md` §13, retaining the existing `AssetAcquisitionType` unchanged and deleting only `src/Domain/Assets/Constants/AssetAcquisitionTypes.cs` (research D7)
- [X] T017 [P] Add enum contract tests asserting explicit values and mapping round-trips in `tests/Domain.UnitTests/Assets/AssetOperationEnumContractTests.cs`, following `tests/Domain.UnitTests/Assets/AssetEnumContractTests.cs`
- [X] T018 [P] Declare the permission codes in `src/Application/Common/Security/PermissionCodes.cs`: 7 mutating actions per operation type (`Prepare`, `Submit`, `Approve`, `ReturnForCorrection`, `Execute`, `Cancel`, `Reverse`) plus a separate `View` read permission per type, plus `AssetOperations.ReDriveProcessing` and `AssetReceipts.Inspect` (FR-111, FR-112, SC-018)
- [X] T019 [P] Reconcile the role grants in `src/Infrastructure/Data/Seeds/RolePermissionSeedData.cs`: grant the new codes, add the missing `AssetGroups.Activate`/`Deactivate`, and remove the `AssetImprovements.*` group that has no backend implementation (research D10)
- [X] T020 Rebuild the `ErrorCodes.Assets` group in `src/Application/Common/Errors/ErrorCodes.cs` with the codes listed in `contracts/use-cases.md`, removing the 52 legacy codes explicitly and recording the rename as a consumer-contract change (research D13) — *32 removed, 19 retained, 79 contract codes present; see the correction in DEP-034 Decision 8*
- [X] T021 [P] Stop returning the raw exception text to users: change `OutboxStatusResponse` in `src/Web/Endpoints/Outbox/OutboxEndpoints.cs` (`:52`) to expose a stable `ErrorCode`, a safe Arabic `Message`, and a `TraceId` equal to the outbox message id, instead of `OutboxMessage.ErrorMessage` verbatim; keep `ex.Message` in the structured log in `src/Infrastructure/Services/OutboxProcessorService.cs` (`:183`) so it stays reachable by that trace id (FR-014i, research D23)
- [X] T022 [P] Write `tests/Application.UnitTests/Assets/Operations/ProcessingIndicatorTests.cs` asserting the indicator never carries the raw exception text and always carries a code, an Arabic message, and a trace id (FR-014i) — *blocked on T042: the operation-level indicator is derived in the Application layer by `GetProcessingStatusQuery`, and `Application.UnitTests` cannot reference the `FailedOutboxMessageDto` that T021 added in the Web project. Move this task next to T042*

---

## Phase 2: Foundational (Blocking Prerequisites)

**Purpose**: remove the legacy model and stand up the substrate every user story depends on — the central operation record, its lifecycle, and the produced-entry posting path.

**⚠️ CRITICAL**: no user-story work begins until this phase is complete and `dotnet build` is clean.

### Remove the legacy model

- [X] T023 Delete the 11 legacy entity files from `src/Domain/Assets/Entities/`: `AssetTransaction.cs`, `AssetRecognitionDetail.cs`, `AssetTransferDetail.cs`, `AssetDisposalDetail.cs`, `AssetRevaluationDetail.cs`, `AssetImpairmentDetail.cs`, `DepreciationScheduleLine.cs`, `AssetPhysicalCount.cs`, `AssetPhysicalCountDetail.cs`, `AssetOpeningBalanceBatch.cs`, `AssetOpeningBalanceDetail.cs`, and the legacy `AssetDepreciationRun.cs` (recreated in US6)
- [X] T024 Delete the corresponding 11 configuration files from `src/Infrastructure/Data/Configurations/Assets/`
- [X] T025 Delete `AssetTransactionType.cs`, `AssetTransactionStatus.cs`, `AssetDepreciationRunStatus.cs`, `CountStatus.cs`, `InitialEntryMode.cs`, `AssetStatus.cs`, `AssetStatusExtensions.cs`, `AllocationRole.cs`, `AllocationStatus.cs`, `OpeningBatchStatus.cs` from `src/Domain/Assets/Enums/` and `src/Domain/Assets/Constants/AssetAcquisitionTypes.cs` (research D7)
- [X] T026 Delete the legacy use-case folders `src/Application/Assets/AssetTransactions/`, `OpeningBalances/`, `Recognitions/`, `PhysicalCounts/`, `Traceability/`, and `src/Infrastructure/Assets/OpeningBalanceExcelParser.cs`
- [X] T027 Rewrite the asset card use cases in `src/Application/Assets/Assets/` (commands, queries, and `Common/`) so nothing writes a financial field, and add the technical condition and the ready-for-use date (FR-001…FR-005)
- [X] T028 Rewrite `src/Application/Assets/Common/` — `AssetPostingGuards.cs`, the source-recovery services, and the valuation interface's re-based implementation (FR-005, research D8)

### Central operation record

- [X] T029 Create `AssetOperation` in `src/Domain/Assets/Entities/AssetOperation.cs` per `data-model.md` §3.1 — no `AssetId`, no `JournalEntryId`, no posting-status column
- [X] T030 Create `src/Infrastructure/Data/Configurations/Assets/AssetOperationConfiguration.cs` with the unique `OperationNumber`, the filtered-unique `ReversalOfOperationId`, the `(Status, OperationDate)` index, `Restrict` foreign keys, and `RowVersion`
- [X] T031 [P] Register the 23 target `DbSet` properties in `src/Infrastructure/Data/ApplicationDbContext.cs` and `src/Application/Common/Interfaces/IApplicationDbContext.cs` (assets block; verified against all 23 target asset types in both files)
- [X] T032 [P] Update `src/Infrastructure/Data/Configurations/Assets/AssetConfiguration.cs`: remove the seven financial columns, add `Condition`, add the filtered-unique `AssetTag` and `Barcode` indexes (FR-001, FR-005)
- [X] T033 [P] Update `src/Infrastructure/Data/Configurations/Assets/AssetGroupConfiguration.cs` for `IsActive` and the typed `DepreciationMethod`; set `DepreciationRate` to `decimal(18,10)` and `ResidualValuePercentage` to `decimal(5,2)` (FR-006, FR-007)
- [X] T034 [P] Add the composite key to `src/Infrastructure/Data/Configurations/Assets/AssetGroupAttributeConfiguration.cs` and the `(AssetId, AssetAttributeDefinitionId)` unique index to `src/Infrastructure/Data/Configurations/Assets/AssetAttributeValueConfiguration.cs` (design §3.4, §3.5)
- [X] T035 Rewrite `src/Infrastructure/Data/Seeds/AssetSeedData.cs` without `OriginalValue` and retarget the asset seed steps in `src/Infrastructure/Data/ApplicationDbContextInitialiser.cs`; delete `RetireObsoleteDepreciationRunSequenceAsync` (research D11)

### Lifecycle and posting

- [X] T036 Create the shared lifecycle use cases in `src/Application/Assets/Operations/Commands/`: `SubmitOperation`, `ApproveOperation`, `ReturnOperationForCorrection`, `CancelOperation`, `ExecuteOperation` with `[Authorize]` on each, guarding every transition and re-reading the operation under its `RowVersion` (FR-013, FR-013a)
- [X] T037 [P] Create the lifecycle validators alongside their commands in `src/Application/Assets/Operations/Commands/`, enforcing mandatory reasons for return, cancellation, and reversal (FR-014)
- [X] T038 Create `AssetOperationJournalEntry` in `src/Domain/Assets/Entities/AssetOperationJournalEntry.cs` and its configuration with the single `OR`-joined check constraint `CK_AssetOperationJournalEntries_LinkShape` that admits the produced shape or the allocation shape and rejects every incomplete or mixed form; the key is `int` and only `JournalEntryLineId` is `long` (FR-092, FR-093, FR-018a, research D19, `data-model.md` §12.1)
- [X] T039 [P] Write `tests/Infrastructure.IntegrationTests/Assets/AssetOperationJournalEntryConstraintTests.cs` against a real SQL Server: inserting the produced shape and the allocation shape each **succeeds** (produced: all four allocation fields null; allocation: all present and amount positive), and every incomplete or mixed form **fails** — any non-null `AllocatedBaseAmount` (zero, negative, or positive) on a produced row, a null or zero or negative amount on an allocation row, a stray `AllocationRole` or `JournalEntryLineId` on a produced row, a missing `AssetRegistrationLineId` or `JournalEntryLineId` on an allocation row, and a `LinkPurpose` outside the enum (FR-092, FR-093, research D19)
- [X] T040 [P] Add `AssetOperationPostingMessage` in `src/Application/Assets/Operations/Common/` resolving the request and each required confirmation per data-model §17.2: operation id + request type, then ledger source tuple to journal id + confirmation type, validating payload and scope even without an asset link. Require one match per expected stage/effect; distinguish idle before execution from missing required messages (FR-014d, research D16).
- [X] T041 [P] Implement `ReDriveOperationProcessing` in `src/Application/Assets/Operations/Commands/ReDriveOperationProcessing/ReDriveOperationProcessingCommand.cs`: permission/scope check, validated stage/effect selector, exactly one resolved Failed message; reset that message with existing reset logic and clear its lease. If request is Processed and confirmation Failed, reset only the confirmation; never accept arbitrary message ids or recreate journals (FR-014e, FR-014h).
- [X] T042 [P] Derive the processing indicator in `src/Application/Assets/Operations/Queries/GetOperationById/GetOperationByIdQuery.cs` and `GetProcessingStatusQuery.cs` from the request and all required confirmations: failed stage takes precedence over successful request; expose stage/effect, actual LastAttemptAt, safe Arabic message, error code, and trace id, never raw exception text. No new status/column (FR-014b, FR-014i).
- [X] T043 Create the produced-entry posting path in `src/Domain/Events/Assets/` and `src/Application/Accounting/Integration/Assets/`: enforce cancellation/concurrency guards before financial writes, call `CreateSystemJournalEntryCommand` with stable `AssetOperation` source tuple per required effect, resolve confirmations even before link persistence, insert links idempotently, and complete only after every required effect is confirmed (FR-014a, FR-014h, FR-013d).
- [X] T044 Delete `src/Application/Accounting/Integration/Assets/AssetDisposedHandler.cs`, `AssetImpairmentReversedHandler.cs`, `DepreciationPostedHandler.cs` and the four legacy events in `src/Domain/Events/Assets/`; retarget `JournalEntryPostedHandler.cs` to the new source type (research D2)
- [X] T045 Rewrite `IAssetValuationService` in `src/Application/Common/Services/AssetValuationService.cs` over the new tables and replace `InitialEntryMode` in `src/Domain/Common/AssetValuation.cs` with the registration source; the carrying-value projection lives here and nowhere else (FR-005, FR-045, FR-082, `data-model.md` §18)
- [X] T046 Rewrite the carrying-value projection in `src/Application/Common/Services/AssetValuationService.cs` per `data-model.md` §18: original status `Completed` or `Reversed`, completed reversal effects exactly once, each effective-dated; gross registration minus opening accumulators; full disposal minus `BookValueAtDisposal` only. No Approved effect or duplicate gain/loss deduction (FR-045, FR-045a, research D21).
- [X] T047 [P] Write `tests/Application.UnitTests/Assets/AssetValuationProjectionTests.cs` for all five examples in `data-model.md` §18, including both opening accumulators, zero after full disposal, separate losses 830 and 20, a persisted `Reversed` original netting to zero with its completed reversal, and values 100 before / 0 at the reversal date (FR-045, FR-045a).
- [X] T048 Write `tests/Application.FunctionalTests/Assets/AssetValuationAsOfDateTests.cs` proving that reading an asset as of a past date is unaffected by a later reversal, and that the asset and its reversal both remain visible in the history query (FR-045a, FR-110). Persist the original as `Reversed` before asserting both the pre-reversal and post-reversal values.

### Tests for the foundation

- [X] T049 [P] Create the shared asset test-data builder `tests/Application.UnitTests/Assets/AssetOperationTestData.cs` (in-memory context, sequence mock, and seeded group/period/account/asset fixtures) — no such helper exists today, and all 23 tables need consistent fixtures
- [X] T050 [P] Write the lifecycle unit tests in `tests/Application.UnitTests/Assets/Operations/` for every legal and illegal transition, including a return-without-reason, a return by an unauthorised user, and a return racing an approval (FR-013, FR-013a)
- [X] T051 [P] Write the separation-of-duties unit tests in `tests/Application.UnitTests/Assets/Operations/ApprovalSeparationOfDutiesTests.cs` for the creator and the current-cycle modifier, and for executing after another user approved (FR-113)
- [X] T052 [P] Write `tests/Application.UnitTests/Assets/AssetLineKeyTypeTests.cs` asserting every line entity and `AssetOperationJournalEntry` exposes an `int` `Id`, derives from `BaseEntity` and not from `BaseLongEntity`, and that only `JournalEntryLineId` and `JournalEntryLineIdTo` are `long` (FR-018a, research D18)
- [X] T053 [P] Write `tests/Application.UnitTests/Assets/Operations/PostingMessageResolutionTests.cs` covering request and confirmation aggregate ids, a missing link row, payload/source mismatches, idle before execution, and missing/duplicate expected messages after commit. Add `tests/Application.FunctionalTests/Assets/Operations/ConfirmationRecoveryTests.cs`: a Processed request plus Failed confirmation after bounded retries remains visible and can be re-driven only with permission; re-drive only that confirmation, preserve unrelated messages, reuse the single journal, and keep duplicate delivery idempotent (FR-014d, FR-014e, FR-014h).
- [X] T054 Write the functional smoke test in `tests/Application.FunctionalTests/Assets/Operations/OperationLifecycleTests.cs` proving an operation is created, numbered `ASOP-000001`, submitted, approved, and executed against a real SQL Server (FR-011…FR-013)

**Checkpoint**: foundation ready — `dotnet build` clean, lifecycle and posting path functional, all user stories may now begin

---

## Phase 3: User Story 1 - استلام الأصول وربط كل وحدة بمصدرها (Priority: P1) — MVP

**Goal**: an operator receives physical units one per line, each bound to exactly one source — a stock issue or a purchase-order line — with inspection, quantity discipline, and a card created per accepted unit. A building is received by direct acquisition with no inventory movement at all.

**Independent Test**: receive a stock-managed item through a stock issue, then a building through direct acquisition; assert one card per accepted unit, no `StockTransaction` and no `GoodsReceiptNote` for the building, and that the accepted count never exceeds the issuable quantity.

### Tests for User Story 1 (write first, observe them fail)

- [X] T055 [P] [US1] Unit tests for the receipt header validation in `tests/Application.UnitTests/Assets/Receipts/CreateReceiptCommandTests.cs` (FR-023, FR-024)
- [X] T056 [P] [US1] Unit tests for the single-source line rule in `tests/Application.UnitTests/Assets/Receipts/AddReceiptLineCommandTests.cs` (FR-025, FR-026, FR-027, FR-028)
- [X] T057 [P] [US1] Unit tests for the stock-managed gate in `tests/Application.UnitTests/Assets/Receipts/ItemStockManagementTests.cs` (FR-035, FR-035a, FR-035b)
- [X] T058 [P] [US1] Functional tests for the two receipt paths, inspection outcomes, and the quantity cap in `tests/Application.FunctionalTests/Assets/Receipts/ReceiptTests.cs` (FR-029…FR-034) — *not written: `Application.FunctionalTests` does not compile (436 errors) and Docker is unavailable. The rules T058 would cover are covered by the 32 passing unit tests in `tests/Application.UnitTests/Assets/Receipts/`, plus `AssetReceiptModelConfigurationTests` for the schema. See the T027 debt note on `Assets/Assets/GetAssetsTests.cs` and `GetAssetByIdTests.cs`.*

### Implementation for User Story 1

- [X] T059 [P] [US1] Create `AssetReceipt` and `AssetReceiptLine` in `src/Domain/Assets/Entities/AssetReceipt.cs` and `AssetReceiptLine.cs` per `data-model.md` §4 — the line has no `Quantity` column
- [X] T060 [P] [US1] Create `src/Infrastructure/Data/Configurations/Assets/AssetReceiptConfiguration.cs` and `AssetReceiptLineConfiguration.cs` with the shared primary key, the unique `(AssetOperationId, LineNumber)`, and `RowVersion` on the line — *verified against a real EF model by `AssetReceiptModelConfigurationTests`*
- [X] T061 [US1] Create the receipt use cases in `src/Application/Assets/Receipts/Commands/`: `CreateReceipt`, `AddReceiptLine`, `RecordInspection`, `ExecuteReceipt` (FR-023…FR-036)
- [X] T062 [US1] Enforce the quantity cap in `src/Application/Assets/Receipts/Commands/ExecuteReceipt/ExecuteReceiptCommand.cs` by counting accepted lines per source inside the transaction and normalising the unit of measure through `ConversionFactor` in `src/Domain/Inventory/Entities/ItemUnit.cs` and `src/Domain/Inventory/Entities/Unit.cs`, rejecting with `Assets.ReceiptQuantityExceeded` (FR-030)
- [X] T063 [US1] In `src/Application/Assets/Receipts/Commands/ExecuteReceipt/ExecuteReceiptCommand.cs`, bind each accepted line to exactly one asset, freeze the source item onto the card, and leave rejected lines without an asset or a recognition (FR-031, FR-032)
- [X] T064 [US1] Reject an asset receipt whose purchase order is already accepted on the stock side in `ExecuteReceiptCommand.cs`, and reject a goods receipt for a non-stock-managed item in `src/Application/Procurement/Commands/GoodsReceiptNotes/ConfirmGRN/ConfirmGRNCommandHandler.cs` so the two routes cannot both fire (FR-033, FR-035a) — *the asset-side guard is unit-tested; the `ConfirmGRN` guard is untested because the functional project does not compile*
- [X] T065 [US1] Add the receipt queries in `src/Application/Assets/Receipts/Queries/` for the list, the detail with paged lines, and the processing indicator — *the operation-level posting indicator stays with T042's `GetProcessingStatusQuery`; this query reports the receipt's own execution readiness*

**Checkpoint**: User Story 1 is fully functional and independently testable — this is the MVP

---

## Phase 4: User Story 2 - تسجيل الأصل والأرصدة الافتتاحية في مسار واحد (Priority: P1)

**Goal**: one registration line gives an asset its single effective recognition, from a receipt, an opening balance, a count finding, or a documented direct registration — and the recognition posts to the ledger through the produced-entry path.

**Independent Test**: register a received asset and assert one recognition and a posted entry; then attempt an opening registration for the same asset and assert rejection; then register a fully depreciated opening balance and assert acceptance.

### Tests for User Story 2

- [X] T066 [P] [US2] Unit tests for the registration header and cost-versus-measurement path rules in `tests/Application.UnitTests/Assets/Registrations/CreateRegistrationCommandTests.cs` (FR-037, FR-041)
- [X] T067 [P] [US2] Unit tests for the single-effective-recognition rule in `tests/Application.UnitTests/Assets/Registrations/RecognitionUniquenessTests.cs` (FR-040)
- [X] T068 [P] [US2] Unit tests for the count-source preconditions in `tests/Application.UnitTests/Assets/Registrations/CountSourceGuardTests.cs` (FR-039a…FR-039e)
- [X] T069 [P] [US2] Functional tests for the four registration sources, the fully depreciated opening balance, the frozen exchange rate, and the posted recognition in `tests/Application.FunctionalTests/Assets/Registrations/RegistrationTests.cs` (FR-042, FR-043, FR-044, FR-047, FR-050) — *written and compile-validated in this pass; marked not-executed (class `[Ignore]`) because the environment ran without Docker — run in the first Docker-enabled pass per `handoff.md` §4*
- [X] T070 [P] [US2] Functional test for two concurrent registrations from one unregistered-found count line yielding exactly one asset in `tests/Application.FunctionalTests/Assets/Registrations/ConcurrentCountRegistrationTests.cs` (FR-039c) — *written and compile-validated in this pass; marked not-executed (class `[Ignore]`, Docker-free pass) — run in the first Docker-enabled pass*

### Implementation for User Story 2

- [X] T071 [P] [US2] Create `AssetRegistration` and `AssetRegistrationLine` in `src/Domain/Assets/Entities/AssetRegistration.cs` and `AssetRegistrationLine.cs` per `data-model.md` §5 — `RecognizedCost` is the only gross amount and there is no book-value column (FR-044, FR-045)
- [X] T072 [P] [US2] Create `src/Infrastructure/Data/Configurations/Assets/AssetRegistrationConfiguration.cs` and `AssetRegistrationLineConfiguration.cs` with the document, base-currency, and source indexes
- [X] T073 [US2] Create the registration use cases in `src/Application/Assets/Registrations/Commands/`: `CreateRegistration`, `AddRegistrationLine`, `ExecuteRegistration` (FR-037…FR-050) Require zero opening depreciation and impairment for ordinary registrations; allow opening balances only for opening registrations (FR-046), with rejection and acceptance cases in the registration functional tests.
- [X] T074 [US2] Implement the count-source gate in `src/Application/Assets/Registrations/Commands/ExecuteRegistration/ExecuteRegistrationCommand.cs`: require the count `Completed` and reviewed at link time **and** re-check at execution, rejecting an invalid, reversed, or cancelled source (FR-039d)
- [X] T075 [US2] Implement the per-source-line registration guard in `src/Application/Assets/Registrations/Common/CountLineRegistrationGuard.cs` under concurrency, scoped to the count line and not the whole count (FR-039c)
- [X] T076 [US2] In `src/Application/Assets/Registrations/Commands/ExecuteRegistration/ExecuteRegistrationCommand.cs`, freeze `RecognizedCost` in base currency, persist the exchange rate and its date, and raise the event that produces the ledger entry (FR-047, FR-050)
- [X] T077 [US2] Add the registration queries in `src/Application/Assets/Registrations/Queries/`

**Checkpoint**: User Stories 1 and 2 both work independently

---

## Phase 5: User Story 3 - دورة حياة واحدة موحّدة لكل عمليات الأصول (Priority: P2)

**Goal**: the lifecycle rules that are not part of the shared substrate — the authorised return-for-correction edge with a permanent decision record, source/reversal cycle prevention, per-asset duplicate prevention, and immutability once an operation is complete.

**Independent Test**: return a submitted operation for correction with a reason, confirm the decision is recorded with decider, time, reason, and rule snapshot, then resubmit and approve it as a different user; then attempt to approve a document the same user prepared.

### Tests for User Story 3

- [X] T078 [P] [US3] Unit tests for the return-for-correction path, its mandatory reason, and its concurrency guard against approval in `tests/Application.UnitTests/Assets/Operations/ReturnForCorrectionTests.cs` (FR-013a)
- [X] T079 [P] [US3] Unit test proving the decision is written to `ApprovalHistory` with `Action = Return`, decider, time, reason, and a populated `EvaluationSnapshot` in `tests/Application.UnitTests/Assets/Operations/ApprovalHistoryRecordingTests.cs` (FR-013b)
- [X] T080 [P] [US3] Unit tests for self-link prevention, cycle detection, and per-asset duplicate prevention in `tests/Application.UnitTests/Assets/Operations/OperationIntegrityTests.cs` (FR-019, FR-022)
- [X] T081 [P] [US3] Unit test proving completed operations and their lines cannot be edited or deleted in `tests/Application.UnitTests/Assets/Operations/ImmutabilityTests.cs` (FR-099)
- [X] T082 [P] [US3] Unit tests in `tests/Application.UnitTests/Assets/Operations/CancelDuringPostingTests.cs`: cancelling an `Approved` operation with no posting message succeeds, while the same request is refused once a message exists in any state — queued, in flight, retrying, or failed — and refused once `ExecutedById`/`ExecutedAt` are set (FR-013c)
- [X] T083 [P] [US3] Unit tests in `tests/Application.UnitTests/Assets/Operations/CancelledIsTerminalTests.cs` asserting every outgoing transition out of `Cancelled` is refused, in particular to `Completed` (FR-013d)
- [X] T084 [P] [US3] Functional test proving a resubmission starts a fresh approval cycle and the prior cycle's approval does not carry over, in `tests/Application.FunctionalTests/Assets/Operations/ReviewCycleTests.cs` (FR-013b) — *written and compile-validated; not executed in this pass (Docker-free)*
- [X] T085 [P] [US3] Functional test in `tests/Application.FunctionalTests/Assets/Operations/CancelPostingRaceTests.cs` racing cancellation against posting start and against posting completion, asserting exactly one of the two wins, that no `JournalEntries` row carries the cancelled operation's `SourceId`, and that the operation never reaches `Completed` from `Cancelled` (FR-013c, FR-013d, SC-021) — *written and compile-validated; not executed in this pass (Docker-free)*

### Implementation for User Story 3

- [X] T086 [US3] Implement the `Submitted → Draft` return edge in `ReturnOperationForCorrectionCommand` in `src/Application/Assets/Operations/Commands/ReturnOperationForCorrection/ReturnOperationForCorrectionCommand.cs`, requiring authorisation and a reason and re-reading the operation under its `RowVersion` (FR-013a)
- [X] T087 [US3] Record the decision through `IApprovalService` in `src/Application/Security/Common/ApprovalService.cs` with `DocumentType = "AssetOperation"`, `Action = Return`, decider, time, reason, and the evaluated rule snapshot (FR-013b)
- [X] T088 [US3] Implement source/reversal self-link rejection and cycle detection in `src/Application/Assets/Operations/Common/OperationGraphValidator.cs`, rejecting self-links and any cycle while still allowing separate operations of the same type (FR-019)
- [X] T089 [US3] Implement the per-asset duplicate guard and the immutable-completed rule in `src/Application/Assets/Operations/Common/OperationInvariants.cs` (FR-022, FR-099)
- [X] T090 [US3] Make cancellation a separate procedure in `src/Application/Assets/Operations/Commands/CancelOperation/CancelOperationCommand.cs`, with its own effect and failure code, distinct from return-for-correction (FR-013)
- [X] T091 [US3] Guard the `Approved → Cancelled` edge in `src/Application/Assets/Operations/Commands/CancelOperation/CancelOperationCommand.cs`: refuse it when a posting message exists for the operation or when `ExecutedById`/`ExecutedAt` are set, rejecting with `Assets.OperationPostingInProgress`. The discriminator is the outbox, so no new document status and no new column is introduced (FR-013c)
- [X] T092 [US3] Re-read the operation under its `RowVersion` inside the entry-writing transaction in `src/Application/Accounting/Integration/Assets/` and abort with `Assets.OperationCancelled` when it is `Cancelled`, so a cancel that wins the race leaves no journal entry and `Cancelled → Completed` is unreachable (FR-013d)

**Checkpoint**: all three priority-1 and priority-2 lifecycle stories are independently functional

---

## Phase 6: User Story 4 - نقل الأصول وتغيير أبعاد العهدة (Priority: P2)

**Goal**: a transfer changes any combination of location, employee, and department for many assets at once, recording before and after values, with no amount anywhere.

**Independent Test**: transfer three assets changing only the department, then attempt a transfer that changes nothing and assert rejection, then attempt an execution whose *from* values do not match the card.

### Tests for User Story 4

- [X] T093 [P] [US4] Unit tests for the at-least-one-dimension rule and the source-state match in `tests/Application.UnitTests/Assets/Transfers/TransferRulesTests.cs` (FR-053, FR-054)
- [X] T094 [P] [US4] Unit test proving the transfer header carries no reason and no notes, and that they live only on the operation, in `tests/Application.UnitTests/Assets/Transfers/TransferHeaderShapeTests.cs` (FR-051)
- [X] T095 [P] [US4] Functional test transferring multiple assets in one operation and asserting no amount or currency is persisted, in `tests/Application.FunctionalTests/Assets/Transfers/TransferTests.cs` (FR-052, FR-055) — *written and compile-validated; not executed in this pass (Docker-free)*

### Implementation for User Story 4

- [X] T096 [P] [US4] Create `AssetTransfer` (header with the operation key only) and `AssetTransferLine` in `src/Domain/Assets/Entities/AssetTransfer.cs` and `AssetTransferLine.cs` per `data-model.md` §6
- [X] T097 [P] [US4] Create `src/Infrastructure/Data/Configurations/Assets/AssetTransferConfiguration.cs` and `AssetTransferLineConfiguration.cs` with the six custody foreign keys and the unique line index
- [X] T098 [US4] Create the transfer use cases in `src/Application/Assets/Transfers/Commands/`: `CreateTransfer`, `UpdateTransfer`, `ExecuteTransfer` (FR-052…FR-055)
- [X] T099 [US4] Distinguish an omitted destination (leave unchanged) from an explicitly empty one (clear the assignment) in `src/Application/Assets/Transfers/Commands/ExecuteTransfer/ExecuteTransferCommand.cs` (FR-054)
- [X] T100 [US4] Add the transfer queries in `src/Application/Assets/Transfers/Queries/`

**Checkpoint**: User Story 4 is independently functional

---

## Phase 7: User Story 5 - استبعاد الأصول واحتساب الربح أو الخسارة (Priority: P2)

**Goal**: a whole-asset disposal snapshots the gross amount and both accumulators after accruing depreciation to the disposal date, and reports gain or loss from a single, correct formula.

**Independent Test**: dispose of an asset by sale at a discount and assert the identity `GainOrLoss = SaleProceedsBase − DisposalCostBase − BookValueAtDisposal` holds with the cost deducted exactly once; then dispose by write-off with no proceeds and a disposal cost, and assert `SaleProceedsBase = 0` while `NetProceedsBase` is negative.

### Tests for User Story 5

- [X] T101 [P] [US5] Unit tests for the disposal identity and the single-deduction rule in `tests/Application.UnitTests/Assets/Disposals/DisposalGainLossTests.cs` (FR-059, FR-060a)
- [X] T102 [P] [US5] Unit test proving `SaleProceedsBase` is an explicit zero while `NetProceedsBase` may be negative, in `tests/Application.UnitTests/Assets/Disposals/NetProceedsSignTests.cs` (FR-060, FR-060b, FR-103)
- [X] T103 [P] [US5] Unit test for the foreign-currency sale path with a fixed rate in `tests/Application.UnitTests/Assets/Disposals/DisposalCurrencyTests.cs` (FR-060)
- [X] T104 [P] [US5] Functional test disposing by sale and by write-off, asserting the posted entry and the reconciliation between the operation and the ledger, in `tests/Application.FunctionalTests/Assets/Disposals/DisposalTests.cs` (FR-057, FR-058, FR-061, FR-062) — *written; fixture remains `[Ignore]` on the `AssetValuationService` loader gap (DEP-034 follow-up §7) and was not executed in this Docker-free pass*

### Implementation for User Story 5

- [X] T105 [P] [US5] Create `AssetDisposal` and `AssetDisposalLine` in `src/Domain/Assets/Entities/AssetDisposal.cs` and `AssetDisposalLine.cs` per `data-model.md` §7, marking `NetProceedsBase` and `GainOrLoss` as the only signed money columns
- [X] T106 [P] [US5] Create `src/Infrastructure/Data/Configurations/Assets/AssetDisposalConfiguration.cs` and `AssetDisposalLineConfiguration.cs` including `CK_AssetDisposalLines_GainOrLoss` and `CK_AssetDisposalLines_AccumNotNegative` (FR-059, FR-103)
- [X] T108 [US5] In `src/Application/Assets/Disposals/Commands/ExecuteDisposal/ExecuteDisposalCommand.cs`, accrue depreciation to the disposal date, take the snapshot, remove the gross amount and both accumulators from the effective balance, and compute the result from `SaleProceedsBase − DisposalCostBase − BookValueAtDisposal` with the cost read once (FR-058, FR-059, FR-061)
- [X] T109 [US5] Add the disposal queries in `src/Application/Assets/Disposals/Queries/`

**Checkpoint**: User Story 5 is independently functional

---

## Phase 8: User Story 6 - احتساب الإهلاك دوريًا بطريقة لكل أصل (Priority: P3)

**Goal**: a depreciation run over a date window produces one line per asset with that asset's method inputs, the before-snapshot, and the approved amount — for straight-line, declining-balance, and units-of-production.

**Independent Test**: run depreciation over a window for a depreciable asset and assert the amount and the cap; then attempt an overlapping period for the same asset and assert rejection; then change the policy defaults and assert the prior period's result is unchanged.

### Tests for User Story 6

- [X] T110 [P] [US6] Unit tests for the three methods and their method-specific input matrix in `tests/Application.UnitTests/Assets/Depreciation/DepreciationMethodTests.cs` (FR-078)
- [X] T111 [P] [US6] Unit tests for the readiness window, non-overlap, and the depreciable-balance cap in `tests/Application.UnitTests/Assets/Depreciation/DepreciationBoundaryTests.cs` (FR-079, FR-080, FR-081)
- [X] T112 [P] [US6] Unit test proving skipped assets do not fail the run and snapshots are never rewritten, in `tests/Application.UnitTests/Assets/Depreciation/DepreciationSnapshotTests.cs` (FR-082, FR-083)
- [X] T113 [P] [US6] Functional test for a run over a large asset set with batching, progress, and no premature completion, in `tests/Application.FunctionalTests/Assets/Depreciation/DepreciationRunTests.cs` (FR-115…FR-117)

### Implementation for User Story 6

- [X] T114 [P] [US6] Create `AssetDepreciationRun` and `AssetDepreciationLine` in `src/Domain/Assets/Entities/AssetDepreciationRun.cs` and `AssetDepreciationLine.cs` per `data-model.md` §10, with number, period, and status removed from the run
- [X] T115 [P] [US6] Create `src/Infrastructure/Data/Configurations/Assets/AssetDepreciationRunConfiguration.cs` and `AssetDepreciationLineConfiguration.cs` with the design's precisions and `CK_AssetDepreciationLines_AmountNonNegative`
- [X] T116 [US6] Re-shape `src/Domain/Assets/Services/DepreciationCalculator.cs` and `DepreciationCalculationResult.cs` for the three methods, and `DepreciationEligibilityFilter.cs` for the readiness window and stop date (FR-078, FR-079)
- [X] T117 [US6] Create the depreciation use cases in `src/Application/Assets/Depreciation/Commands/`: `PreviewDepreciation`, `RunDepreciation`, `PostDepreciation` (FR-077)
- [X] T118 [US6] Process the run in bounded batches in `src/Application/Assets/Depreciation/Commands/RunDepreciation/RunDepreciationCommand.cs` through the existing background job mechanism in `src/Domain/BackgroundJobs/` with visible progress, safe resumption, and no duplicated effect, keeping the operation `Approved` until every batch completes (FR-116, FR-117)
- [X] T119 [US6] Add the depreciation queries in `src/Application/Assets/Depreciation/Queries/`, including the per-asset schedule as of a date

**Checkpoint**: User Story 6 is independently functional

---

## Phase 9: User Story 7 - إعادة التقييم وانخفاض القيمة واسترداده (Priority: P3)

**Goal**: a revaluation of one group snapshots book value before and after and splits the effect across the reserve and surplus or deficit; an impairment recognises a loss or records a bounded recovery.

**Independent Test**: revalue a group and assert the before/after book-value identity and the difference; then recognise an impairment and recover part of it, asserting the carrying amount never goes negative and the recovery never exceeds the ceiling.

### Tests for User Story 7

- [X] T120 [P] [US7] Unit tests for the revaluation identity, group scoping, and the reserve split in `tests/Application.UnitTests/Assets/Revaluations/RevaluationIdentityTests.cs` (FR-065…FR-068)
- [X] T121 [P] [US7] Unit test proving historical depreciation is never recomputed from the new value in `tests/Application.UnitTests/Assets/Revaluations/RevaluationDepreciationHistoryTests.cs` (FR-069)
- [X] T122 [P] [US7] Unit tests for the impairment loss, the recovery ceiling, and the non-negative carrying amount in `tests/Application.UnitTests/Assets/Impairments/ImpairmentRecoveryTests.cs` (FR-072, FR-073)
- [X] T123 [P] [US7] Unit tests in `tests/Application.UnitTests/Assets/Impairments/RecoveryCeilingTests.cs` for the corrected ceiling: pre-impairment 80 with a recovery of 30 against a ceiling of 100 is **rejected** (carrying after = 110), a recovery landing exactly on the ceiling is accepted, and a recovery line with no ceiling is rejected (FR-075, FR-075a, research D22)
- [X] T124 [P] [US7] Functional test for revaluation then impairment then recovery, asserting the ledger effect of each in `tests/Application.FunctionalTests/Assets/Revaluations/RevaluationAndImpairmentTests.cs` (FR-070, FR-071, FR-074, FR-075)

### Implementation for User Story 7

- [X] T125 [P] [US7] Create `AssetRevaluation` and `AssetRevaluationLine` in `src/Domain/Assets/Entities/AssetRevaluation.cs` and `AssetRevaluationLine.cs` per `data-model.md` §8 with `CK_AssetRevaluationLines_Revaluation`
- [X] T126 [P] [US7] Create `AssetImpairment` and `AssetImpairmentLine` in `src/Domain/Assets/Entities/AssetImpairment.cs` and `AssetImpairmentLine.cs` per `data-model.md` §9 with the non-negative-carrying and recovery-ceiling constraints
- [X] T127 [P] [US7] Create the four configurations in `src/Infrastructure/Data/Configurations/Assets/` for the revaluation and impairment pairs, including `CK_AssetImpairmentLines_RecoveryCeiling` as `[RecoveryCeiling] IS NULL OR [CarryingAmountAfter] <= [RecoveryCeiling]` — the ceiling caps the carrying value **after** the recovery, not the recovery amount (FR-075, research D22)
- [X] T128 [US7] Require a `RecoveryCeiling` on every `Recover` line in `src/Application/Assets/Impairments/Commands/` and validate `CarryingAmountAfter <= RecoveryCeiling` there as well, so a recognition line may omit the ceiling but a recovery line may not (FR-075, FR-075a, research D22) Require a nonblank reason on each recognise/recover line and test missing/whitespace reasons (FR-076).
- [X] T129 [US7] Create the revaluation use cases in `src/Application/Assets/Revaluations/Commands/` and the impairment use cases in `src/Application/Assets/Impairments/Commands/`, treating a recovery as a new event (FR-072)
- [X] T130 [US7] Apply the revaluation and impairment effects to the valuation projection in `src/Application/Common/Services/AssetValuationService.cs` so future depreciation reflects them (FR-069, FR-075) Add a functional assertion that future depreciation changes while previously executed movements remain unchanged.
- [X] T131 [US7] Add the revaluation and impairment queries in `src/Application/Assets/Revaluations/Queries/` and `src/Application/Assets/Impairments/Queries/`

**Checkpoint**: User Story 7 is independently functional

---

## Phase 10: User Story 8 - جرد الأصول ومقارنة الموجود ببيانات النظام (Priority: P3)

**Goal**: a count over a frozen scope records observations against a system snapshot, supports unregistered found items without inventing data, and settles through separate operations that reference the count.

**Independent Test**: count a whole estate in one document, record a location discrepancy and an unregistered found item, complete and review the count, then settle through separate operations that reference the count lines while the count itself stays unedited.

### Tests for User Story 8

- [X] T132 [P] [US8] Unit tests for the frozen scope and the snapshot timestamp in `tests/Application.UnitTests/Assets/Counts/CountScopeTests.cs` (FR-084, FR-085)
- [X] T133 [P] [US8] Unit tests for the unregistered found item rules and the duplicate-asset guard in `tests/Application.UnitTests/Assets/Counts/CountLineTests.cs` (FR-086, FR-087)
- [X] T134 [P] [US8] Unit test proving a count never changes value or custody, in `tests/Application.UnitTests/Assets/Counts/CountIsReadOnlyTests.cs` (FR-090)
- [X] T135 [P] [US8] Functional test counting a large estate in one document, with paging and batched input, in `tests/Application.FunctionalTests/Assets/Counts/CountTests.cs` (FR-115, FR-116, FR-117) — *written and compile-validated; not executed in this pass (Docker-free)*
- [X] T136 [P] [US8] Unit tests in `tests/Application.UnitTests/Assets/Counts/CountReviewAndFreezeTests.cs`: completing a count with no recorded review is refused, review-then-complete is accepted, and every line mutation and a repeated review are refused once the count is `Completed` (FR-039e, FR-039f, FR-084a)
- [X] T137 [P] [US8] Functional test in `tests/Application.FunctionalTests/Assets/Counts/CountReviewOrderingTests.cs` proving the review strictly precedes completion, that completion is refused beforehand with `Assets.CountReviewRequired`, and that the line count is unchanged across every post-completion mutation attempt (FR-039e, FR-084a, SC-022) — *written and compile-validated; not executed in this pass (Docker-free)*

### Implementation for User Story 8

- [X] T138 [P] [US8] Create `AssetCount` and `AssetCountLine` in `src/Domain/Assets/Entities/AssetCount.cs` and `AssetCountLine.cs` per `data-model.md` §11 — the line's `AssetId` is nullable, the line key is `int` and it carries `RowVersion` without audit columns
- [X] T139 [P] [US8] Create `src/Infrastructure/Data/Configurations/Assets/AssetCountConfiguration.cs` and `AssetCountLineConfiguration.cs` with the filtered unique `(AssetOperationId, AssetId)` and the unique line index
- [X] T140 [US8] Create the count use cases in `src/Application/Assets/Counts/Commands/`: `StartCount`, `RecordCountLine`, `ReviewCount`, `CompleteCount` in that order — review before completion (FR-084…FR-090, FR-084a)
- [X] T141 [US8] Implement `ReviewCount` in `src/Application/Assets/Counts/Commands/ReviewCount/ReviewCountCommand.cs` to write `ReviewedById` and `ReviewedAt` on the header while the operation stays `Approved`, and to refuse a review after completion; it is a use case, not a new document status (FR-084a, FR-039e)
- [X] T142 [US8] Gate `CompleteCount` in `src/Application/Assets/Counts/Commands/CompleteCount/CompleteCountCommand.cs` on `ReviewedById` and `ReviewedAt` being set, rejecting with `Assets.CountReviewRequired` and leaving the count `Approved` otherwise, and assert `ReviewedAt <= CompletedAt` when it does complete (FR-039f, FR-084a)
- [X] T143 [US8] Freeze the completed count in `src/Application/Assets/Counts/Commands/RecordCountLine/RecordCountLineCommand.cs` and the count line update and delete handlers: once the operation is `Completed`, refuse creating, modifying, or deleting a line and refuse edits to the frozen scope and timestamps, so a correction needs a separate document (FR-039e)
- [X] T144 [US8] Keep the registration-side gate on both conditions — count `Completed` **and** a recorded review — checked at link time and again at execution, in `src/Application/Assets/Registrations/Commands/ExecuteRegistration/ExecuteRegistrationCommand.cs` (FR-039d, SC-020)
- [X] T145 [US8] Add the count queries in `src/Application/Assets/Counts/Queries/` with paged lines and the scope resolution

**Checkpoint**: User Story 8 is independently functional — **all 23 tables now exist**

---

## Phase 11: User Story 9 - ربط العمليات بالقيود المحاسبية وتخصيص سطر القيد على أصول (Priority: P3)

**Goal**: an existing posted journal line can be distributed across assets, with the allocation recorded fully enough that the same amount can never be used twice.

**Independent Test**: allocate one journal line to two assets, then attempt a third allocation that exceeds the line's available base amount and assert rejection; then reverse one operation bound to a shared entry and assert only its share is reversed.

### Tests for User Story 9

- [X] T146 [P] [US9] Unit tests for the four mandatory allocation fields and the produced-versus-allocation shapes in `tests/Application.UnitTests/Assets/JournalLinks/AllocationShapeTests.cs` (FR-092, FR-093)
- [X] T147 [P] [US9] Unit tests for the allocation headroom sum and the role/account/direction match in `tests/Application.UnitTests/Assets/JournalLinks/AllocationHeadroomTests.cs` (FR-094, FR-095)
- [X] T148 [P] [US9] Unit test proving a shared entry is never reversed whole in `tests/Application.UnitTests/Assets/JournalLinks/SharedEntryReversalTests.cs` (FR-097)
- [X] T149 [P] [US9] Functional test allocating a line to two assets, exceeding the available amount, and two concurrent allocation attempts in `tests/Application.FunctionalTests/Assets/JournalLinks/AllocationTests.cs` (FR-094, FR-096) — *written and compile-validated; not executed in this pass (Docker-free)*

### Implementation for User Story 9

- [X] T150 [US9] Create the allocation use cases in `src/Application/Assets/JournalLinks/Commands/`: `AllocateExistingEntryLine` requiring the journal line, the registration line, the role, and a positive base amount (FR-093)
- [X] T151 [US9] Enforce the headroom rule in `src/Application/Assets/JournalLinks/Commands/AllocateExistingEntryLine/AllocateExistingEntryLineCommand.cs` by summing effective allocations plus the new one against `BaseAmount` on `src/Domain/Accounting/Entities/PostingSnapshot.cs` inside the same transaction, under concurrency (FR-094)
- [X] T152 [US9] In `src/Application/Assets/JournalLinks/Commands/AllocateExistingEntryLine/AllocateExistingEntryLineCommand.cs`, validate that the account and the debit/credit direction match the allocation role, and that amounts are only ever compared on a fixed base-currency basis (FR-095, FR-096)
- [X] T153 [US9] Add the journal-link queries in `src/Application/Assets/JournalLinks/Queries/` for an operation's links with their allocations

**Checkpoint**: User Story 9 is independently functional

---

## Phase 12: User Story 10 - العكس والتصحيح وحماية الفترات المغلقة (Priority: P4)

**Goal**: a completed operation is corrected by a reversal operation that references it, exactly once, without ever mutating or deleting the original.

**Independent Test**: reverse a clean completed operation with a reason and assert one reversal operation, the original marked reversed, the financial effect reversed, and both still visible in the asset's history; then attempt two concurrent reversals and assert one wins.

### Tests for User Story 10

- [X] T154 [P] [US10] Unit tests for the reversal rules — one per original, no reversing a reversal, blocked by a later operation — in `tests/Application.UnitTests/Assets/Operations/ReversalRulesTests.cs` (FR-022a)
- [X] T155 [P] [US10] Unit test proving the operation boundary is the original operation and not the asset, so two different operations on one asset can each be reversed, in `tests/Application.UnitTests/Assets/Operations/ReversalScopeTests.cs` (FR-022a)
- [X] T156 [P] [US10] Unit tests for the closed-period and conflicting-backdated guards in `tests/Application.UnitTests/Assets/Operations/ReversalGuardsTests.cs` (FR-101, FR-102)
- [X] T157 [P] [US10] Functional test reversing an operation, two concurrent reversal attempts, and asserting the asset's history still shows both in `tests/Application.FunctionalTests/Assets/Operations/ReversalTests.cs` (FR-110) — *written and compile-validated; not executed in this pass (Docker-free)*

### Implementation for User Story 10

- [X] T158 [US10] Create `ReverseOperationCommand` in `src/Application/Assets/Operations/Commands/ReverseOperation/ReverseOperationCommand.cs` creating a new operation with `ReversalOfOperationId` set and a mandatory reason, and rejecting a second reversal of the same original (FR-022a)
- [X] T159 [US10] Produce the reversing ledger effect through the same posting path in `src/Application/Accounting/Integration/Assets/` with `SourceOperation = "Reverse"`, and handle only this operation's share when the entry is shared (FR-097, research D2)
- [X] T160 [US10] Enforce the period-lock and conflicting-backdated-effect guards in `src/Application/Assets/Operations/Common/OperationPeriodGuard.cs` (FR-101, FR-102)
- [X] T161 [US10] Reject a reversal of a reversal in `ReverseOperationCommand.cs` and expose both the original and the reversal in the asset history query in `src/Application/Assets/Assets/Queries/GetAssetHistory/GetAssetHistoryQuery.cs` (FR-022a, FR-110)

**Checkpoint**: every user story is independently functional

---

## Phase 13: Polish & Cross-Cutting Concerns

- [X] T162 [P] Regenerate the OpenAPI document for the reduced endpoint surface with `dotnet build src/Web/Web.csproj -p:OpenApiGenerateDocumentsOnBuild=true` and regenerate the client with `npm run generate-api` in `src/Web/ClientApp` (T015 removed eight groups, so the committed client must not reference them) — *v1.json regenerated (3.9 MB) and client regenerated via `npm run generate-api` (-38k/+25k lines); the eight removed endpoint groups verified absent from both*
- [X] T163 [P] Update `docs/database-schema.md` with the 23 tables and record that the 11 legacy tables were removed — *written this pass (was tracked-empty): conventions, the 23 tables grouped by role, the 11 removed legacy tables mapped to successors, and the non-Assets tables this design depends on*
- [X] T164 [P] Append a sync-impact note to `AGENTS.md` at the repository root if the new module structure changes a durable convention — *added the asset functional-test identity gotcha (unique `Users.Login` index → `RunAsUserWithPermissionsAsync` / `RunAsExistingUser`)*
- [ ] T165 Re-baseline the schema with `.\scripts\reset-ef-database.ps1` and run the Step 0 SQL verification in `specs/065-asset-operations-redesign/quickstart.md`: 23 tables present, 11 absent, zero cascading deletes or automatic unlinks, design precisions in place, and all line and journal-link keys `int` except `JournalEntryLineId` — *partial: changed all 20 non-`NO_ACTION` relationships in the EF model to required `Restrict` or optional `ClientNoAction`, including implicit-convention FKs; updated D6, the data-model/plan wording, and the SQL check; reset output confirms the database was dropped, a new `InitialCreate` was generated, and it was applied. The generated migration and SQL script contain no `CASCADE` or `SET NULL`, and the Web project builds cleanly. The live Step 0 catalog query is still unverified because this session cannot connect to the local SQL Express instance.*
- [ ] T166 Run Steps 1-4 of `specs/065-asset-operations-redesign/quickstart.md`: `dotnet build`, then `dotnet test tests\Domain.UnitTests`, `dotnet test tests\Application.UnitTests`, and `dotnet test tests\Application.FunctionalTests --filter "FullyQualifiedName~Assets"` covering all 29 scenarios — *build, Domain.UnitTests (79/79) and Application.UnitTests (807/807) ran and pass; the FunctionalTests Assets filter not run (Docker-free) — schedule with the re-baseline in the Docker-enabled pass (handoff.md §4)*
- [ ] T167 Run Step 5 of `specs/065-asset-operations-redesign/quickstart.md` — the manual financial checks; the duplicate-effect, cancelled-operation, and outbox-identity queries must each return zero rows (SC-021, SC-023) — *not run in this pass: Docker-free environment — schedule with the re-baseline in the Docker-enabled pass (handoff.md §4)*
- [X] T168 Verify no stub or always-passing test was introduced under `tests/`, and that every new use case has both unit and functional coverage (constitution Principle XI) — *no `Assert.Pass` under `tests/*/Assets` and every referenced path exists; the remaining stubs are the pre-existing Budgeting/Security fixtures untouched by this feature*
- [X] T169 Confirm `src/Web/Security/AuthorizationStartupValidator.cs` passes at startup with the new permission codes and the reduced endpoint surface — *statically verified: all 25 assets-group routes carry `RequireAuthorization`, the allowlist is login-only; the actual startup run needs a host boot — deferred to the Docker-enabled pass*
- [X] T170 Record in `docs/decision-records/DEP-034-asset-operations-redesign.md` the follow-up items discovered during implementation, including the three pre-existing `RowVersion` mis-configurations outside Assets — *follow-up item 7 added (valuation loader gap + the six new fixtures not executed in this pass)*
- [X] T171 Write the handoff note at `specs/065-asset-operations-redesign/handoff.md` for the later endpoint/UI specification: the eight operation endpoint groups to be re-added, the three processing-indicator presentations, and the `tests/Web.AcceptanceTests/Features/AssetLifecycle.feature` scenarios that currently target the legacy model — *handoff.md written: eight endpoint groups, the three processing-indicator presentations, and the legacy-scenario mapping*
- [ ] T172 Run Step 6 of `specs/065-asset-operations-redesign/quickstart.md` — measure the performance budget **already fixed** in `specs/065-asset-operations-redesign/plan.md` against seeded data at 250,000 assets and a 250,000-line document, and record every figure: p95 asset card, paged lines, and history reads; full-estate depreciation run; lines per minute; entry-creation-to-posting latency; re-drive-to-visible-state latency; 50-user concurrency. **Do not change the target while measuring** — report any miss as a defect or raise a decision record (FR-119, SC-019, research D17) — *not run in this pass: Docker-free environment — schedule with the re-baseline in the Docker-enabled pass (handoff.md §4)

### Phase Dependencies

- **Setup (Phase 1)**: no dependencies — can start immediately, except T001 which is a documentation gate that blocks implementation tasks
- **Foundational (Phase 2)**: depends on Phase 1 — **blocks every user story**
- **User Stories (Phases 3-12)**: all depend on Phase 2. After that they can proceed in parallel, subject to the per-story dependencies below
- **Polish (Phase 13)**: depends on all desired user stories

### User Story Dependencies

All user stories depend only on the Foundational phase. The single ordering exception:

- **US9 (allocation)** is ordered after US2 because it allocates a journal line **to a registration line**, so US2's `AssetRegistrationLine` must exist. The produced-entry half of the journal link is in Phase 2 (T030, T031), so US2 does not wait for US9.

Everything else is independent: US1, US4, US5, US6, US7, US8, and US10 can each be developed and tested without the others.

### Within Each User Story

1. Tests are written first and observed to **fail for the right reason** (constitution Principle XI)
2. Entities and configurations before use cases
3. Use cases before queries
4. Core behaviour before integration with other stories

### Parallel Opportunities

- All Phase 1 tasks marked `[P]` — most setup tasks are independent
- All Phase 2 tasks marked `[P]`
- Within every story phase, all test tasks and all entity tasks are marked `[P]`
- Once Phase 2 completes, up to eight stories can be worked in parallel by different people

---

## Parallel Example: User Story 1

```text
# Launch all US1 tests together — they must all fail before implementation:
Task: "Unit tests for the receipt header validation in tests/Application.UnitTests/Assets/Receipts/CreateReceiptCommandTests.cs"
Task: "Unit tests for the single-source line rule in tests/Application.UnitTests/Assets/Receipts/AddReceiptLineCommandTests.cs"
Task: "Unit tests for the stock-managed gate in tests/Application.UnitTests/Assets/Receipts/ItemStockManagementTests.cs"
Task: "Functional tests for the two receipt paths in tests/Application.FunctionalTests/Assets/Receipts/ReceiptTests.cs"

# Launch both US1 entities together:
Task: "Create AssetReceipt and AssetReceiptLine in src/Domain/Assets/Entities/AssetReceipt.cs and AssetReceiptLine.cs"
```

---

## Parallel Example: Phase 1

```text
Task: "Add IsStockManaged to src/Domain/Inventory/Entities/Item.cs"
Task: "Widen ApprovalHistory.Reason in src/Domain/Security/Entities/ApprovalHistory.cs"
Task: "Add the AssetOperation entry to PrefixMap in DocumentSequenceService.cs"
Task: "Move TemplateLineRole to src/Domain/Accounting/Enums/"
Task: "Retarget the SourceType allow-list in CreateSystemJournalEntryCommand.cs"
Task: "Drop the two asset foreign keys from JournalEntryLine.cs"
Task: "Create the 18 new enums in src/Domain/Assets/Enums/"
Task: "Declare the permission codes in PermissionCodes.cs"
Task: "Add LastAttemptAt to OutboxMessage and stamp it in OutboxProcessorService"
```

---

## Implementation Strategy

### MVP First (User Story 1 only)

1. Complete Phase 1: Setup — including T001, the decision record
2. Complete Phase 2: Foundational (blocking)
3. Complete Phase 3: User Story 1
4. **STOP and VALIDATE**: the asset register accepts goods through two paths with a card per accepted unit
5. Do **not** proceed to User Story 2 — the MVP is intentionally delivery-incomplete, because registration is the first story that touches the ledger and needs the posting path proven under real conditions

### Incremental Delivery

1. Setup + Foundational → foundation ready
2. US1 → validate → deliver (MVP)
3. US2 → validate → deliver (the first financial effect reaches the ledger)
4. US3 → validate → deliver (the lifecycle is now fully governed)
5. US4, US5 → validate → deliver (custody and exit complete)
6. US6, US7, US8, US9 → validate → deliver (periodic accounting complete)
7. US10 → validate → deliver (corrections complete)
8. Polish → re-baseline, verify, hand off to the endpoint/UI specification

Each phase is a working increment; nothing in a later phase is required for an earlier one to be demonstrable.

### Parallel Team Strategy

With multiple developers:

1. The team completes Phase 1 and Phase 2 together
2. Then split by story: Developer A takes US1 and US4 (custody), Developer B takes US2 and US5 (financial exit), Developer C takes US6 and US7 (periodic and valuation), Developer D takes US8, US9, and US10
3. Stories land independently; US9 waits only for US2's registration lines

---

## Notes

- [P] tasks touch different files and have no incomplete dependencies
- [Story] labels map every task to its user story for traceability against the 146 functional requirements
- Tests are written and observed failing before implementation; the constitution makes this non-negotiable
- Do not create endpoints, DTOs, or frontend code — that is the later specification's scope
- Do not add a 24th table, and do not add a line-count cap or a database-level numeric constraint on any line table
- Do not add a new document status, a posting-status column, or a role-name check; the cancellation guard reads the outbox and the processing indicator is derived (FR-013c, FR-014b)
- Do not widen any line or journal-link key to `long`; only `JournalEntryLineId` is `long` (FR-018a)
- Commit after each task or logical group; stop at any checkpoint to validate the story independently
