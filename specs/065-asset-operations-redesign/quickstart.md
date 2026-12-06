# Quickstart — Validation Guide

**Branch**: `065-asset-operations-redesign` | **Date**: 2026-09-25

A runnable path that proves the redesigned assets model works end to end. It is a **validation guide**, not an implementation guide: no entity bodies, no migrations, no full test listings. Column definitions live in [data-model.md](data-model.md); use-case rules live in [contracts/use-cases.md](contracts/use-cases.md).

---

## Prerequisites

| Requirement | Why | Check |
| --- | --- | --- |
| .NET SDK pinned by `global.json` (10.x) | build and test | `dotnet --version` |
| Docker running | Aspire starts SQL Server as a container for functional tests | `docker info` |
| `dotnet-ef` global tool | the re-baseline step | `dotnet ef --version` |
| No database you care about | the re-baseline **drops** the local dev database | see the warning below |

> **Destructive step.** `scripts/reset-ef-database.ps1` drops the database named by the `erp-government-db` connection string in `src/Web/appsettings.json` (local SQL Express), deletes the migration folder, recreates a single `InitialCreate`, and applies it. It does **not** touch the Aspire container database — they are different databases. Run it only for local development.

---

## Step 0 — Produce the new single baseline

```powershell
# from the repository root; prompts for confirmation unless -Force is passed
.\scripts\reset-ef-database.ps1
```

Expected: the database is recreated and the output ends with `Database and EF Core migrations were recreated successfully.`

**Verify the table count** — this is the single most important structural check for this feature:

```sql
-- expect 23 Assets-scoped tables; 11 legacy tables must be gone
SELECT t.name FROM sys.tables t
WHERE t.name IN ('Assets','AssetGroups','AssetAttributeDefinitions','AssetGroupAttributes',
                 'AssetAttributeValues','AssetOperations',
                 'AssetReceipts','AssetReceiptLines','AssetRegistrations','AssetRegistrationLines',
                 'AssetTransfers','AssetTransferLines','AssetDisposals','AssetDisposalLines',
                 'AssetRevaluations','AssetRevaluationLines','AssetImpairments','AssetImpairmentLines',
                 'AssetDepreciationRuns','AssetDepreciationLines','AssetCounts','AssetCountLines',
                 'AssetOperationJournalEntries')
ORDER BY t.name;   -- 23 rows

-- expect 0 rows for every legacy name
SELECT t.name FROM sys.tables t
WHERE t.name IN ('AssetTransactions','AssetRecognitionDetails','AssetTransferDetails',
                 'AssetDisposalDetails','AssetRevaluationDetails','AssetImpairmentDetails',
                 'DepreciationScheduleLines','AssetPhysicalCounts','AssetPhysicalCountDetails',
                 'AssetOpeningBalanceBatches','AssetOpeningBalanceDetails');   -- 0 rows
```

**Verify precision landed as designed** (research decision D1):

```sql
SELECT TABLE_NAME, COLUMN_NAME, DATA_TYPE, NUMERIC_PRECISION, NUMERIC_SCALE
FROM INFORMATION_SCHEMA.COLUMNS
WHERE (TABLE_NAME = 'AssetRegistrationLines' AND COLUMN_NAME IN ('PurchaseCost','ExchangeRate','RecognizedCost'))
   OR (TABLE_NAME = 'AssetDepreciationLines'  AND COLUMN_NAME IN ('DepreciationRate','RemainingLifeMonths','UnitsUsed'))
   OR (TABLE_NAME = 'AssetDisposalLines'      AND COLUMN_NAME IN ('SaleProceeds','GainOrLoss','NetProceedsBase'))
ORDER BY TABLE_NAME, COLUMN_NAME;
```

Expected shapes: amounts `(23,2)`; `ExchangeRate` `(23,10)`; `DepreciationRate` `(18,10)`; `RemainingLifeMonths` `(18,6)`; `UnitsUsed` `(19,4)`.

**Verify no cascading delete or automatic unlink anywhere** (Principle VI):

```sql
SELECT COUNT(*) AS CascadeCount FROM sys.foreign_keys WHERE delete_referential_action_desc <> 'NO_ACTION';
-- expect 0: neither CASCADE nor SET_NULL is permitted; all database FKs must use NO_ACTION
```

---

## Step 1 — Build

```powershell
dotnet build
```

Warnings are errors in this repository, so a clean build is the first gate. If the build fails, no later step is meaningful.

---

## Step 2 — Domain tests (fast, no database)

```powershell
dotnet test tests\Domain.UnitTests
```

The new enums are covered by contract tests asserting explicit numeric values and mapping round-trips, following the existing pattern in `Assets/AssetEnumContractTests.cs`.

---

## Step 3 — Application unit tests

```powershell
dotnet test tests\Application.UnitTests
dotnet test tests\Application.UnitTests --filter "FullyQualifiedName~Assets"
```

Covers the use-case contract: lifecycle transitions, permission and separation-of-duties rules, the disposal identity, the receipt source matrix, and the count-source preconditions.

---

## Step 4 — Functional tests (real SQL Server in Docker)

```powershell
docker info   # must succeed first
dotnet test tests\Application.FunctionalTests --filter "FullyQualifiedName~Assets"
```

These boot the Aspire `TestAppHost`, run the production seeds, and reset the database with Respawn between tests. Seeds give the identities the existing asset tests already rely on: asset/accumulated-depreciation/depreciation-expense/disposal accounts at ids 1–4, counterpart accounts 100 (purchase) and 200 (donation), currency 1 = YER as base, fiscal year 2 open with unlocked periods, year 1 periods all locked, and `AssetGroupId = 1`.

### Scenarios that must pass

| # | Scenario | Proves |
| --- | --- | --- |
| 1 | Receipt from a stock issue for a stock-managed item | accepted line creates one asset bound to the source; item frozen on the card |
| 2 | Receipt by direct acquisition for a non-stock-managed item (building) | asset created, **and no `StockTransaction` and no `GoodsReceiptNote` exist** |
| 3 | Attempted stock issue for a non-stock-managed item | rejected with `Assets.ItemIsStockManaged` |
| 4 | Registration of an accepted receipt line | one recognition; a second attempt is rejected with `Assets.RecognitionAlreadyExists` |
| 5 | Opening registration of a fully depreciated asset (gross 100, depreciation 100) | accepted, not treated as a zero-value entry |
| 6 | Two concurrent registrations from the same unregistered-found count line | exactly one asset created; the loser gets a conflict |
| 7 | Registration citing a count that is not complete or not reviewed | rejected at link time and again at execution |
| 8 | Transfer changing one dimension; transfer changing none | accepted; rejected |
| 9 | Disposal by sale with a discount | `GainOrLoss = SaleProceedsBase − DisposalCostBase − BookValueAtDisposal`, and the cost appears once |
| 10 | Disposal by write-off with no proceeds and a disposal cost | `SaleProceedsBase = 0`, `NetProceedsBase` **negative**, disposal rejected as negative-value |
| 11 | Revaluation of a group | before/after book-value identity holds; `RevaluationAmount = New − Old` |
| 12 | Impairment then recovery | carrying amount never negative; recovery never exceeds the ceiling |
| 13 | Depreciation run, then a second overlapping run for the same asset | first succeeds; overlap rejected; no depreciation before ready-for-use |
| 14 | Allocation of one journal line to two assets | succeeds; a third exceeding the available base amount is rejected |
| 15 | Allocation exceeding the line's available base amount | rejected with `Assets.AllocationExceedsAvailableAmount` |
| 16 | Execute a financial operation with a locked fiscal period | rejected; the operation stays `Approved` |
| 17 | Two concurrent reversals of the same completed operation | one reversal created; the other rejected |
| 18 | Reversing a reversal | rejected |
| 19 | Return for correction by an authorised reviewer, then resubmit and approve by another user | history keeps both cycles; the first cycle's approval does not carry over |
| 20 | Approving a document you created in the same cycle | rejected with `Request.Forbidden` |
| 21 | Full count of a large estate in one document | no cap, no rejection; lines paged |
| 22 | Count settlement by independent operations referencing the count | registration/transfer/disposal each reference the count; the count itself is unedited |
| 23 | Cancel an `Approved` operation that has **no** posting message | cancellation succeeds — this is the "approved, not started" case |
| 24 | Cancel an `Approved` operation **after** its posting message exists (queued, in flight, retrying, or failed) | rejected with `Assets.OperationPostingInProgress`; the operation stays `Approved` |
| 25 | Cancel racing posting start, and cancel racing posting completion | exactly one wins; **no journal entry exists for a cancelled operation**; `Cancelled → Completed` never occurs (FR-013c, FR-013d) |
| 26 | Locate an operation's posting message when another module's event shares the same numeric id | the compound key `AggregateId` + `TypeName` returns exactly one message; `AggregateId` alone would return more; re-drive resets only that message |
| 27 | Complete a count with no recorded review, then review-then-complete | the first is rejected with `Assets.CountReviewRequired`; the second succeeds with `ReviewedAt ≤ CompletedAt` |
| 28 | Add, modify, delete a line, and re-review, after the count is `Completed` | all rejected; the line count is unchanged (FR-039e) |
| 29 | Re-drive an operation whose message is `Failed` while a **different** module's message is also `Failed` | only the operation's own message is reset; the other is untouched (FR-014e) |
| 30 | Insert a produced-shape link row and an allocation-shape link row | both **succeed** at the database level (research D19) |
| 31 | Insert each incomplete or mixed link form | every one is **rejected**: any non-null amount (zero, negative, positive) on a produced row; a produced row with all allocation fields null is accepted, null or zero or negative amount on an allocation row, a stray allocation field on a produced row, a missing id on an allocation row, an out-of-enum `LinkPurpose` |
| 32 | Post a financial operation; inject faults between the two saves and during outbox persistence | payload journal/source entity ids equal the persisted nonzero journal id; one transaction commits entry, lines, and confirmation or rolls back all three (FR-014g) |
| 33 | Let the request reach Processed, then fail confirmation processing before the asset link is saved; exhaust bounded retries and manually re-drive | operation stays Approved; details and monitor show the confirmation's Failed stage, real attempt time and safe error; authorised re-drive resets only that confirmation; one existing journal, one eventual link, no duplicate effect; unrelated messages untouched (FR-014d, FR-014e, FR-014h) |
| 34 | An operation with two required effects where only one is confirmed | the operation does not reach `Completed` (FR-014h) |
| 35 | Reverse a registration, then read the carrying value | the value returns to exactly 0, **not** minus the recognised cost (FR-045, research D21) |
| 36 | Run all five carrying-value examples in data-model §18 | opening 1000 − 200 − 50 = 750 (800 without impairment); full disposals leave 0 with separate losses 830 and 20; retain the original with status Reversed in current and historical sums |
| 37 | Read an asset as of a date before a later reversal | the earlier figure is unchanged by the later reversal (FR-045a) |
| 38 | Impairment recovery with carrying-before 80, recovery 30, ceiling 100 | **rejected** — carrying after 110 exceeds the ceiling (FR-075, research D22) |
| 39 | Impairment recovery landing exactly on the ceiling | accepted; equality is within the ceiling |
| 40 | A recovery line with no ceiling supplied | rejected; the ceiling is mandatory (FR-075) |
| 41 | Force a posting failure, then open the processing view | a safe Arabic message, a stable code, and a trace id are shown; the raw exception text is **not** (FR-014i) |
| 42 | Ordinary registration with nonzero opening depreciation or impairment | reject at input and execution; allow zero for ordinary registration and valid nonzero opening balances for opening registration (FR-046) |
| 43 | Impairment/recovery line with missing or whitespace reason; then execute a valid line | reject missing reason; valid execution changes future depreciation without rewriting past executed movements (FR-075, FR-076) |

---

## Step 5 — Manual verification of the financial invariants

Run against the AppHost with a seeded base currency, then read the values directly:

```powershell
dotnet run --project src\AppHost
```

| Invariant | How to check | Expected |
| --- | --- | --- |
| Every journal entry balances | query posted entries; sum debit vs credit per entry | equal, in base currency |
| Each financial effect exists exactly once | one entry per `(SourceType='AssetOperation', SourceId, SourceAttempt, SourceOperation)` | enforced by a unique index; a retry adds no second entry |
| Book value is derived, never stored | inspect `Assets` columns | no carrying amount, no accumulators |
| Book value equals its formula | `RecognizedCost − AccumulatedDepreciation − AccumulatedImpairment + Σ revaluation` | matches the asset's read value |
| Completed operations are immutable | attempt an edit or delete | rejected |
| Historical visibility | read an asset as of a past date | the asset and its reversal both appear |
| Period locking | post into a locked period | rejected |
| Failed posting is visible and recoverable | force a posting failure, then open the processing view | indicator shows needs-intervention with the last attempt read from `OutboxMessage.LastAttemptAt`; re-drive succeeds without data repair |
| No entry for a cancelled operation | cancel an `Approved` operation, then force its posting to run | no `JournalEntries` row carries that operation's `SourceId`; the operation is not `Completed` |
| Cancelled is terminal | attempt every transition out of `Cancelled` | all rejected |
| A posting message resolves unambiguously | find messages by `AggregateId` alone vs by `AggregateId` + `TypeName` | the compound key returns exactly one; the bare id returns rows from other modules |
| A completed count is frozen | count the lines, then attempt add/edit/delete and a re-review | line count unchanged; all rejected |
| Count review precedes completion | try to complete a count with no review, then review then complete | first rejected; second succeeds with `ReviewedAt ≤ CompletedAt` |

**Ledger-reconciliation check.** Because every asset effect is created through the system-entry command with the source tuple, this query must return one row per financially-effecting completed operation and no orphan entries:

```sql
SELECT SourceType, SourceId, COUNT(*) AS Entries
FROM JournalEntries
WHERE SourceType = 'AssetOperation' AND IsSystemGenerated = 1
GROUP BY SourceType, SourceId
HAVING COUNT(*) > 1;   -- expect 0 rows
```

**Cancelled-operation check** (must return 0 rows — no financial effect may exist for a cancelled operation):

```sql
SELECT je.Id, je.SourceId
FROM JournalEntries je
JOIN AssetOperations ao ON ao.Id = je.SourceId
WHERE je.SourceType = 'AssetOperation' AND ao.Status = 4;   -- 4 = Cancelled
```

**Outbox-identity check** (must return 0 rows — a bare `AggregateId` must never be treated as unique to an operation):

```sql
SELECT AggregateId, COUNT(DISTINCT TypeName) AS EventTypes, COUNT(*) AS Messages
FROM OutboxMessages
GROUP BY AggregateId
HAVING COUNT(DISTINCT TypeName) > 1;   -- expect 0 rows for ids that must resolve uniquely
```

---

## Step 6 — Performance measurement against the fixed budget

The numbers are **already decided** (plan.md, D17, SC-019). This step measures them; it does not choose them. Seed 250,000 assets with 250,000 count lines and record the results.

| Measurement | Target | How |
| --- | --- | --- |
| Estate size | 250,000 assets | seed script; record the actual count |
| Largest count / registration document | 250,000 lines, uncapped | one count covering the estate; record the line count and that nothing was rejected |
| Page size | 100 rows | request one page; record the returned row count |
| Input batch | 1,000 rows or 5 MB | push one batch; record the accepted size |
| Asset card incl. carrying value | p95 < 500 ms | 50 warm requests over 50 different assets |
| One page of operation lines | p95 < 1 s | 50 requests over 50 different 250,000-line operations |
| Asset history as of a date | p95 < 2 s | 50 requests at varied as-of dates |
| List / search | p95 < 1 s | 50 filtered paged queries |
| Depreciation run, full estate | < 4 h | one monthly run; record wall-clock |
| Background throughput | ≥ 2,000 lines/min | lines processed ÷ elapsed minutes during the run |
| Entry creation → posting confirmed | < 30 s | 50 operations; record the p95 latency from creation to `Completed` |
| Re-drive → visible state | < 60 s | re-drive a failed message; record the elapsed time to the new status |
| Concurrency | 50 users | 50 parallel mixed reads and writes; zero unexpected conflicts beyond the documented ones |

Record every figure in the implementation report, including any that missed. A miss is either a defect to fix or an explicit decision to change the target in a decision record — never a silent pass.

---

## Step 7 — Definition of done

- [ ] `dotnet build` clean (warnings are errors)
- [ ] 23 Assets tables present; 11 legacy tables absent; 0 cascading deletes
- [ ] Design precisions present as specified
- [ ] All line and journal-link keys are `int`; only `JournalEntryLineId` is `long`
- [ ] `dotnet test tests\Domain.UnitTests` and `tests\Application.UnitTests` pass
- [ ] `dotnet test tests\Application.FunctionalTests --filter "FullyQualifiedName~Assets"` passes with the 41 scenarios above
- [ ] No stub or always-passing test introduced (constitution Principle XI)
- [ ] Permission codes declared for all seven mutating actions across the eight operation types, plus a `View` permission per type; `AuthorizationStartupValidator` passes at startup
- [ ] Ledger-reconciliation query returns zero duplicate effects
- [ ] Cancelled-operation query returns zero rows
- [ ] Count review precedes completion; a completed count rejects every line mutation
- [ ] Re-drive resets only the addressed operation's own posting message
- [ ] Both link shapes insert successfully; every incomplete or mixed form is rejected by the database constraint
- [ ] Entry, lines, and confirmation message are committed atomically; re-processing after a publication failure creates no second entry
- [ ] Reversing a registration returns the carrying value to 0, and a later reversal does not restate an earlier report
- [ ] Recovery ceiling compares `CarryingAmountAfter`; the 80 / 30 / 100 case is rejected
- [ ] The processing view shows a safe Arabic message, a code, and a trace id, never the raw exception text
- [ ] `OutboxMessage.LastAttemptAt` exists and is stamped on each attempt
- [ ] Performance measured against the fixed budget, with every figure recorded
- [ ] A decision record filed for: replacing the legacy model, the `Items.IsStockManaged` addition, the outbox `LastAttemptAt` addition, and the exchange-rate precision deviation (research D1, D2, D9, D11, D15)
- [ ] `docs/database-schema.md` updated for the 23 tables
- [ ] `git status` shows no unrelated files

## Known scope boundaries for this guide

| Deferred | Owner |
| --- | --- |
| HTTP routes, DTOs, OpenAPI and client regeneration | later endpoint/UI specification |
| Processing-monitor screen and the three indicator presentations | later UI specification (behaviour is already specified in FR-014b and SC-016) |
| `AssetLifecycle.feature` acceptance rewrite and its page objects | later UI specification — they target the legacy model today |
| Numeric performance targets and the target data volume | **resolved** — fixed in `plan.md` §Performance Goals; Step 6 measures them |
