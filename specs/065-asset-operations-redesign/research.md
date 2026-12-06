# Phase 0 Research — إعادة تصميم عمليات الأصول

**Branch**: `065-asset-operations-redesign` | **Date**: 2026-09-25 | **Spec**: [spec.md](spec.md)

All findings below were read from the repository. Every decision cites the evidence that forced it.

---

## D1 — Exchange-rate and depreciation precision: the design's values win, and the comparison boundary stays in base amounts

**Decision.** Apply the design's precisions verbatim in the Assets module: amounts `decimal(23,2)`; exchange rates `decimal(23,10)`; remaining life in months `decimal(18,6)`; depreciation rate `decimal(18,10)`; production units `decimal(19,4)`; percentage `decimal(5,2)`. Express them with `HasColumnType("decimal(p,s)")`, the dominant repository style (161 of 174 decimal declarations). Do **not** change the Accounting module.

**Rationale.** The repository stores every exchange rate at `decimal(18,6)` (`JournalEntryLineConfiguration.cs:19-20`, `ExchangeRateConfiguration.cs:32-34`, `StockTransactionConfiguration.cs:30`, `ItemUnitConfiguration.cs:16`) and never uses `decimal(23,10)` (0 occurrences). `AssetGroup.DepreciationRate` is currently `HasPrecision(18,6)` (`AssetGroupConfiguration.cs:35`), not the design's `(18,10)`. So the design and the existing code disagree.

The disagreement is harmless provided the **comparison** never crosses the precision boundary. FR-094 (allocations may not exceed the available journal-line amount) and FR-096 (no cross-currency summation) are both money comparisons, and money is `decimal(23,2)` on **both** sides: the asset allocation (`AllocatedBaseAmount`) and the accounting line (`PostingSnapshotLine.BaseAmount`, `JournalEntryConfiguration.cs:62`). The rate columns are only ever *replayed* to reproduce a conversion, never compared for magnitude across modules. Widening the asset rate to `(23,10)` therefore adds fidelity without creating a rounding seam.

**Alternatives considered.**
- Follow the repository instead of the design and use `(18,6)` for asset rates — rejected: the spec records the design's precision as settled, and the design exists to fix the ambiguity.
- Change Accounting to `(23,10)` for symmetry — rejected: out of scope, and it would touch posted financial columns.
- Compare allocations in the asset rate — rejected: violates FR-096.

**Follow-up.** Recorded in the plan's risk table; needs a decision record because it deviates from the surrounding code convention.

---

## D2 — All asset posting goes through the system-entry command, and the three legacy direct-write handlers are deleted

**Decision.** Every asset ledger effect is created by `CreateSystemJournalEntryCommand` with `SourceType = "AssetOperation"`, `SourceOperation ∈ {Create, Reverse}`, and the idempotency tuple `(SourceType, SourceId, SourceAttempt, SourceOperation)`. Delete `AssetDisposedHandler`, `AssetImpairmentReversedHandler`, and `DepreciationPostedHandler`.

**Rationale.** Three facts forced this.
1. The new design has exactly one posting gateway in its own vocabulary: `AssetOperationJournalEntries` (FR-091) linking a produced entry or an allocation of an existing one. Per FR-033/FR-050/FR-100 the effect must be created once and never duplicated, which is precisely the D04 filtered unique index on `JournalEntryConfiguration.cs:93-95`.
2. `CreateSystemJournalEntryCommand` already enforces the financial gates FR-101/FR-104 need: balance check (`:78-82`), period exists and unlocked (`:84-91`), year `Open` (`:93-100`), date within period (`:102-103`), and idempotent recovery on `DbUpdateException` (`:127-147`).
3. The three legacy handlers are unsafe against the new spec: they build `JournalEntry` rows **without** `SourceType`/`SourceId`/`SourceAttempt`/`SourceOperation`, so the idempotency index does not apply; they hardcode `ExchangeRate = 1` (`AssetDisposedHandler.cs:71,84,96,110`), which violates FR-104; two of them create entries already `Posted` without a `PostingSnapshot`, which loses the frozen conversion facts the new model depends on; and none raise `JournalEntryPosted`, so `JournalEntryPostedHandler` never runs for them.

**Alternatives considered.**
- Keep the handlers and extend them — rejected: they cannot satisfy FR-094's allocation accounting or FR-100's exactly-once rule, and they are the reason the current module has an unregistered exception shape.
- Add an assets-owned posting service — rejected: it would duplicate the gate logic and create a second path to the ledger, which Principle II forbids.

**Required change.** `CreateSystemJournalEntryCommand.cs:37-42,54-55` allow-list must gain `"AssetOperation"` and drop `"AssetTransaction"` and `"AssetOpeningBalanceBatch"`; the new D04 tuple column set is unchanged.

---

## D3 — Return-for-correction is recorded in the existing `ApprovalHistory`, and its `Reason` column is widened

**Decision.** FR-013b is satisfied by writing to `Security.ApprovalHistory` with `DocumentType = "AssetOperation"`, `Action = ApprovalAction.Return` (value 3), `ApproverUserId`, `DecisionAt`, `Reason`, and `EvaluationSnapshot`. Widen `ApprovalHistory.Reason` from `nvarchar(500)` to `nvarchar(1000)`. No new table.

**Rationale.**
- `ApprovalHistory` already has exactly the required shape: `ApprovalHistory.cs:6-21` declares `DocumentType`, `DocumentId`, `ApprovalStep`, `Action` (`ApprovalAction`), `ApproverUserId`, `RequiredRole`, `Decision`, `DecisionAt`, `Reason`, `EvaluationSnapshot nvarchar(max)`, `RowVersion`, plus the four audit columns, and it is indexed on `(DocumentType, DocumentId)` (`ApprovalHistoryConfiguration.cs:36-38`). That is the constitution's Principle VIII decision history.
- `ApprovalAction.Return = 3` already exists (`ApprovalAction.cs:8`) but has **zero call sites** — the enum member is waiting for exactly this use.
- The width mismatch is real: `AssetOperations.Reason` must hold up to 1000 characters (design §4, FR-014) while `ApprovalHistory.Reason` is `nvarchar(500)` (`ApprovalHistoryConfiguration.cs:27-28`). Widen the column: widening is non-breaking for other modules.

**Two defects to fix while here.**
- `IApprovalService.ValidateAndRecordAsync` never assigns `Action` (`ApprovalService.cs:41-55`), so every row it writes persists `Action = Submit(0)`. FR-013b depends on the action, so the assets path must set it explicitly (fixing the shared service is in scope because the asset flow uses it).
- `EvaluationSnapshot` currently carries only `{ Sequence, RequiredRole, ApproverRoleId }` (`ApprovalService.cs:34-39`). FR-013b requires the *applied* rule snapshot, so the asset approval call must pass the evaluated rule set; the payload shape is widened for that call only.

**Alternatives considered.**
- Add an assets-owned decision table — rejected: duplicates an existing constitution-mandated history, violating Principle II.
- Reuse `WorkflowHistory` — rejected: it is keyed to `WorkflowInstanceId` and is only populated when a step opts into approval rules (`WorkflowEngine.cs:86-104`); assets do not run a workflow instance.

---

## D4 — One document sequence for operations, and the template-role enum must move out of the Assets namespace

**Decision.** Replace the seven asset sequences (`AssetTransfer` TRF, `AssetDisposal` DSP, `AssetRevaluation` REV, `AssetImpairment` IMP, `AssetPhysicalCount` CNT, `AssetDepreciationRun` DEP) with a single `AssetOperation` sequence, prefix `ASOP`, and delete the old rows. Move `TemplateLineRole` from `src/Domain/Assets/Enums/` to `src/Domain/Accounting/Enums/`.

**Rationale.**
- `DocumentSequenceService.PrefixMap` (`DocumentSequenceService.cs:10-45`) is a hard-coded dictionary of 32 PascalCase keys; a missing key throws `DocumentSequenceException` (`:54-55`). A new key `AssetOperation` must be added or every operation-number generation fails. The format is `$"{prefix}-{CurrentNumber:D6}"` (`:80`), producing e.g. `ASOP-000001`, which satisfies the design's `string(50)` unique `OperationNumber`.
- One sequence is required by the design: the number lives on `AssetOperations` (FR-011), not on the eight specialised headers, so per-type numbers would contradict the model.
- `TemplateLineRole` is consumed only by `src/Domain/Accounting/Entities/JournalEntryTemplateLine.cs` (via `JournalEntryTemplateLine.cs:1`) and by **no** assets code. Leaving it under `Domain/Assets/Enums` while deleting the rest of that folder breaks Accounting — a latent landmine that must be fixed in the same change.

**Also removed.** `RetireObsoleteDepreciationRunSequenceAsync` (`ApplicationDbContextInitialiser.cs:255-270`) exists solely to rename the old `DepreciationRun` sequence; it becomes dead and is deleted. The seeds' `FiscalYearId = 2` hard-coding (`DocumentSequenceSeedData.cs:13-46`) is retained as-is because `DocumentSequenceService` ignores `FiscalYearId` and `ResetPolicy` when looking up (`:60`).

---

## D5 — Every one of the 23 tables carries `RowVersion`, and the four existing mis-configurations must not be repeated

**Decision.** Declare `public byte[] RowVersion { get; set; } = [];` and configure `builder.Property(e => e.RowVersion).IsRowVersion();` on all 23 tables. On the five surviving tables, add the missing `IsRowVersion()` where absent.

**Rationale.** The convention is established (96 entity files declare it, 92 configurations enable it; SQL Server `rowversion` does the work — `AssetConfiguration.cs:60-61`, snapshot `ApplicationDbContextModelSnapshot.cs:83-87`). FR-018 and FR-089 depend on the token: operations, count lines, and quantity/amount-holding lines all need optimistic concurrency.

**Defect found.** Four entities declare `RowVersion` but never configure `IsRowVersion()`, so they map to `varbinary(max)` and are **not** concurrency tokens: `DepreciationScheduleLine.cs:16` (snapshot `:1899-1901`), `BackgroundJobInstance.cs:37`, `BackgroundJobExecutionLog.cs:31`, `BackgroundJobDefinition.cs:32`. The first is deleted by this feature; the other three are pre-existing defects outside this feature's scope and are recorded as a follow-up.

**Scope boundary.** The token is for concurrency, not for key type. Line primary keys are `int` per FR-018a; `BaseLongEntity` is not used anywhere in this feature. (See D18.)

---

## D6 — Foreign keys prevent cascades and implicit unlinking; tables are schema-less, and audit columns come free from the base classes

**Decision.** `builder.ToTable("Name")` with no schema (every existing table is `dbo` — snapshot `:100` shows `b.ToTable("Accounts", (string)null)`); every database FK uses `NO_ACTION`. Configure required EF links with `DeleteBehavior.Restrict` and optional historical links with `DeleteBehavior.ClientNoAction`, which avoids EF nulling a tracked FK when its principal is deleted; audit columns are inherited, not re-declared.

**Rationale.** Preventing loss of linked facts requires more than suppressing database cascades: EF's `Restrict` can null an optional FK for a tracked dependent. `ClientNoAction` preserves that relationship and lets the database reject principal deletion. Both behaviors produce a non-cascading database FK. `BaseAuditableEntity` supplies `Created`, `CreatedBy`, `LastModified`, `LastModifiedBy` (`BaseAuditableEntity.cs:5-11`), and `AuditableEntityInterceptor.cs:61-65` stamps them — so the design's audit table needs no new columns. Only the five reference tables and the operation header carry audit columns per the design; the eight line tables and the journal link do not, and therefore must **not** derive from `BaseAuditableEntity` — they derive from `BaseEntity` only.

**Precision style.** Use `HasColumnType("decimal(p,s)")` raw strings (the dominant style) rather than `HasPrecision`; the only `HasCheckConstraint` precedent is `JournalEntryLineConfiguration.cs:28-30`, so a check constraint is available when a rule is best enforced in the database.

---

## D7 — Enum inventory: 4 reused, 1 moved, 1 retained, 18 new, 10 deleted

**Decision.**

| Action | Type | Evidence |
| --- | --- | --- |
| Reuse as-is | `AssetAttributeDataType` (Text/Integer/Decimal/Date/Boolean) | 17 referencing files; `AssetAttributeValue` already has a `DecimalValue` column, and building attributes need area and floor counts, so `Decimal` stays even though FR-008 lists four kinds |
| Reuse as-is | `AccountingMode` (CreateEntry/LinkExistingEntry) | FR-037, and it is the natural source of `AssetOperationJournalEntries` link purpose (FR-091) |
| Reuse, newly typed | `MissedPeriodsPolicy` (CurrentPeriodOnly/CatchUp) | FR-077; today stored as `string?` on the run entity — the new line/header binds the enum directly |
| Reuse, relocated | `TemplateLineRole` | Move to `Domain/Accounting/Enums` (see D4) |
| **Retain** | `AssetAcquisitionType` (Purchase/Grant/Transfer/Donation/Inherited/SelfConstructed) | Corrected in this revision: the existing members already cover every acquisition type the design names, so the enum is reused rather than replaced. Only the legacy `Constants/AssetAcquisitionTypes` string class is deleted. |
| **New (18)** | `AssetOperationType` (8), `AssetOperationStatus` (6), `AssetAssetStatus`, `AssetCondition`, `AssetInspectionStatus` (3), `AssetRegistrationSource` (4), `AssetDisposalMethod` (4), `AssetRevaluationMeasurementBasis`, `AssetAccumulatedAmountsTreatment`, `AssetImpairmentAction` (2), `AssetImpairmentAssessmentBasis`, `AssetDepreciationMethod`, `AssetProrationConvention`, `AssetCountType` (2), `AssetCountFoundState` (4), `AssetJournalLinkPurpose` (2), `AssetJournalEntryType` (6), `AssetAllocationRole` (3) | Required by the design's column lists |
| **Delete (10)** | `AssetTransactionType`, `AssetTransactionStatus`, `AssetDepreciationRunStatus`, `CountStatus`, `InitialEntryMode`, `AssetStatus` + `AssetStatusExtensions`, `AllocationRole`, `AllocationStatus`, `OpeningBatchStatus`, `Constants/AssetAcquisitionTypes` | Superseded by the unified model |

**Rationale for the notable ones.**
- `AssetStatus` currently mixes operational state with technical condition and carries `Disposed`/`WrittenOff`, which are now operation outcomes rather than card states (FR-003, FR-057). It is replaced by `AssetAssetStatus` (operational) plus `AssetCondition` (technical).
- `AllocationRole` currently has `Counterpart` and `Adjustment` members that the design does not use, and the enum is referenced by **zero** production code (only itself and a contract test). FR-095 needs exactly asset value, accumulated depreciation, accumulated impairment — so a 3-member `AssetAllocationRole` replaces it.
- `AllocationStatus` (Reserved/Committed/Released) is referenced by zero files and has a corrupted XML comment. FR-094's "effective and reserved allocations" is expressed by the sum rule over existing rows, not by a status column, so no replacement enum is created; the summation is enforced in the handler.
- `AssetAttributeDataType` numbering starts at `Text = 1`, and `Domain.UnitTests/Assets/AssetAttributeDataTypeTests.cs` asserts that numbering. New enums therefore keep explicit explicit values and get a `Domain.UnitTests` contract test, per the existing pattern (`AssetEnumContractTests.cs`).

---

## D8 — `IAssetValuationService` is re-based on the new tables, and its interface stays in `Application/Common`

**Decision.** Keep `IAssetValuationService` / `AssetValuation` where they are (`src/Application/Common/Interfaces/`, `src/Domain/Common/AssetValuation.cs`) and re-implement the service over `AssetRegistrationLines`, `AssetDepreciationLines`, `AssetRevaluationLines`, and `AssetImpairmentLines`. The `InitialEntryMode` member of the record is replaced by the registration source.

**Rationale.** The current implementation reads five tables that this feature deletes — `AssetValuationService.cs` queries `AssetTransactions`, `AssetOpeningBalanceDetails`, `DepreciationScheduleLines`, `AssetRevaluationDetails`, `AssetImpairmentDetails` with a precedence chain (recognition → opening detail → legacy `Asset.OriginalValue`). FR-005 forbids storing balances on the card, so the legacy fallback disappears and the precedence becomes registration → revaluation → impairment → depreciation. Ten callers depend on the interface (depreciation run/preview, revaluation, impairment, impairment reversal, disposal create/approve, `GetAssetById`, and the disposal handler), so the abstraction is worth keeping even though its implementation is rewritten. It stays in `Application/Common` because cross-module reads may use Application-owned abstractions (Principle II).

---

## D9 — `Item.IsStockManaged` is added, and both receipt paths are gated on it

**Decision.** Add `bool IsStockManaged` to `Item` (default `true`, so existing stock behaviour is preserved), and enforce: a non-stock-managed item cannot be received on a goods receipt and cannot be issued from inventory; an asset receipt may use direct acquisition only for a non-stock-managed item, and the inventory-issue path only for a stock-managed one.

**Rationale.** Verified before deciding, as the spec required. `Item` has no `IsStockManaged`, `IsTracked`, `StockPolicy`, or any synonym (repo-wide grep: no matches). `Item.ItemType` is a `string` validated only by `Enum.TryParse` (`CreateItemCommand.cs:88-90`) and is used for display and filtering only (`GetItemsQuery.cs:35-38`); **no** procurement or inventory code branches on it, so `ConfirmGRNCommandHandler` (the only place `StockTransaction` rows are created) issues movements for any item. The design's conditional therefore resolves to "add the property". A default of `true` keeps every existing item behaving exactly as before, so the migration is additive and no seed change is required.

**Alternatives considered.**
- Treat `ItemType = FixedAsset` as the non-stock marker — rejected by the user in clarification: classification is not stock management, and nothing constrains it.
- Add a new `ItemType` member — rejected: broader change to procurement and inventory validation for the same meaning.

---

## D10 — Permission codes are per (operation type × action) and are seeded, not enforced by role name

**Decision.** Add named permissions for the seven actions (prepare, submit, approve, return-for-correction, execute, cancel, reverse) for each of the eight operation types — 56 codes plus the view code per type — declared in `PermissionCodes.cs`, registered automatically by the reflection loop at `src/Web/DependencyInjection.cs:45-55`, and granted to roles in `RolePermissionSeedData`. Enforce separation of duties in the handler, not by a role check.

**Rationale.**
- FR-112 demands the separation, and the registration mechanism is already automatic: `PermissionCodes.All` is built by reflection over public `string` literals (`PermissionCodes.cs:15-21`) and one policy is created per code. `AuthorizationStartupValidator` then fails startup if any `/api` endpoint lacks a named policy with a `PermissionRequirement` (`AuthorizationStartupValidator.cs:94-100, 67-68`), so declaring the codes plus requiring them is sufficient.
- FR-111 forbids role-name checks, so the seed file's `Code.StartsWith(prefix)` grant lists (`RolePermissionSeedData.cs:178-188` for `ASST_MGR`) remain the only place roles appear, and they are data not enforcement.
- The seed currently drifts from `PermissionCodes`: it grants `AssetImprovements.*` (`:316`) with **no** matching constant, and omits `AssetGroups.Activate`/`Deactivate` (`:308`). Both must be reconciled in the same change, and the "improvements" permission group is deleted because no backend implements it (the frontend has routes and pages calling a non-existent API — reported by the module inventory).

---

## D11 — Migration approach: single re-baseline, no data migration

**Decision.** Run `scripts/reset-ef-database.ps1` (drops the database, deletes migrations, recreates one `InitialCreate`, applies it) to produce the new baseline. No data migration from the legacy model.

**Rationale.** The script is the repository's documented single-baseline flow (`AGENTS.md`, and the script itself at `:118-147`). The user chose removal + re-baseline in clarification. It is a **destructive, local-development-only** action: it targets the local SQL Server connection loaded by the Web host from User Secrets in Development, not the Aspire container database — those are different databases and parity must not be assumed. The current baseline is three files (`20260922211553_InitialCreate`, its `.Designer.cs`, and the snapshot) containing 109 `CreateTable` calls; the new baseline will contain 109 − 11 + 18 = 116 tables.

**Table arithmetic.** Of the current 17 Assets tables: 5 kept unchanged (`Assets`, `AssetGroups`, `AssetAttributeDefinitions`, `AssetGroupAttributes`, `AssetAttributeValues`), 1 kept by name but reshaped (`AssetDepreciationRun` → `AssetDepreciationRuns`), 11 deleted, 18 created. Result: 23, matching the design exactly.

---

## D12 — Test strategy and the fixtures the new tests can rely on

**Decision.** Mirror the existing three-layer test split; no new test framework and no new test host.

**Rationale and fixtures already available.**
- Unit (`tests/Application.UnitTests`): `[TestFixture]` + `Mock<IApplicationDbContext>` with the `BuildMockForAsync()` async-query extension (`Accounting/TestAsyncQueryProvider.cs:228`), or a real `ApplicationDbContext` on `UseInMemoryDatabase`. Assertions are Shouldly. Example: `Assets/AssetGroups/CreateAssetGroupCommandTests.cs`.
- Domain (`tests/Domain.UnitTests`): no mocks, no DbContext; enum-numbering and mapping contracts only. The new 13 enums get contract tests here, following `AssetEnumContractTests.cs`.
- Functional (`tests/Application.FunctionalTests`): `TestBase` → `TestApp.ResetState()` → Respawn 7.0.0 against the real Aspire `TestAppHost` with a real SQL Server container. **There is no asset test-data helper** anywhere in the suite — the only shared helper is `internal static class TransferTestData` (`tests/Application.UnitTests/Assets/AssetTransfers/TransferTestData.cs:12`). The new feature therefore introduces one shared `AssetOperationTestData` builder, because the 23-table model needs consistent asset/group/period/account fixtures across all eight operation types.
- Seed-derived identities the new tests can hardcode, as the current tests already do: `AccountId` 1–4 are the asset/accum-depreciation/depreciation-expense/disposal accounts (`FinancialLifecycleTests.cs:72-75`); counterpart accounts are 100 (purchase) and 200 (donation) (`:100,131,140,150`); `CurrencyId` 1 = YER and is the base currency, 2 = SAR (`CurrencySeedData.cs:12-14`); fiscal year 1 is `HardClosed`, year 2 is `Open`; year-1 periods are all `IsLockedForPosting = true`, year-2 periods are unlocked (`FiscalPeriodSeedData.cs:21,30`); `AssetGroupId = 1` is `AG-001`.
- Acceptance (`tests/Web.AcceptanceTests`): `AssetLifecycle.feature` has 11 scenarios and 3 page objects, all bound to the old model. The frontend is out of scope for this feature, so this file is **not** updated here; it is recorded as blocked-by-scope and must be revisited with the endpoint/UI spec.

---

## D13 — Failure paths use the existing `Result` + `ErrorCodes` contract, and the assets error group is rebuilt

**Decision.** Every business-rule failure is a `Result.Failure(code, category, arabicMessage)`; validation stays FluentValidation throwing `ValidationException` in the pipeline; HTTP mapping stays with `ProblemDetailsExceptionHandler` and `ResultExtensions.ToProblemDetails()`. Rebuild the `ErrorCodes.Assets` group around the new use cases.

**Rationale.** The contract is already constitution-aligned and complete: `ErrorCodes.cs` holds 17 nested groups with `Module.Cause` string constants and the `Assets` group alone has 52 codes (`:152-206`); `Result`/`Result<T>` carry `Code`, `Category`, `Message`, `Target` (`Common/Models/Result.cs:5,51`); `ErrorCategory` has six values (`ErrorCategory.cs:3-11`); `ProblemDetailsExceptionHandler.cs:40-47` maps them to 400/401/403/404/409/500; and `docs/error-handling.md:54-65` fixes the `application/problem+json` shape with `code`, `traceId`, and `errors`. The one design-relevant consequence: codes are a **consumer contract** (`docs/error-handling.md:50`), so deleting legacy asset codes is a breaking change that must be recorded in a decision record rather than done silently.

**Required new codes** (at minimum, one per rejection family the spec names): invalid or reversed receipt source, PO detail not under the header purchase order, accepted quantity exceeding the available source quantity, duplicate effective registration from a count line, second effective recognition for an asset, allocation exceeding the available journal-line amount, posting while the fiscal period is locked, registration from a count that is not completed or reviewed, concurrent reversal attempt, return-for-correction without a reason or without authority, and reverse of a reversal.

---

## D14 — Book value is always derived; no denormalised balance column is introduced

**Decision.** The 23 tables contain no carrying-amount, accumulated-depreciation, or accumulated-impairment column on any master record. Each operation line stores the snapshot taken at the time of that operation, and the current book value is computed on read.

**Rationale.** FR-005, FR-045, and FR-082 all require this, and it matches what the repository already does for the ledger: `DEP-026` removed `AccountBalances`, and balances are computed live from `JournalEntryLines` (`PostJournalEntryCommand.cs:154`). FR-045's formula — recognized cost − accumulated depreciation − accumulated impairment — is a read-time projection over `AssetRegistrationLines` plus the summed snapshots of completed depreciation, impairment, and revaluation operations for that asset. The same projection backs FR-081's depreciable-balance cap, so the calculation must live in one place; that place is the reworked `IAssetValuationService` (D8), not a duplicated expression per consumer.

---

## D15 — The outbox has no last-attempt field, so a limited additive change is required

**Decision.** Do not derive the processing indicator from any existing field. Add `public DateTimeOffset? LastAttemptAt { get; set; }` to `src/Domain/Common/OutboxMessage.cs` and stamp it in `OutboxProcessorService.ClaimMessageAsync` (`:129-130`) inside the same `SaveChangesAsync` that sets `Status = Processing` and `LeaseExpiry`. This is the only change to the shared outbox for this feature: one nullable column, one assignment, no behavioural change to retry, backoff, or lease logic.

**Rationale.** The existing columns are `TypeName`, `Payload`, `AggregateId`, `CorrelationId`, `Status`, `CreatedAt`, `ProcessedAt`, `RetryCount`, `NextRetryAt`, `ErrorMessage`, `LeaseExpiry`. None records an attempt. `NextRetryAt` is the *next scheduled* time, not the last one, and is nulled on terminal failure (`OutboxProcessorService.cs:189`). `LeaseExpiry` is `UtcNow + 15 min` set at claim (`:130`) and cleared on both success (`:173`) and failure (`:184`), so it is a lease deadline, not an attempt time — and it is the only timestamp still visible mid-flight. FR-014b requires a real last-attempt time, so the honest options are to add the field or to drop the requirement. The user chose to keep the requirement and accept the small change.

**Same file, second defect.** The reset endpoint does not clear a stale lease: `OutboxEndpoints.cs:100-106` resets `Status`, `RetryCount`, `ErrorMessage`, `NextRetryAt` but leaves `LeaseExpiry`, while the processor's own failure path does clear it (`:184`). A message that was `Processing` when its lease expired can therefore be reset to `Pending` yet be skipped forever by the claim query's `m.LeaseExpiry == null` predicate (`OutboxProcessorService.cs:79-80`). Re-drive cannot be reliable until this is fixed, so `LeaseExpiry = null` joins the same change set.

**Indicator mapping.** `LastAttemptAt == null && Status == Pending` → «بانتظار الترحيل» (queued, not attempted). `Status == Pending && LastAttemptAt != null` → «إعادة المحاولة» with `NextRetryAt` as the next attempt. `Status == Processing` → in flight, `LastAttemptAt` is the claim time. `Status == Failed` → «تعذّر الترحيل — يحتاج تدخلًا» with `ErrorMessage`. `LastAttemptAt` remains populated after a failure, so the operator sees when the last attempt actually ran.

**Scope.** Outside the assets module, additive, nullable, no new table, no new status. Recorded in data-model.md §17 and as a Phase-1 task.

---

## D16 — A posting message is identified by `AggregateId` **plus** the event type, never `AggregateId` alone

**Decision.** Resolve two stages: one posting-request message by `(operation.Id, posting TypeName)`, then a confirmation message for each required journal effect by `(journal.Id, JournalEntryPosted TypeName)`. Discover committed journals from the validated source tuple `(SourceType = AssetOperation, SourceId = operation.Id, SourceAttempt, SourceOperation)`, even if the asset journal-link row was not yet saved; validate confirmation payload journal id and source tuple against that journal. `SourceAttempt` and `SourceOperation` identify the business effect and stay stable across delivery retries. Check operation scope and permissions first; never trust a caller-supplied outbox id.

**Rationale.** `OutboxMessage.AggregateId` is a `string?`, not a foreign key, and the outbox interceptor populates it from the event's `IHasSourceEntity.SourceEntityId` — an `int` shared by every aggregate type in the system. `SourceEntityId = 42` on an assets operation and `SourceEntityId = 42` on an accounting or banking event both yield `AggregateId == "42"`. Filtering by `AggregateId` alone therefore returns messages belonging to unrelated aggregates, and a "re-drive" scoped that way would reset other units' failed messages. This is the exact hazard FR-014d names, and it is a real defect in the previous draft of this spec, not a theoretical one.

**Uniqueness is per stage and effect, not per whole operation.** Each operation emits one request; each required committed journal effect has one confirmation. Retries reuse these messages. The request's aggregate id is the operation id, while the confirmation's is the actual journal id. Require exactly one match for each expected message; absent/ambiguous required messages are explicit integrity errors, not success. Before execution, no request is normal idle; after execution is recorded or a journal is committed, a missing required message must be surfaced. The request may be `Processed` while a confirmation is `Failed`: show the confirmation failure and re-drive that confirmation, never re-run a successful request to create another entry. Multiple failed effects are selected by a server-validated effect key and stage, never by arbitrary message id.

**Scope.** Read-only change inside the assets queries plus the re-drive command; no change to the outbox schema beyond D15.

---

## D17 — Performance and volume targets are fixed now, in numbers, and measured later

**Decision.** Fix the numbers in plan.md before implementation and treat them as test criteria, not as a decision deferred to implementation. Targets: **250,000** assets per estate; **250,000** lines in the largest single count or registration document (no cap, this is the size the design must survive); **100** rows per page; **1,000** rows or **5 MB** per input batch; p95 read times of **< 500 ms** for the asset card with carrying value, **< 1 s** for one page of lines, **< 2 s** for asset history as of a date; **< 4 h** for a depreciation run over the full estate; **≥ 2,000 lines/minute** sustained background throughput; **< 30 s** from entry creation to posting confirmation; **< 60 s** from a re-drive request to visible state change; **50** concurrent users.

**Rationale.** FR-115 forbids a line cap, so the honest way to test "no cap" is to state the size the system must handle. 250,000 assets is a whole-ministry estate, and the repo already fixed the *shape* of a batch limit in spec 064 (1,000 rows / 5 MB per request), so reusing it avoids inventing a second convention. The read times assume the estate size above with a 100-row page; a page that regresses to a full scan fails at 250,000 rows, which is the point. A monthly depreciation run finishing inside 4 h leaves room inside an overnight batch window. The 30 s posting budget is the existing 5 s outbox poll plus handler time, so it is achievable without touching the poll interval.

**Anti-goal.** These are budgets to measure, not to negotiate during implementation. The task performs the measurement against seeded data at the target volume and reports the result; it does not choose the criterion. A missed number is a defect to fix or an explicit decision to change the number, recorded as a decision record — never a silent pass.

---

## D18 — Line keys are `int`; concurrency and volume are not key-type arguments

**Decision.** All eight line tables and `AssetOperationJournalEntries` use `int` primary keys and derive from `BaseEntity`. `JournalEntryLineId` and `JournalEntryLineIdTo` stay `long`, because `JournalEntryLine.Id` is `long` and an `int` column cannot reference it. Line-to-operation and line-to-source foreign keys (`AssetOperationId`, `SourceAssetReceiptLineId`, `SourceCountLineId`, `AssetRegistrationLineId`) are all `int`.

**Rationale.** This corrects the previous draft of this spec, which made line keys `long` on the reasoning that a count may hold 250,000 concurrent lines and that `BaseLongEntity` was the safer default. That reasoning does not hold. The design fixed `int` for every assets key; FR-018a now states it; and Principle VI asks for the least machinery that serves the requirement. `int` addresses 2.1 billion rows against a design target of 250,000 — a factor of 8,000 of headroom. Choosing `long` because "there might be a lot of rows" also commits the schema to wide keys and wider indexes for every line table, for no measured benefit. Concurrency is a separate concern, served by `RowVersion` on all 23 tables (D5) — key width and optimistic concurrency are orthogonal, and conflating them is what produced the draft's error.

**Consequence.** `BaseLongEntity` has no use in this feature. The eight line tables keep no audit columns, so they derive from `BaseEntity` (no audit, no `long` id) rather than `BaseLongAuditableEntity`.

---

## D19 — The link-shape check constraint is one OR-joined constraint, not two

**Decision.** Declare a single check constraint `CK_AssetOperationJournalEntries_LinkShape` whose predicate is the two designed shapes joined by OR: the produced shape (`LinkPurpose = 0` and all four allocation fields null) or the allocation shape (`LinkPurpose = 1`, `JournalEntryLineId` and `AssetRegistrationLineId` and `AllocationRole` not null, `AllocatedBaseAmount` not null and `> 0`).

**Rationale.** The previous draft declared two separate constraints, one per shape. SQL Server evaluates every `CHECK` independently and requires each to evaluate true, so the pair is unsatisfiable: a produced-entry row fails the allocation constraint and an allocation row fails the produced constraint. **No row could ever be inserted**, which would have made `AssetOperationJournalEntries` permanently unwritable and taken down every financial operation at the first posting. The `OR` form is the correct way to express "one of two mutually exclusive shapes", and the pattern already exists in the repository — `JournalEntryLineConfiguration.cs:28-30` uses exactly this for debit/credit. Non-null and positivity are enforced in the database as well as the handler, so a handler defect cannot write a malformed link. `LinkPurpose` stays a required typed column, so the `OR` admits only the two designed shapes.

**Correction to the earlier claim.** This draft also asserted the two constraints "make the two link shapes mutually exclusive". They are not mutually exclusive; they are jointly unsatisfiable. The intent — reject a mixed row — is achieved by the `OR` form.

**Testing.** Database-level acceptance and rejection is proven by integration tests against a real SQL Server, not by a unit test over the predicate string: both valid shapes insert successfully, and every incomplete or mixed form is rejected.

---

## D20 — The posting-confirmation event does not exist on the system-entry path, so it must be added

**Decision.** Use one explicit database transaction for the journal, lines, and confirmation outbox row. Save the entry and related lines first to obtain the database-generated identity, then construct `JournalEntryPosted` with that actual nonzero `JournalEntryId` and `SourceEntityId`, save its outbox row through the interceptor, and commit only after both saves succeed. Reuse the enclosing transaction where applicable; multiple saves are allowed, multiple independent commits are not.

**Rationale.** Verified in the code, not inferred. `PostJournalEntryCommand.cs:157` does `entity.AddDomainEvent(new JournalEntryPosted { ... })` before its single `SaveChangesAsync`, which is why the existing asset handlers work. `CreateSystemJournalEntryCommand.cs` has **zero** `AddDomainEvent` calls and **two** `SaveChangesAsync` calls (`:129` for the entry, `:168` for the lines). It also sets `EntryStatus = Posted` inline (`:113`) rather than going through a status transition, so it bypasses the path that raises the event. The consequence is concrete: the plan waits for `JournalEntryPosted` to flip the operation to `Completed`, and on this path that event never arrives, so **every financial asset operation would hang in `Approved` forever**. `JournalEntryPostedHandler` also switches only on `AssetTransaction`, `AssetOpeningBalanceBatch`, and `AssetDepreciationRun`, so it would ignore the new source type even if the event arrived.

**Atomicity.** The interceptor serialises events during `SavingChanges`, before identity assignment; raising an event with copied numeric ids before the first save could permanently serialise zero. The explicit transaction must cover both saves and roll back everything on either failure, including a fault between saves. Keep line relationships attached to the entry so generated keys propagate. Do not publish externally before commit. Integration tests must assert payload ids equal the persisted journal id and are nonzero, as well as all-or-none persistence.

**Confirmation must not complete the operation on its own.** Complete only after all required effects are confirmed. Resolve and display both request and confirmation stages as D16 defines. A failed confirmation after request success leaves the operation `Approved`; re-drive resets that existing confirmation and reuses the journal found through its stable source tuple. Do not recreate a confirmation already committed with the entry, and do not reset a successful request. Repeated delivery must not duplicate links, financial effects, or completion.

**Scope.** Additive inside an existing Accounting command, plus one new case in the existing handler. No new table, no new status.

---

## D21 — The carrying value is a signed sum over all operations, never "effective line minus reversal"

**Decision.** Sum original effects whose current status is `Completed` or `Reversed`, plus completed reversal effects, each filtered by its own `OperationDate <= asOf`. A reversal negates its original's frozen signed effect once; merely Approved effects contribute nothing.

**Rationale.** The previous formula read `RecognizedCost` from the "effective" registration line, defining that as the one whose operation is `Completed`, and then stated that a reversed registration "is excluded and its reversal's negative effect is included". Those two rules contradict: excluding the original and then applying its reversal subtracts the recognised cost **twice**, so reversing a registration drove the carrying value to minus its full cost. The same sentence also contradicted the requirement that the asset and its reversal both remain visible, which is a property of the *history* query reading operations, not of this total.

Registration contributes gross `RecognizedCost` minus opening `AccumulatedDepreciation` and `AccumulatedImpairment`; reversal contributes its negation. A full disposal removes only `BookValueAtDisposal`, leaving zero carrying value. Proceeds, disposal costs, and the separate gain/loss do not add another carrying-value movement. Preserve the original when its current status becomes `Reversed`.

**Effective date.** Filtering on `OperationDate <= asOf` is what makes a historical report stable: a reversal dated after the report date falls outside the filter and cannot restate it. Without the filter the sum drifts whenever a later correction arrives, contradicting the "as of any date" requirement (FR-110).

**Testing.** Use `data-model.md` §18: gross 1000 less opening depreciation 200 and impairment 50 = 750 (800 without impairment); 1000 less depreciation 120 then full disposal for 50 = 0, loss 830; 100 less depreciation 30 then disposal for 50 = 0, loss 20; original status Reversed plus completed reversal = 0; as-of before that reversal = 100 and at/after it = 0.

---

## D22 — The recovery ceiling caps the carrying value after recovery, and is mandatory

**Decision.** Enforce `[CarryingAmountAfter] <= [RecoveryCeiling]` on a recovery line, and require a ceiling on every recovery line in the handler. The previous `Amount <= RecoveryCeiling` comparison is removed.

**Rationale.** The ceiling is defined against the carrying value an asset may reach — the value before the impairment — not against the size of the recovery. Comparing the recovery amount instead lets an asset be written back up past what it ever lost: with a pre-impairment carrying value of 80, a ceiling of 100, and a recovery of 30, the old predicate `30 <= 100` passes while the resulting carrying value is 110, exceeding the ceiling by 10. The 80 / 30 / 100 case is the regression this correction exists for.

The old predicate also made the ceiling optional (`RecoveryCeiling IS NULL OR ...`), so a recovery could be booked with no ceiling at all. FR-075 now makes it mandatory. Because a *recognition* line legitimately has no ceiling, the column stays nullable and the "a recovery must carry a ceiling" rule lives in the handler; a conditional `CHECK` over `ImpairmentAction` would add no safety the handler does not already provide.

**Boundary.** Equality is accepted: a recovery landing exactly on the ceiling is within the ceiling.

---

## D23 — Raw exception text never reaches the user

**Decision.** The processing indicator exposes a safe Arabic message, a stable error code, and a trace id. The stored `ex.Message` stays in the developer-facing logs and is never returned to a user-facing surface.

**Rationale.** Verified: `OutboxProcessorService.cs:183` stores `message.ErrorMessage = ex.Message`, and `OutboxEndpoints.cs:52` returns that field verbatim in `OutboxStatusResponse`, the processing-monitor read. `ex.Message` for a `DbUpdateException` or a SQL timeout typically embeds table names, column names, constraint names, or connection details — schema and infrastructure detail that the error contract (Principle XIII, `docs/error-handling.md`) exists to keep behind a stable code and an Arabic message. The raw text is genuinely useful, so it is not discarded: it goes to the log with the same message id that becomes the trace id, so an operator can quote the trace id and a developer can find the exception.

**Shape.** A stable code (`Assets.PostingFailed`) + Arabic message + `TraceId` = the outbox message id. The raw text is reachable from the log by that id and from nowhere else.
---

## Resolved from the spec's deferred list

The spec's "deferred to data model" table listed documentation tasks, not open decisions. All of them are now settled and are expressed concretely in [data-model.md](data-model.md):

- column types and precisions — D1, D6, and the per-table tables in data-model.md
- required/optional and defaults — per-column `Nullability` in data-model.md
- table-level constraints — primary keys, unique indexes, and check constraints listed per table
- new enum member lists — D7
- delete behaviour per foreign key — D6 (Restrict everywhere)
- reversal-copy exception — resolved by the spec itself: the reversal references the original and derives from it, and no line rows are copied; only the financial reversing entry is created
- query indexes — listed per table in data-model.md, driven by the four access paths the spec names: asset history by date, current book value per asset, count scope resolution, and paging of operation lines
- operation-number sequence source — D4
