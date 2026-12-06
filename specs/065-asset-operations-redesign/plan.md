# Implementation Plan: إعادة تصميم عمليات الأصول — نموذج موحّد لثمانية أنواع عمليات

**Branch**: `065-asset-operations-redesign` | **Date**: 2026-09-25 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `/speckit/065-asset-operations-redesign/spec.md`

## Summary

Replace the single-asset-per-document asset model with one unified operation record. Today every asset movement is a row in `AssetTransaction` carrying a mandatory `AssetId`, plus one of six 1:1 detail tables — 17 Assets tables in total, and the `OpeningBalances` and `Recognitions` submodules currently duplicate what a unified model expresses directly.

The target is 23 tables: 5 reference, 1 central `AssetOperations` header, 8 header/line pairs (receipt, registration, transfer, disposal, revaluation, impairment, depreciation, count), and 1 journal-link table. One operation number, one lifecycle (`Draft → Submitted → Approved → Completed`, plus `Cancelled` and `Reversed`, with a single authorised `Submitted → Draft` return edge), and no financial balance stored on the asset card — every carrying-amount fact lives in the operation that produced it.

Net schema effect: 11 tables deleted, 5 kept, 18 created, 5 files changed outside the module, 146 production files and 41 test files touched. Approach: change the entity model, re-baseline to a single `InitialCreate` with no data migration, and prove the financial invariants with functional tests against a real SQL Server.

## Technical Context

**Language/Version**: C# 14 on .NET 10 (SDK pinned in `global.json`); EF Core 10.0.5, provider SQL Server

**Primary Dependencies**: EF Core 10.0.5 · MediatR 14 · FluentValidation · Ardalis.GuardClauses · ASP.NET Core 10 minimal APIs · QuestPDF (existing; not touched)

**Storage**: SQL Server, single EF migration baseline, `dbo` schema (no schema argument anywhere in 109 configurations), JSON `PostingSnapshot` owned type on `JournalEntry`

**Testing**: NUnit 4.5.1 · Shouldly 4.3.0 · Moq 4.20.72 · Respawn 7.0.0 · Reqnroll 3.3.4 · Playwright 1.58.0 · Aspire.Hosting.Testing 13.2.0 (no Testcontainers; the SQL Server container comes from `Aspire.Hosting.SqlServer`)

**Target Platform**: Windows development host; Aspire orchestration; SQL Server container for integration, functional, and acceptance tests

**Project Type**: web-service (HTTP API) with a separate SPA frontend — **the frontend is out of scope for this feature** by the specification's own scope note

**Performance Goals**: **numeric and fixed at this stage**, not deferred to implementation (FR-119, SC-019, D17). Every figure below is a test criterion; the implementation task measures against them on seeded data and reports the result — it does not choose the criterion.

| Dimension | Target | Serves |
| --- | --- | --- |
| Target estate size | **250,000** assets | the volume every figure below is measured at |
| Largest single count or registration document | **250,000** lines, **no cap** | FR-115 |
| Page size | **100** rows | FR-116 |
| Input / processing batch | **1,000** rows or **5 MB** per request | FR-116, FR-118 (matches the batch shape already fixed in spec 064) |
| Asset card read, incl. carrying value | p95 **< 500 ms** | FR-110, FR-045 |
| One page of operation lines | p95 **< 1 s** | FR-116 |
| Asset history as of a date | p95 **< 2 s** | FR-110 |
| List / search | p95 **< 1 s** | — |
| Depreciation run over the full estate | **< 4 h** (monthly batch) | FR-117 |
| Background processing throughput | **≥ 2,000 lines/min** sustained | FR-117 |
| Entry creation → posting confirmed | **< 30 s** (existing 5 s outbox poll + handler) | FR-014a |
| Re-drive request → visible state change | **< 60 s** | FR-014c |
| Concurrency | **50** users | FR-018 |

A missed number is a defect to fix, or an explicit decision to change the number recorded in the decision record — never a silent pass.

**Constraints**:
- Exactly one base currency active; all carrying amounts in base currency; document-currency amounts converted at a fixed, persisted rate
- Design-fixed precisions: amounts `decimal(23,2)`, exchange rates `decimal(23,10)`, depreciation rate `decimal(18,10)`, remaining life `decimal(18,6)`, production units `decimal(19,4)`, percentage `decimal(5,2)`
- Database foreign keys use `NO_ACTION` everywhere: no cascade delete and no automatic `SET NULL`; configure required EF relationships with `Restrict` and optional historical links with `ClientNoAction` so tracked entities are not silently unlinked
- Optimistic-concurrency token on all 23 tables
- Line and journal-link primary keys are `int`; `JournalEntryLineId` alone stays `long` (FR-018a, D18)
- No hard delete of operations, their lines, or any financial or audit record
- Warnings are errors; central package management; nullable reference types enabled
- Authorization by named permission only — no role-name checks anywhere

**Scale/Scope**: 23 tables · 8 operation types · 7 mutating actions per type (+ a `View` read permission per type) · 146 functional requirements · 28 success criteria · 98 acceptance scenarios · 146 production files and 41 test files in the blast radius · 250,000 assets / 250,000-line documents as the measured target

## Constitution Check

*GATE: evaluated before Phase 0 research and re-checked after Phase 1 design.*

### Pre-design evaluation

| # | Principle | Gate | Verdict |
| --- | --- | --- | --- |
| I | Layered architectural integrity | Domain depends on nothing; Application depends on Domain + Shared; no assets-to-accounting table writes | **PASS with action** — Principle II already forbids the direct write the module does today; this feature routes every effect through the existing outbox and system-entry command (research D2) |
| II | Bounded contexts and event-carried integration | No module writes another's tables; cross-module financial effects travel through the transactional outbox with bounded retry and manual re-drive | **PASS** — posting is the single outbox path; re-drive uses the existing outbox reset; consumers are idempotent via the source tuple |
| III | Server-side business-rule integrity | Every rule in a handler; document transitions guarded; time-windowed rules read at transaction time | **PASS** — FR-013a reads the operation under its `RowVersion`, so a return and a concurrent approval cannot both win |
| IV | Financial integrity | Balanced entries, single base currency, derived balances rebuildable, reversal for corrections, flagged system entries | **PASS** — the system-entry command enforces balance, period, year, and base-currency gates; balances stay derived (D14) |
| V | Budget control before expenditure | — | **N/A** — assets do not authorise expenditure; purchasing and payment are separate modules |
| VI | Data integrity | Versioned migrations; non-cascading foreign keys; concurrency token on every mutable record; no hard delete of financial records; explicit precision; idempotent seeds | **PASS** — single re-baseline is a versioned migration; database FKs use `NO_ACTION`; `RowVersion` on all 23 tables; precision per design |
| VII | Authorization and separation of duties | Every endpoint **and** use case declares a named permission; fails closed; sensitive transitions evaluate rules and record history | **PASS** — 7 actions × 8 types declared as named permissions; separation of duties is an independent handler rule (FR-113); authorisation behaviour converts permission-service errors to denial |
| VIII | Approval workflow and audit immutability | Decisions persisted as history with actor, decision, time, reason, rule snapshot; audit trails insert-only | **PASS** — the existing `ApprovalHistory` is reused (research D3); the immutable-enforcement interceptor already protects `AuditTrail` and `SecurityAuditLog` |
| IX | API and frontend contract integrity | OpenAPI is the contract source; breaking reshaping needs a decision record | **PARTIAL** — endpoints are out of scope, so no contract change is made here. The later endpoint specification inherits this obligation, and the two shape changes already made in the working tree (`PostingSnapshot` JSON, `CreateSystemJournalEntry`) are recorded in DEP-032 and DEP-033 |
| X | UI and design-system consistency | — | **N/A** — no frontend change in this feature |
| XI | Testing, verification, and evidence | Financial invariants proven by executable functional tests against a real database; TDD is non-negotiable for new behaviour | **PASS with action** — 26 functional scenarios in `quickstart.md` §Step 4, each mapped to a requirement; every new use case gets unit tests first |
| XII | Controlled architectural change | Changing module boundaries, integration patterns, or contract shape requires a numbered decision record | **ACTION REQUIRED** — a decision record must be filed before implementation (see Complexity Tracking) |
| XIII | Error handling, diagnostics, recovery | Stable code, semantic category, safe Arabic message, field target; one problem-details contract; documented recovery | **PASS with action** — see the failure-path section below |

### Failure-path obligations (Principle XIII + `docs/error-handling.md`)

| Affected path | Classification | Contract | Presentation | Recovery |
| --- | --- | --- | --- | --- |
| Operation lifecycle transitions | `Conflict` on a stale token, `Authorization` on separation-of-duties violation | `Request.ConcurrencyConflict`, `Request.Forbidden` | Arabic message plus field target where a field is at fault | Reload and retry; the winning transition is not reversible by the loser |
| Receipt source validation | `NotFound` / `BusinessRule` | `Assets.ReceiptSource*` | message names the source and why it is unusable | correct the source or choose the other receipt path |
| Count-sourced registration | `Conflict` when a count line is already settled, `BusinessRule` when the count is incomplete or unreviewed | `Assets.CountSource*`, `Assets.CountLineAlreadyRegistered` | message states the missing precondition | complete and review the count, then retry |
| Ledger allocation | `Conflict` when the available amount is exhausted | `Assets.AllocationExceedsAvailableAmount` | message states the available and requested amounts | allocate a smaller amount, or reverse the earlier allocation |
| Posting and re-drive | `BusinessRule` when the period is locked; otherwise the operation stays `Approved` | `Assets.PeriodLocked` | processing indicator with an understandable message and the last attempt time | automatic bounded retry, then manual re-drive through the existing outbox reset; never a data repair |
| Reversal | `Conflict` when already reversed, `BusinessRule` when a later operation blocks it or a reversal is reversed | `Assets.OperationAlreadyReversed`, `Assets.ReversalNotAllowed` | message names the blocking operation | settle the later operation first |

Every new rejection gets a stable `Assets.*` code. Because codes are a consumer contract (`docs/error-handling.md:50`), the 52 legacy asset codes are replaced explicitly and listed in the decision record rather than silently dropped.

### Post-design re-evaluation

Re-checked after `research.md`, `data-model.md`, and `contracts/use-cases.md` were written.

| Principle | Change since pre-design | Verdict |
| --- | --- | --- |
| IV | The disposal identity is now additionally enforced by a database check constraint, and the double-deduction hazard is closed in three places (handler, constraint, unit test) | **PASS — strengthened** |
| III | The `Approved → Cancelled` guard and the posting-completion check both re-read the operation under its `RowVersion`, so a cancel and a posting cannot both win and no entry can be written for a cancelled operation | **PASS — strengthened** |
| VI | Five check constraints were added (disposal identity, disposal non-negativity, revaluation difference, impairment ceiling, disposal non-negativity) and the journal link's two shapes are mutually exclusive by constraint; the last-attempt time now comes from a real column rather than a substitute field | **PASS — strengthened** |
| VII | The allocation role, account, and debit/credit direction are validated as one rule, so authorisation failure and financial-direction failure cannot diverge | **PASS — strengthened** |
| XI | `quickstart.md` states 26 functional scenarios, each mapped to a requirement, plus SQL reconciliation and performance queries as evidence | **PASS** |
| IX | Confirmed no endpoint or DTO is produced here, so no contract break is introduced by this plan | **PASS** |

No gate fails. Five items are tracked in Complexity Tracking; four require a decision record before implementation and one is a deliberate residual risk accepted here.

## Project Structure

### Documentation (this feature)

```text
specs/065-asset-operations-redesign/
├── spec.md                  # the requirement source (Arabic, 146 FRs, 28 SCs)
├── plan.md                  # this file
├── research.md              # Phase 0 — 18 decisions with evidence
├── data-model.md            # Phase 1 — the 23 tables in full
├── contracts/
│   └── use-cases.md         # Phase 1 — use-case contract (HTTP deferred by scope)
├── quickstart.md            # Phase 1 — runnable validation guide
├── checklists/
│   └── requirements.md      # spec quality checklist (16/16)
└── tasks.md                 # Phase 2 — NOT created by /speckit.plan
```

### Source Code (repository root)

```text
src/
├── Domain/
│   ├── Assets/
│   │   ├── Entities/            # 23 tables' entities (5 kept, 1 reshaped, 17 new)
│   │   ├── Enums/               # 4 reused, 1 relocated, 1 retained, 18 new, 10 deleted
│   │   └── Services/            # depreciation calculator re-shaped for 3 methods
│   ├── Events/Assets/           # domain events replacing the 4 legacy ones
│   └── Accounting/Enums/        # receives TemplateLineRole (relocated, D4)
├── Application/
│   ├── Assets/
│   │   ├── AssetGroups/         # KEPT — reference data
│   │   ├── AssetAttributes/     # KEPT — reference data
│   │   ├── Assets/              # REWRITTEN — card without financial fields
│   │   ├── Operations/          # NEW — shared lifecycle: submit/approve/return/execute/cancel/reverse
│   │   ├── Receipts/            # NEW
│   │   ├── Registrations/       # NEW — replaces Recognitions + OpeningBalances
│   │   ├── Transfers/           # REWRITTEN — header/line split
│   │   ├── Disposals/           # REWRITTEN
│   │   ├── Revaluations/        # REWRITTEN
│   │   ├── Impairments/         # REWRITTEN
│   │   ├── Depreciation/        # REWRITTEN — 3 methods
│   │   ├── Counts/              # REWRITTEN
│   │   └── JournalLinks/        # NEW — produced entries and allocations
│   ├── Accounting/
│   │   ├── Commands/JournalEntries/CreateSystemJournalEntry/   # allow-list retargeted
│   │   ├── Commands/JournalEntries/ReverseJournalEntry/         # asset branches retargeted
│   │   └── Integration/Assets/                                  # 4 legacy handlers replaced
│   ├── Common/
│   │   ├── Interfaces/IApplicationDbContext.cs                  # DbSets retargeted
│   │   ├── Interfaces/IAssetValuationService.cs                 # unchanged interface
│   │   ├── Services/AssetValuationService.cs                    # re-based (D8)
│   │   ├── Security/PermissionCodes.cs                          # 7 actions × 8 types
│   │   └── Errors/ErrorCodes.cs                                 # Assets group rebuilt
│   └── FinancialSettings/Common/Services/DocumentSequenceService.cs   # AssetOperation key
├── Infrastructure/
│   ├── Data/
│   │   ├── ApplicationDbContext.cs                              # 17 Assets DbSets → 23
│   │   ├── ApplicationDbContextInitialiser.cs                   # asset seeds retargeted
│   │   ├── Configurations/Assets/                               # 17 files → 23
│   │   ├── Migrations/                                           # re-baselined (generated)
│   │   └── Seeds/                                               # AssetSeedData rewritten
│   └── Assets/                                                   # OpeningBalanceExcelParser deleted
├── Inventory/Entities/Item.cs                                   # + IsStockManaged
├── Accounting/Entities/JournalEntryLine.cs                      # − 2 asset FKs
└── Web/
    ├── Endpoints/Assets/                                         # existing groups; new ones later
    └── ClientApp/src/features/assets/                            # OUT OF SCOPE (81 files)

tests/
├── Domain.UnitTests/Assets/            # enum contract tests for 18 new enums
├── Application.UnitTests/Assets/       # rewritten for the use cases
├── Application.FunctionalTests/Assets/  # 26 scenarios from quickstart.md
├── Infrastructure.IntegrationTests/     # no assets tests today
└── Web.AcceptanceTests/                 # AssetLifecycle.feature targets the legacy model
```

**Structure Decision**: keep the existing Clean Architecture layout and the module registry unchanged — the Assets module stays a registered module (no module added, removed, split, or merged, so no module-registry decision record is needed). The change is internal to the module's folders plus five files outside it. The `AssetTransactions` folder is replaced by eight per-type folders plus a shared `Operations` folder, because the eight operation types no longer share one polymorphic table and their invariants genuinely differ. The frontend subtree is listed for blast-radius awareness only and is not modified.

## Complexity Tracking

> Filled because the Constitution Check produced items that must be justified and recorded.

| Violation / decision | Why Needed | Simpler Alternative Rejected Because |
| --- | --- | --- |
| **Decision record required (Principle XII)** — replacing a module's data model, changing the ledger integration pattern, and reshaping the accounting contract (`JournalEntryLine` loses two FKs) are all controlled architectural changes | The constitution mandates a numbered record with rationale, scope, migration, and remediation | Implementing without a record would be an unregistered deviation, which the constitution classifies as a defect |
| **Five files changed outside the Assets module** — `Items` (+`IsStockManaged`), `JournalEntryLine` (−2 FKs), `ApprovalHistory` (widen `Reason`), `DocumentSequences` (one row), `PermissionCodes` (+56 codes) | The specification itself authorises exactly one outside change (`Items.IsStockManaged`); the other four are forced: the two asset FKs on `JournalEntryLine` point at deleted tables, the operation's 1000-character reason exceeds `ApprovalHistory.Reason` at 500, one sequence replaces six, and Principle VII requires a named permission per action | Keeping stale FKs to deleted tables is impossible; duplicating the decision history violates Principle II; per-type sequences contradict the unified operation number |
| **Exchange rates stored at `decimal(23,10)` while the rest of the codebase uses `decimal(18,6)`** | The design fixes `rate` at `decimal(23,10)`, and the specification records that as settled rather than open | Following the repository convention would silently contradict the agreed design. The risk is contained: every money comparison (allocations against journal-line availability) happens in `decimal(23,2)` on both sides, so rates are replayed, never compared across modules (research D1) |
| **Destructive schema change with no data migration** — the single baseline is recreated and the local database dropped | The user chose removal plus re-baseline; the repository's documented flow is `scripts/reset-ef-database.ps1` | A data migration would require converting 11 legacy tables' rows into the new model, inventing semantics for legacy balances that FR-005 now forbids storing, at a cost far beyond the design's intent |
| **~146 production files replaced in one change** | The 11 deleted tables, 18 new tables, and the unified model have no incremental landing point: a half-migrated model would carry both the legacy and the new invariants simultaneously | A phased cutover would keep two competing models alive and double the invariant surface, which is the failure mode this feature exists to remove. Mitigated by a full test suite, a single re-baseline, and 26 functional scenarios |
| **Two pre-existing defects found and fixed in passing** — `TemplateLineRole` misfiled under `Domain/Assets/Enums` while consumed by Accounting, and `IApprovalService` never setting `ApprovalHistory.Action` | Both are on the change's critical path: deleting the assets folder would break Accounting, and FR-013b depends on the action being recorded | Leaving them is not an option; the first is a latent build break and the second is a correctness defect the feature relies on |
| **A shared module is modified for one module's benefit** — the outbox gains `LastAttemptAt` (`src/Domain/Common/OutboxMessage.cs`, `OutboxProcessorService.cs`) and its reset endpoint gains a lease cleanup (`OutboxEndpoints.cs`) | FR-014b requires a real last-attempt time and the outbox records no attempt, so the indicator cannot be built honestly from existing fields; and the reset endpoint leaves a stale lease, so a re-driven message can be skipped forever — which would make FR-014c's re-drive silently do nothing | Skipping the requirement drops the last-attempt time the user asked for; substituting `NextRetryAt` or `LeaseExpiry` would show a wrong time and look correct, which is worse than a small schema change. The change is one nullable column, one assignment, one line of cleanup — additive, no behaviour change to retry, backoff, or lease, and useful to any other module with a processing indicator (D15) |
| **Accepted residual risk: a terminally-failed posting has no cancellation escape** | FR-013c forbids cancelling once a posting message exists, so an `Approved` operation whose message is `Failed` can only be recovered by re-drive (FR-014c) or a reversal decision — there is no third path | Allowing cancellation for failed messages would reopen exactly the hazard this revision closes: the failure may be a partial or already-applied effect, and cancelling would hide it. The risk is a stuck operation needing operator action, not a silent financial error. If this proves too costly in practice, the rule needs a decision record — it must not be relaxed in code |

**Corrections made in this revision** (previously wrong in this spec, now fixed — recorded so the change is auditable):

| Previous claim | Correction | Why the old one was wrong |
| --- | --- | --- |
| Line and journal-link keys are `long` (`BaseLongEntity`) | all 8 line tables and `AssetOperationJournalEntries` use `int`; only `JournalEntryLineId` stays `long` (FR-018a, D18) | The design fixes `int`; the old justification cited 250,000 possible count lines and concurrency, but key width and optimistic concurrency are unrelated concerns, and `int` leaves a factor of ~8,000 over the 250,000 target |
| The processing indicator's `LastAttemptAt` comes from an "OutboxMessage.UpdatedAt-equivalent" | read from a new `OutboxMessage.LastAttemptAt` stamped at claim (FR-014b, D15) | No such field or equivalent exists; `NextRetryAt` is the *next* attempt and `LeaseExpiry` is a lease deadline that is cleared on success and failure |
| The posting message is found by operation AggregateId alone | request: operation id + type; each confirmation: journal id + type validated against the stable source tuple (FR-014d, D16) | request success must not hide confirmation failure; re-drive targets only the server-resolved failed stage/effect |
| A count is completed, then reviewed, then may be registered from | review first (`ReviewCount` in `Approved`), then completion; the header and lines are immutable afterwards (FR-039f, FR-084a, FR-039e) | The old order let a count be completed before any review existed, so "reviewed" was an optional afterthought rather than a precondition |
| Performance targets are chosen during implementation (task T143) | numbers fixed in this file now; the task only measures them (FR-119, D17) | Deferring the criterion to the same step that judges it makes the number unfalsifiable |
| 17 new enums / 11 deleted | 18 new, 1 retained, 10 deleted (D7) | The old list omitted `AssetDisposalMethod` and deleted `AssetAcquisitionType`, whose existing members already cover the design |
| Two independent check constraints per link shape | one `OR`-joined constraint `CK_AssetOperationJournalEntries_LinkShape` (D19) | SQL Server requires every `CHECK` to be true, so the pair was jointly unsatisfiable — no link row could ever be inserted |
| The posting path waits for `JournalEntryPosted` | the event is now raised atomically with the entry and its lines (D20) | Verified in code: `CreateSystemJournalEntryCommand` raises no event and saves twice, so the confirmation would never have arrived and no financial operation could ever complete |
| Carrying value = "effective registration line" minus reversals | signed sum over all operations, filtered by `OperationDate <= asOf` (D21) | Excluding a reversed original and then applying its reversal subtracted the recognised cost twice |
| Recovery ceiling compared `Amount` to the ceiling | compares `CarryingAmountAfter`, and the ceiling is mandatory (D22) | Capped the size of the recovery instead of the resulting value, so 80/30/100 passed while landing at 110 |
| The processing screen exposes `OutboxMessage.ErrorMessage` | safe Arabic message + stable code + trace id (D23) | `ex.Message` leaks table, column, constraint, and connection detail to users |

**Verified code gaps found in revision 4** (checked against the code, not inferred):

| Gap | Evidence | Consequence if shipped as planned | Correction |
| --- | --- | --- | --- |
| ``CreateSystemJournalEntryCommand`` never raises ``JournalEntryPosted`` | zero ``AddDomainEvent`` calls in the file; ``PostJournalEntryCommand.cs:157`` does raise it, which is why the legacy path works | every financial asset operation waits forever for a confirmation that never arrives and stays ``Approved`` | save entry + lines + event in one transaction (FR-014g, research D20) |
| that command saves twice without a shared transaction | generated identity is unavailable before the first save; the interceptor serialises events before insert | partial persistence or a confirmation carrying id 0 | use one explicit transaction across entry/line save and actual-id confirmation save, then commit (FR-014g, research D20) |
| ``JournalEntryPostedHandler`` ignores the new source type | its switch handles only ``AssetTransaction``, ``AssetOpeningBalanceBatch``, ``AssetDepreciationRun`` | the confirmation is delivered and ignored | add the ``AssetOperation`` case |
| ``OutboxProcessorService`` stores ``ex.Message`` and ``OutboxEndpoints`` returns it | ``:183`` and ``:52`` | raw SQL/exception text reaches the processing screen | safe Arabic message + stable code + trace id (FR-014i, research D23) |
| the link-shape check constraints were unsatisfiable | two independent ``CHECK`` predicates, each requiring the other shape to be false | **no link row can ever be inserted**; every posting fails | one ``OR``-joined constraint (FR-092, research D19) |
| the recovery ceiling compared the wrong quantity | ``Amount <= RecoveryCeiling`` | an asset can be written up past what it lost; the 80/30/100 case passes when it must fail | compare ``CarryingAmountAfter`` and make the ceiling mandatory (FR-075, research D22) |
| the carrying-value formula excluded a reversed registration then applied its reversal | the "effective line" sentence in the old §18 | the recognised cost is subtracted twice, driving the value negative on reversal | signed sum over all operations, filtered by effective date (FR-045, FR-045a, research D21) |
**Pre-existing defect recorded, not fixed here**: `DepreciationScheduleLine`, `BackgroundJobInstance`, `BackgroundJobExecutionLog`, and `BackgroundJobDefinition` declare `RowVersion` but never configure `IsRowVersion()`, so they map to `varbinary(max)` and are not concurrency tokens. The first is deleted by this feature; the other three are outside its scope and are logged as follow-up debt.

**Unregistered deviation found and remediated**: the current Assets module has the same defect shape as registered exception #2 — `AssetDisposedHandler`, `AssetImpairmentReversedHandler`, and `DepreciationPostedHandler` construct `JournalEntry` rows directly with no source identity, a hardcoded exchange rate of 1, and (for two of them) entries created already `Posted` without a posting snapshot. This feature deletes all three and routes every effect through the system-entry command (research D2), closing that gap for Assets.
