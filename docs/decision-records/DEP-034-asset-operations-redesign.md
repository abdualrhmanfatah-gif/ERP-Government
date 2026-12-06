# DEP-034: Unified Asset Operations Model — 23-Table Redesign

**Date**: 2026-09-27
**Status**: Accepted
**Implements**: Constitution XII (controlled architectural change); registered deviations to Principle VI (single re-baseline, no data migration) and Principle IX (endpoint surface reduction, error-code contract change)
**Spec**: [`specs/065-asset-operations-redesign/`](../../specs/065-asset-operations-redesign/)
**Remediation owner**: Maintainer implementing the 065 asset operations redesign

## Context and decision

The Assets module models every asset movement as a row in `AssetTransaction` carrying a **mandatory** `AssetId`, plus one of six 1:1 detail tables. That shape has three defects that no incremental change can remove, because the single-asset-per-document assumption is the defect:

1. **A document cannot span many assets.** A transfer, revaluation, impairment, depreciation run, or count of a site must be split into N documents, so there is no single document number, no single approval, and no single posting.
2. **Financial facts are denormalised onto the card.** `Assets` stores `OriginalValue`, `AcquisitionCost`, and the legacy `InitialEntryMode`, so the carrying amount exists in two places and can disagree with the ledger.
3. **Posting is unsafe.** `AssetDisposedHandler`, `AssetImpairmentReversedHandler`, and `DepreciationPostedHandler` build `JournalEntry` rows directly, with no `SourceType`/`SourceId`/`SourceAttempt`/`SourceOperation` tuple (so the idempotency index does not apply), a hardcoded `ExchangeRate = 1`, two of them creating entries already `Posted` without a `PostingSnapshot`, and none raising `JournalEntryPosted` — so `JournalEntryPostedHandler` never runs for them.

**Decision**: replace the model with **23 tables** — 5 reference, 1 central `AssetOperations` header, 8 header/line pairs (receipt, registration, transfer, disposal, revaluation, impairment, depreciation, count), and 1 journal-link table. One operation number (`ASOP-000001`), one lifecycle (`Draft → Submitted → Approved → Completed`, plus `Cancelled` and `Reversed`, with a single authorised `Submitted → Draft` return edge), no financial balance stored on the card, and every ledger effect routed through `CreateSystemJournalEntryCommand` with a stable source tuple.

The change is atomic: the legacy model is deleted, the new model created, and the schema re-baselined in one versioned migration.

## Scope

### Tables deleted (11)

| Table | Reason |
|-------|--------|
| `AssetTransactions` | replaced by `AssetOperations` + per-type headers |
| `AssetRecognitionDetails` | folded into `AssetRegistrationLines` |
| `AssetTransferDetails` | replaced by `AssetTransferLines` |
| `AssetDisposalDetails` | replaced by `AssetDisposalLines` |
| `AssetRevaluationDetails` | replaced by `AssetRevaluationLines` |
| `AssetImpairmentDetails` | replaced by `AssetImpairmentLines` |
| `DepreciationScheduleLines` | replaced by `AssetDepreciationLines` |
| `AssetPhysicalCounts` | replaced by `AssetCounts` |
| `AssetPhysicalCountDetails` | replaced by `AssetCountLines` |
| `AssetOpeningBalanceBatches` | folded into registration with `SourceType = OpeningBalance` |
| `AssetOpeningBalanceDetails` | folded into `AssetRegistrationLines` |

### Tables created (18)

`AssetOperations`, then per operation type a header whose primary key **is** the operation id and a line table: `AssetReceipts`/`AssetReceiptLines`, `AssetRegistrations`/`AssetRegistrationLines`, `AssetTransfers`/`AssetTransferLines`, `AssetDisposals`/`AssetDisposalLines`, `AssetRevaluations`/`AssetRevaluationLines`, `AssetImpairments`/`AssetImpairmentLines`, `AssetDepreciationRuns`/`AssetDepreciationLines`, `AssetCounts`/`AssetCountLines`, plus `AssetOperationJournalEntries`.

### Tables kept

`Assets` (resigned: financial columns removed, `Condition` and `AvailableForUseDate` added), `AssetGroups` (`IsActive` and typed `DepreciationMethod` added), `AssetAttributeDefinitions`, `AssetGroupAttributes` (composite key), `AssetAttributeValues` (unique `(AssetId, AssetAttributeDefinitionId)`).

### Columns removed from `Assets`

`OriginalValue`, `AcquisitionCost`, `CurrencyId`, `ExchangeRateId`, `PurchaseDate`, `LastDepreciationDate`, the string `AcquisitionType`, `InitialEntryMode`, `ActivationDate`. Carrying value becomes a read-time projection over the operation lines (FR-005, FR-045).

### Foreign keys removed

`JournalEntryLine.AssetDepreciationRunId` and `JournalEntryLine.DepreciationScheduleLineId` — both point at tables this change deletes, and the new model links entries to assets through `AssetOperationJournalEntries` instead.

### Five files changed outside the Assets module

| File | Change | Forced by |
|-------|--------|-----------|
| `src/Domain/Inventory/Entities/Item.cs` | + `IsStockManaged` (bool, default `true`) | the specification itself (FR-035) authorises exactly this one addition |
| `src/Domain/Accounting/Entities/JournalEntryLine.cs` | − 2 asset FKs | they point at deleted tables |
| `src/Domain/Security/Entities/ApprovalHistory.cs` | `Reason` `nvarchar(500)` → `nvarchar(1000)` | `AssetOperations.Reason` holds 1000 characters (FR-014); widening is non-breaking for other modules |
| `src/Infrastructure/Data/Seeds/DocumentSequenceSeedData.cs` | 7 asset sequences → 1 `ASOP` | one operation number, not per-type numbers |
| `src/Application/Common/Security/PermissionCodes.cs` | + 58 codes | Principle VII requires a named permission per (operation type × action) |

## Decision 1 — Destructive re-baseline, no data migration

**Decision**: drop the database, delete the migrations, and recreate a single `InitialCreate` via `scripts/reset-ef-database.ps1`. No data migration, no archive tables, no compatibility layer.

**Rationale**: this is the repository's documented single-baseline flow (`AGENTS.md`; the script at `:118-147`). A data migration would have to convert 11 legacy tables' rows into the new model and would have to invent semantics for legacy balances that FR-005 now forbids storing. Legacy journal entries remain in the general ledger untouched; the ledger is append-only per Principle IV, and their textual/absent asset references are recorded here for the record only.

**Boundary**: local development only. EF starts the Web host in the Development environment and uses its local User Secrets connection; it is **not** the Aspire container database, and the two must not be assumed to be in parity.

**Consequence**: every `dotenv`/seeded environment must be re-seeded. Local and CI data is disposable by design here.

## Decision 2 — `Item.IsStockManaged` is added, and the item's classification is not a stock marker

**Decision**: add `bool IsStockManaged` to `Item` (default `true`). A non-stock-managed item cannot be received on a goods receipt and cannot be issued from inventory; an asset receipt may use direct acquisition only for a non-stock-managed item (buildings), and the inventory-issue path only for a stock-managed one.

**Rationale**: verified before deciding. `Item` has no `IsStockManaged`, `IsTracked`, `StockPolicy`, or any synonym (repository-wide grep: no matches). `Item.ItemType` is a `string` validated only by `Enum.TryParse` and used for display and filtering only — **no** procurement or inventory code branches on it, and `ConfirmGRNCommandHandler` (the only place `StockTransaction` rows are created) issues movements for any item without inspecting the type. Treating `ItemType = FixedAsset` as the non-stock marker was explicitly rejected in clarification: classification is not stock management and nothing constrains it.

A default of `true` keeps every existing item behaving exactly as before, so the change is additive and no seed change is required.

## Decision 3 — Exchange rates at `decimal(23,10)`, deviating from the repository convention

**Decision**: apply the design's precisions verbatim in the Assets module: amounts `decimal(23,2)`; exchange rates `decimal(23,10)`; remaining life in months `decimal(18,6)`; depreciation rate `decimal(18,10)`; production units `decimal(19,4)`; percentage `decimal(5,2)`. Do **not** change the Accounting module.

**Rationale**: the repository stores every exchange rate at `decimal(18,6)` (`JournalEntryLineConfiguration.cs:19-20`, `ExchangeRateConfiguration.cs:32-34`, `StockTransactionConfiguration.cs:30`, `ItemUnitConfiguration.cs:16`) and never uses `decimal(23,10)`. The design and the existing code disagree, and the design exists to resolve exactly that ambiguity — so the design's value wins and the deviation from the surrounding convention is recorded here rather than reconciled silently.

**Containment**: the deviation is safe because the **comparison** never crosses the precision boundary. FR-094 (allocations may not exceed the available journal-line amount) and FR-096 (no cross-currency summation) are money comparisons, and money is `decimal(23,2)` on both sides — `AssetOperationJournalEntries.AllocatedBaseAmount` and `PostingSnapshotLine.BaseAmount`. Rate columns are only ever *replayed* to reproduce a conversion, never compared for magnitude across modules.

## Decision 4 — All asset posting goes through the system-entry command; three legacy handlers deleted

**Decision**: every asset ledger effect is created by `CreateSystemJournalEntryCommand` with `SourceType = "AssetOperation"` and `SourceOperation ∈ {Create, Reverse}`. Delete `AssetDisposedHandler`, `AssetImpairmentReversedHandler`, and `DepreciationPostedHandler`.

**Rationale**: the command already enforces every financial gate the new model needs (balanced lines, period exists and unlocked, year `Open`, date inside period, single base currency, idempotent recovery on `DbUpdateException`), and the new model has exactly one posting gateway in its own vocabulary — `AssetOperationJournalEntries`. The three legacy handlers cannot satisfy the exactly-once rule and are the reason the module currently has an unregistered exception shape. An assets-owned posting service was rejected: it would duplicate the gate logic and create a second path to the ledger, which Principle II forbids.

**Two defects fixed in the same change** (verified in code, not inferred):

- `CreateSystemJournalEntryCommand` raises **zero** `AddDomainEvent` calls and calls `SaveChangesAsync` **twice**, setting `EntryStatus = Posted` inline. `PostJournalEntryCommand.cs:157` is what raises `JournalEntryPosted` — which is why the legacy path works. The consequence is concrete: the confirmation the new plan waits for would never arrive and **every financial asset operation would hang in `Approved` forever**. Fix: one explicit transaction covering entry, lines, and the confirmation outbox row, with the actual generated non-zero journal id in the payload.
- `JournalEntryPostedHandler`'s switch handles only `AssetTransaction`, `AssetOpeningBalanceBatch`, and `AssetDepreciationRun`, so it would ignore the new source type even if the event arrived. Fix: add the `AssetOperation` case.

## Decision 5 — A posting message is identified by `AggregateId` **plus** the event type

**Decision**: never resolve a posting message by `AggregateId` alone. Resolve one request by `(operation.Id, posting TypeName)`, then one confirmation per required financial effect by `(journal.Id, JournalEntryPosted TypeName)`, validating the payload and the stable source tuple. Require exactly one match per expected stage/effect; treat absence and ambiguity as explicit integrity errors, never as success.

**Rationale**: `OutboxMessage.AggregateId` is a `string?` populated from every aggregate's `int` id, so `SourceEntityId = 42` on an assets operation and `SourceEntityId = 42` on an accounting or banking event both yield `"42"`. Filtering by it alone returns other units' messages, and a re-drive scoped that way would reset them.

**Uniqueness is per stage and effect.** A request may be `Processed` while a confirmation is `Failed`; that is a visible failure to be re-driven on the confirmation only, never a re-run of the successful request to create a second journal entry. A caller may never supply a bare message id.

## Decision 6 — The outbox gains `LastAttemptAt`, and the reset endpoint clears a stale lease

**Decision**: add `DateTimeOffset? LastAttemptAt` to `OutboxMessage` and stamp it at claim, in the same `SaveChangesAsync` that sets `Status = Processing` and `LeaseExpiry`. Add `LeaseExpiry = null` to the reset handler. This is the **only** change to the shared outbox: one nullable column, one assignment, one line of cleanup — additive, with no behavioural change to retry, backoff, or lease logic.

**Rationale**: the existing columns are `TypeName`, `Payload`, `AggregateId`, `CorrelationId`, `Status`, `CreatedAt`, `ProcessedAt`, `RetryCount`, `NextRetryAt`, `ErrorMessage`, `LeaseExpiry`. **None records an attempt.** `NextRetryAt` is the *next scheduled* time and is nulled on terminal failure; `LeaseExpiry` is a lease deadline cleared on both success and failure. Deriving the processing indicator's last-attempt time from either would show a wrong time and look correct, which is worse than a small additive schema change. The requirement was kept, so the field is added.

**Second defect, same file**: the reset endpoint resets `Status`, `RetryCount`, `ErrorMessage`, and `NextRetryAt` but leaves `LeaseExpiry`, while the processor's own failure path does clear it. A message that was `Processing` when its lease expired is therefore reset to `Pending` yet skipped forever by the claim query's `m.LeaseExpiry == null` predicate — manual re-drive would silently do nothing.

## Decision 7 — Raw exception text never reaches a user

**Decision**: the processing indicator exposes a stable code (`Assets.PostingFailed`), a safe Arabic message, and a `TraceId` equal to the outbox message id. `ex.Message` stays in the structured developer log and is reachable from nowhere else.

**Rationale**: `OutboxProcessorService.cs:183` stores `ex.Message` and `OutboxEndpoints.cs:52` returns that field verbatim in `OutboxStatusResponse`. For a `DbUpdateException` or a SQL timeout the text typically embeds table, column, constraint, and connection detail — exactly the infrastructure detail `docs/error-handling.md` exists to keep behind a stable code. The raw text is genuinely useful, so it is not discarded: an operator quotes the trace id and a developer finds the exception by it.

## Decision 8 — The error-code contract changes explicitly (consumer contract, Principle IX + `docs/error-handling.md:50`)

Error codes are a **consumer contract**, so the legacy `Assets.*` codes are replaced explicitly rather than silently dropped.

**Correction made during implementation (T020).** This decision originally listed 51 codes for removal, including the 20 backing the asset card, `AssetGroups`, and `AssetAttributes`. That was over-broad: `plan.md` marks those three modules **KEPT**, and `contracts/use-cases.md` §2–§11 scopes only the eight *operation* types. The kept modules still raise uniqueness, existence, and lifecycle-lock rejections, and the contract supplies **no** replacement code for any of them — `AssetNotFound`, `AssetGroupNotFound`, and `AttributeDefinitionNotFound` have no operation-scoped equivalent. Deleting them would have broken working reference-data features with no migration path. They are therefore **retained**, and only the codes whose owning use cases were deleted in T023/T026 are removed.

**Removed — 32 codes**, being exactly those whose only callers were the deleted use cases. Consumers matching on them must migrate to the operation-scoped codes in [`contracts/use-cases.md` §2–§11](../../specs/065-asset-operations-redesign/contracts/use-cases.md).

**Legacy transaction-scoped codes** (the `AssetTransaction` + detail-table model is gone):
`NoEligibleAssets`, `NoSchedulesToPost`, `DepreciationRunNotFound`, `DuplicateDepreciationRun`, `DuplicateDisposal`, `PostingGateFailed`, `DepreciationTemplateNotFound`, `CountNotFound`, `CountLineNotFound`, `CountLinesPending`, `InvalidCountStatus`, `InvalidFoundState`, `DuplicateCountLine`, `ReversalAlreadyExists`, `TransferNotFound`, `InvalidTransferDestination`, `TransferSourceChanged`.

**Opening-balance batch codes** (the `AssetOpeningBalanceBatch` model is folded into registration with `SourceType = OpeningBalance`):
`OpeningBatchNotFound`, `OpeningBatchLocked`, `OpeningBatchEmpty`, `InvalidOpeningBalance`, `DuplicateOpeningBalance`, `DuplicateAssetIdentifier`, `OpeningAssetIdentifierRequired`, `OpeningPeriodInvalid`, `OpeningEquityAccountNotConfigured`, `OpeningPreviewStale`, `OpeningAssetLocked`, `OpeningBatchZeroValue`, `OpeningEntryReversalNotAllowed`, `InvalidOpeningDate`.

**Superseded by the data model, not by a new code** — `DuplicateSerialNumber`: `data-model.md` §2.1 states a serial number is *not* globally unique (non-unique index), so the uniqueness rejection was wrong. The check is removed from `CreateAssetCommand` and `UpdateAssetCommand` rather than renamed, because the rejection itself is no longer valid.

**Retained — 19 codes** owned by the three **kept** modules (`Assets` card, `AssetGroups`, `AssetAttributes`), which the operation contract does not cover: `AssetGroupNotFound`, `DuplicateAssetGroupCode`, `DeactivationBlocked`, `AlreadyActive`, `AlreadyInactive`, `InactiveGroup`, `CycleDetected`, `MaxDepthExceeded`, `SelfParent`, `AssetNotFound`, `DuplicateAssetTag`, `DuplicateBarcode`, `InvalidStatusTransition`, `FieldLockedAfterActivation`, `CannotDeactivate`, `DuplicateAttributeCode`, `AttributeDefinitionNotFound`, `BindingNotFound`, `InvalidAttributeValue`. If those modules are ever brought under a contract, the retirement belongs with that change, not here.

`ErrorCodes.Assets` therefore holds 79 contract codes + 19 retained = 98 constants. The task text says "52 legacy codes"; the count of codes actually declared in the group was 51.

## Decision 9 — Eight endpoint groups removed, breaking the HTTP surface

**Decision**: delete the eight operation-scoped endpoint groups from `src/Web/Endpoints/Assets/` — `AssetTransfers.cs`, `AssetDisposals.cs`, `AssetRevaluations.cs`, `AssetImpairments.cs`, `AssetDepreciation.cs`, `AssetCounts.cs`, `AssetRecognitions.cs`, `OpeningBalances.cs` — together with the use cases they reference. The OpenAPI document and the generated API client are regenerated.

**Rationale**: the specification's scope is the **data model and business rules**; endpoints, HTTP contracts, and the interface belong to a later specification. Leaving these groups in place would leave them bound to deleted use cases, which cannot compile. The groups are not replaced here because designing their replacement is the later specification's work; the eight groups to re-add, the processing-indicator presentations, and the eleven `AssetLifecycle.feature` scenarios that still target the legacy model are enumerated in [`contracts/use-cases.md` §13](../../specs/065-asset-operations-redesign/contracts/use-cases.md) and recorded in [`handoff.md`](../../specs/065-asset-operations-redesign/handoff.md).

**Consequence**: this is a breaking change to the HTTP contract and to `src/Web/ClientApp/src/web-api-client.ts`. The 81 frontend files under `src/Web/ClientApp/src/features/assets/` are **out of scope** and are not modified; they will not compile against the regenerated client until the later endpoint/UI specification lands. This is recorded rather than silently accepted.

## Decision 10 — Line keys stay `int`; concurrency is `RowVersion`, never key width

**Decision**: all eight line tables and `AssetOperationJournalEntries` use `int` primary keys and derive from `BaseEntity` (no audit columns, no `long` id). `JournalEntryLineId` alone stays `long`, because `JournalEntryLine.Id` is `long`. `BaseLongEntity` is unused in this feature.

**Rationale**: an earlier draft of the specification made line keys `long` on the reasoning that a count may hold 250,000 lines. That reasoning conflates two unrelated concerns. `int` addresses 2.1 billion rows against a design target of 250,000 — a factor of 8,000 of headroom. Optimistic concurrency is served by `RowVersion` on all 23 tables, which is orthogonal to key width. Widening keys to `long` because "there might be a lot of rows" commits the schema to wide keys and wider indexes on every line table for no measured benefit.

The 8 line tables and the journal-link table derive from `BaseEntity` rather than `BaseAuditableEntity` because the design lists no audit fields on them; the header, not the line, is the auditable record.

## Decision 11 — Reversal and cancellation rules, and the accepted residual risk

**Decision**: a reversal is a **whole-operation** correction — one reversal operation per original, a reversal may not itself be reversed, and the financial effect appears as a linked reversing entry. The original is never mutated or deleted; both remain visible in the asset's history query. `Cancelled` is terminal with no outgoing transition, in particular not to `Completed`. An `Approved` operation may be cancelled only when **no** posting message exists for it and `ExecutedById`/`ExecutedAt` are both null; otherwise the request is rejected with `Assets.OperationPostingInProgress`.

**Why the cancellation guard reads the outbox rather than a column**: both the safe and the unsafe situation read `Status == Approved` and nothing in the document distinguishes them. The discriminator is *whether posting has begun*, and that answer already exists in the outbox under the operation's compound key. A new column would create a second source of truth that can disagree with the outbox — the same class of defect as a denormalised balance.

**Accepted residual risk**: because cancellation is refused once a posting message exists, an `Approved` operation whose message has terminally failed can only be recovered by re-drive or by a reversal decision. This is deliberate. Allowing cancellation for failed messages would reopen exactly the hazard the rule closes, because the failure may be a partial or already-applied effect and cancelling would hide it. The cost is a stuck operation needing operator action, not a silent financial error. **If this proves too costly in practice, the rule needs a new decision record — it must not be relaxed in code.**

## Decision 12 — Carrying value is a derived signed sum, never "effective line minus reversal"

**Decision**: carrying value is a read-time projection: a signed sum over all operations whose current status is `Completed` or `Reversed`, plus completed reversal effects, each filtered by its own `OperationDate <= asOf`. Registration contributes gross `RecognizedCost` minus opening `AccumulatedDepreciation` and `AccumulatedImpairment`; a full disposal removes only `BookValueAtDisposal`, leaving zero; a reversal contributes the negation of its original's frozen signed effect, once. The projection lives in `IAssetValuationService` and nowhere else.

**Rationale**: an earlier formula read `RecognizedCost` from the "effective" registration line (the one whose operation is `Completed`) and then excluded a reversed original while applying its reversal — subtracting the recognised cost **twice**, so reversing a registration drove the carrying value to minus its full cost. The effective-date filter is what makes a historical report stable: a reversal dated after the report date falls outside it and cannot restate it.

## Decision 13 — Five database check constraints, one of them replacing an unsatisfiable pair

**Decision**: declare these check constraints so a handler defect cannot write a malformed row:

| Constraint | Table | Predicate |
|------------|-------|-----------|
| `CK_AssetOperationJournalEntries_LinkShape` | `AssetOperationJournalEntries` | the produced shape **OR** the allocation shape (see below) |
| `CK_AssetDisposalLines_GainOrLoss` | `AssetDisposalLines` | `GainOrLoss = SaleProceedsBase − DisposalCostBase − BookValueAtDisposal` |
| `CK_AssetDisposalLines_AccumNotNegative` | `AssetDisposalLines` | the gross amount, both accumulators, the disposal cost, and the proceeds are all `>= 0` |
| `CK_AssetRevaluationLines_Revaluation` | `AssetRevaluationLines` | `RevaluationAmount = NewBookValue − OldBookValue` |
| `CK_AssetImpairmentLines_CarryingNonNegative` / `_RecoveryCeiling` | `AssetImpairmentLines` | `CarryingAmountAfter >= 0`; `RecoveryCeiling IS NULL OR CarryingAmountAfter <= RecoveryCeiling` |

**The link-shape constraint is one `OR`-joined predicate, not two constraints.** SQL Server evaluates every `CHECK` independently and requires each to be true, so two constraints — one per shape, each requiring the other shape to be false — are jointly unsatisfiable: a produced-entry row fails the allocation constraint and an allocation row fails the produced constraint. **No row of either shape could ever be inserted**, which would have made the table permanently unwritable and taken down every financial operation at the first posting. The `OR` form admits exactly the two designed shapes and rejects every incomplete or mixed form.

**The recovery ceiling caps the carrying value *after* the recovery, not the recovery amount.** The earlier `Amount <= RecoveryCeiling` predicate capped the wrong quantity and made the ceiling optional. With a pre-impairment carrying value of 80, a ceiling of 100, and a recovery of 30, the old predicate passes while the resulting carrying value is 110 — the asset is written up past what it ever lost. The corrected comparison is `CarryingAmountAfter <= RecoveryCeiling`, equality accepted, and the ceiling is **mandatory** on every recovery line (enforced in the handler, because a recognition line legitimately has none).

## Decision 14 — A shared module is modified for one module's benefit

`OutboxMessage`, `OutboxProcessorService`, and `OutboxEndpoints` are shared, and are changed for the assets processing indicator. This is accepted: the change is additive and nullable, introduces no new table and no new status, changes no retry, backoff, or lease behaviour, and is useful to any other module that needs a processing indicator. The alternative — deriving a wrong last-attempt time from `NextRetryAt` or `LeaseExpiry` — would look correct and be wrong, which is the worse failure.

## Remediation

1. This decision record — accepted before implementation
2. Phase 1 prerequisites: the five outside-module changes, the 18 enums, 58 permission codes, the rebuilt error group, the system-entry transaction, the outbox fixes
3. Phase 2 foundation: legacy model deleted, `AssetOperation` + the 23-table configurations, the shared lifecycle use cases, the journal-link table, the posting path, the valuation projection
4. User-story phases 3–12, each with tests written and observed failing first
5. Single re-baseline migration via `scripts/reset-ef-database.ps1`, then the Step 0 SQL verification
6. Regeneration of the OpenAPI document and the generated API client through the documented two-step chain
7. `docs/database-schema.md` updated to the 23 tables
8. Handoff note for the later endpoint/UI specification
9. Performance measurement against the budget **fixed in `plan.md`** — the task measures, it does not choose the criterion

## Follow-up debt discovered during implementation (recorded, not fixed here)

1. **`RowVersion` declared but not configured on three tables outside Assets.** `BackgroundJobInstance`, `BackgroundJobExecutionLog`, and `BackgroundJobDefinition` declare `RowVersion` but never call `IsRowVersion()`, so they map to `varbinary(max)` and are **not** concurrency tokens — the same defect this feature fixes across all 23 assets tables. A fourth instance, `DepreciationScheduleLine`, is deleted by this change. The three remaining are pre-existing defects in the BackgroundJobs module and are **out of this feature's scope**; they are logged here for a follow-up DEP.
2. **`IApprovalService.ValidateAndRecordAsync` never assigns `Action`**, so every row it wrote persisted `Action = Submit(0)` regardless of the actual decision, and its `EvaluationSnapshot` carried only `{ Sequence, RequiredRole, ApproverRoleId }` rather than the applied rule set. FR-013b depends on both, so the shared service is fixed here.
3. **`TemplateLineRole` was misfiled** under `Domain/Assets/Enums/` while being consumed only by Accounting. Deleting the assets enums folder would have broken the Accounting build; it is relocated to `Domain/Accounting/Enums/`.
4. **A terminally-failed posting has no cancellation escape** (Decision 11). Accepted residual risk, not a defect.
5. **The frontend does not compile against the regenerated client** until the later endpoint/UI specification lands (Decision 9). Accepted scope boundary, not a defect.
6. **A pre-existing build break in `tests/Application.FunctionalTests` for Budgeting and Procurement** is unrelated to this feature and was not introduced by it. The assets-related contract tests that referenced the deleted `AssetTransactionType.CapitalImprovement` member and the removed `AssetValuation.CapitalImprovements` parameter are resolved by this change.
7. **`AssetValuationService.LoadEffectsAsync` still loads no registration and no depreciation effects** — the loader blocks referenced by the `[Ignore]` markers on `DisposalTests`, `DepreciationRunTests`, and `AssetValuationAsOfDateTests` remain unassigned, so those fixtures skip (frozen-snapshot and valuation-page scenarios cannot produce their figures yet). The registration, count, allocation, and reversal functional fixtures introduced by this feature compile with the suite and are marked **not executed in this pass** (the environment ran without Docker): they must run in the first Docker-enabled pass against the re-baselined database.

## Precedent

Follows DEP-030 (drop legacy assets tables), DEP-026, DEP-022, and DEP-025 — the same atomic drop-and-recreate pattern for a module whose semantics changed at the data-model level. DEP-034 supersedes DEP-030's 13-table model with the 23-table model and extends DEP-030's exception to Principle VI to the wider table set deleted here.
