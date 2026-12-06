# DEP-032: Remove Stored Computed Depreciation State

**Date:** 2026-09-20
**Status:** Accepted
**Deciders:** ERP-Government Team

## Context

The assets module stores totals, intermediate depreciation calculations, and current asset balances that can drift from their source transactions. The active depreciation flow uses `DepreciationScheduleLines`; `DepreciationSchedules` is a legacy table left from the replaced model.

All current project data is disposable. No production data, historical rows, or identifiers need to be migrated or preserved. The database may be recreated from the current model after the code and tests are ready. This authorization applies to the project's local/development database only; it does not authorize wiping an unknown, shared, or production database.

The wipe decision removes the need for data conversion and backfill. It does not make future posted accounting facts disposable. New depreciation runs must remain deterministic, auditable, and tied to their journal-entry lines.

The system must also support bringing existing assets into service at the start of a fiscal period. Those assets already have historical cost and accumulated depreciation. Their opening accumulated depreciation is an opening-balance fact, not depreciation expense for the go-live period.

## Decision

Remove stored values that can be derived from canonical transaction data. Remove the legacy `DepreciationSchedule` model completely. Replace the three stored asset balance fields with one read-time asset valuation service used by commands and queries.

`DepreciationScheduleLine.Amount` is retained. Although produced by a calculation, it becomes the approved financial fact for that asset and period when the draft is created and is the amount posted to the journal. Recomputing it later from mutable policy would allow the draft, journal entry, and historical display to disagree.

`DepreciationScheduleLine.OpeningAccumulatedDepreciation` is also retained as the calculation snapshot used to explain the approved amount. It is not the live accumulated balance of the asset.

For an opening asset, the first posted schedule line additionally seeds the historical accumulated depreciation brought into the system. Later schedule lines may retain their opening snapshot for audit, but valuation uses the opening value from the first posted line only and never sums the opening value from every line.

## Final Field Decisions

### `AssetDepreciationRuns`

| Field | Decision | Replacement |
|-------|----------|-------------|
| `TotalDepreciation` | Remove | Sum `DepreciationScheduleLines.Amount` for the run. |

### `DepreciationSchedules`

Remove the table, entity, EF configuration, DbSets, navigation properties, and remaining references. Do not add a new writer for this legacy table.

Spec 061 does not support depreciation reversal. Remove the obsolete `DepreciationReversed` event and handler instead of migrating that handler to the active table.

### `DepreciationScheduleLines`

| Field | Decision | Source after the change |
|-------|----------|-------------------------|
| `DepreciationRunId` | Keep | Run relationship. |
| `AssetId` | Keep | Asset relationship. |
| `FiscalYearId` | Keep | Run/fiscal-period identity. |
| `FiscalPeriodId` | Keep | Run/fiscal-period identity. |
| `DepreciationDate` | Keep | Date served by this line. |
| `Method` | Keep | Policy snapshot used by the calculation. |
| `OpeningAccumulatedDepreciation` | Keep | Opening snapshot used to calculate and explain `Amount`; on the first posted line it may seed the asset's imported opening accumulated depreciation. |
| `Amount` | Keep | Authoritative draft/posted depreciation fact and journal source amount. |
| `ResidualValue` | Remove | Needed only during preview/run calculation; do not expose it as historical data after removal. |
| `DepreciationBase` | Remove | Calculate during preview/run only. |
| `Rate` | Remove | Calculate during preview/run only. |
| `PeriodNumber` | Remove | Read from `FiscalPeriod.PeriodNumber`. |
| `TotalPeriods` | Remove | Calculate during preview from effective useful life x 12; remove it from stored historical DTOs. |
| `OpeningBookValue` | Remove | `Asset.OriginalValue - OpeningAccumulatedDepreciation`. |
| `ClosingAccumulatedDepreciation` | Remove | `OpeningAccumulatedDepreciation + Amount`. |
| `ClosingBookValue` | Remove | `Asset.OriginalValue - OpeningAccumulatedDepreciation - Amount`. |

The API contract is allowed to change. Fields removed from historical storage that cannot be reproduced as historical facts (`ResidualValue`, `DepreciationBase`, `Rate`, and `TotalPeriods`) must be removed from historical response DTOs and the frontend. They remain available in the preview response as transient calculations.

### `Assets`

| Field | Decision | Replacement |
|-------|----------|-------------|
| `AccumulatedDepreciation` | Remove | Derive the first posted line's opening accumulated depreciation plus posted line amounts up to the requested date. |
| `CurrentValue` | Remove | Derive through the asset valuation service from original value and posted depreciation, revaluation, and impairment facts. |
| `IsFullyDepreciated` | Remove | Compare derived accumulated depreciation with `OriginalValue - current residual value`. |

`LastDepreciationDate` remains stored because it is an event date maintained when posting completes, not a financial balance.

## Canonical Calculation Rules

Introduce a single application abstraction, for example `IAssetValuationService`, and use it everywhere that currently reads one of the removed `Assets` fields.

For a given asset and optional as-of date:

```text
EligibleLines = DepreciationScheduleLines
  where run status = Posted
  and DepreciationDate <= as-of date

OpeningSeed = OpeningAccumulatedDepreciation
  from the first EligibleLine ordered by DepreciationDate, then Id

AccumulatedDepreciation = OpeningSeed + SUM(EligibleLines.Amount)

NetRevaluation = SUM(posted AssetRevaluationDetails.RevaluationAmount)

NetImpairment = SUM(completed AssetImpairmentDetails.LossAmount)
  (the original row remains a fact and the completed reversal row carries a negative LossAmount)

CurrentValue = OriginalValue
  + NetRevaluation
  - NetImpairment
  - AccumulatedDepreciation

IsFullyDepreciated = AccumulatedDepreciation
  >= OriginalValue - CurrentResidualValue
```

Only completed financial facts participate. Draft, posting, failed, and cancelled transactions do not. A completed impairment later marked `Reversed` remains in the aggregation together with its completed negative reversal row; excluding the original would overstate current value. The service must encode these status rules once and apply them consistently to depreciation, revaluation, impairment, disposal, list/detail queries, and eligibility checks.

The existing depreciation rule from spec 061 remains unchanged: revaluation and impairment do not change the depreciation base in this version. They affect `CurrentValue`, not the periodic depreciation amount.

`OpeningAccumulatedDepreciation` values on later lines are explanatory snapshots and must not be added again. If there is no posted line on or before the as-of date, both the opening seed and accumulated depreciation are zero.

## Opening Asset Import

Introduce a dedicated application use case named `ImportOpeningAssetsCommand`. It is an opening-balance import, not a depreciation run calculation, and it must not call `PostDepreciationCommand`.

For each asset, the command accepts the normal asset master data plus:

```text
OriginalValue
PurchaseDate
DepreciationStartDate
UsefulLifeYears
OpeningAccumulatedDepreciation
OpeningDate
```

One import batch creates:

1. The assets in `Assets`, initially in draft state.
2. One draft `AssetDepreciationRun` that acts as the opening-balance batch header.
3. One `DepreciationScheduleLine` per imported asset with:

```text
OpeningAccumulatedDepreciation = imported historical balance
Amount                         = 0
Method                         = OpeningBalance
DepreciationDate               = OpeningDate
```

`OpeningBalance` must be a domain constant, not a repeated string literal. Using `Method` to identify the opening line is an accepted constraint of reusing the existing schema; it does not mean that opening balances are a depreciation method or current-period depreciation expense. The batch itself is explicitly typed (`AssetDepreciationRun.RunKind = Opening`), so opening batches never enter the periodic posting path.

The opening batch is a distinct run kind. Run uniqueness is scoped to `(FiscalYearId, FiscalPeriodId, RunKind)` and line uniqueness to `(AssetId, FiscalPeriodId, DepreciationRunId)`, so an opening batch may share the first operating period with regular depreciation without blocking it. This supports year-start go-live when no prior period exists.

The import must validate:

```text
OpeningAccumulatedDepreciation >= 0
OpeningAccumulatedDepreciation <= OriginalValue - ResidualValue
OpeningDate >= DepreciationStartDate
NetBookValue = OriginalValue - OpeningAccumulatedDepreciation
NetBookValue >= ResidualValue
```

It must also reject duplicate asset identifiers and a second opening balance for the same asset.

## Opening Accounting

The opening batch creates a separate draft opening journal entry through a trusted internal accounting command for system-generated entries (no interactive HTTP user, `IsSystemGenerated = true`); the user-facing journal commands require an authenticated user and cannot be called from the outbox consumer. It must not use the normal depreciation posting handler because no current-period depreciation expense exists.

For each imported asset, the accounting effect is:

```text
Debit  Asset cost account                 OriginalValue
Credit Accumulated depreciation account   OpeningAccumulatedDepreciation
Credit Opening balance/equity account      NetBookValue
```

The journal must balance, respect currency conversion and fiscal-period locking, and retain a traceable link to the opening batch and its schedule lines. Posting the journal marks the opening batch `Posted`; only then may the imported assets be activated. If the corresponding general-ledger opening balances were already imported elsewhere, the command must reject duplicate posting rather than create the accounting amounts again.

Aggregated lines are tagged with `AssetDepreciationRunId` so every line remains traceable to the batch; zero aggregated amounts are omitted and a batch whose totals are all zero is rejected. Cancelling the linked entry before posting returns the batch to `Draft` for a safe retry (idempotent re-creation). Reversing a posted opening entry is rejected in this version with a stable error; corrections use manual adjusting entries. Imported assets cannot be activated or materially edited through the normal asset screens until the opening journal is posted.

## Frontend Experience

The existing `/assets/create` page remains the entry point for a newly acquired asset with no historical depreciation. It must not gain an `OpeningAccumulatedDepreciation` input or submit to the opening-import command. Opening assets use a separate workflow because one confirmation creates asset masters, opening schedule lines, and an opening accounting entry.

The opening workflow reuses the existing asset field controls, lookup hooks, Arabic labels, fiscal-period selectors, money display, status badges, journal preview, and server-error presentation. It does not embed the complete `AssetForm`: its attachment, history, and transaction tabs are inappropriate inside a batch editor. Imported assets use the existing asset detail page after creation, where attachments and other normal maintenance remain available.

### Navigation and Routes

Add `Opening Assets` (`الأصول الافتتاحية`) under the existing Assets navigation group, visible only to users with the opening-import permission. Add these protected routes before implementation is considered complete:

```text
/assets/opening-assets             opening-batch list
/assets/opening-assets/import      manual batch entry and preview
/assets/opening-assets/:id         review, posting, and journal traceability
```

Use one dedicated permission, for example `AssetDepreciation.Import`, for viewing, creating, and posting opening batches unless the security model later requires separate view/import/post permissions. Backend authorization remains authoritative; hiding a navigation item is not an authorization control.

### Opening-Batch List

The list page follows the current asset-depreciation list pattern but must not mix opening batches with periodic depreciation runs. It shows:

```text
RunNumber
OpeningDate
FiscalYear / FiscalPeriod
AssetsCount
TotalOriginalValue
TotalOpeningAccumulatedDepreciation
TotalNetBookValue
Status
JournalEntryId
```

Rows open the batch detail page. Filters include status, fiscal year, and search by run number or asset code/name. Statuses use `StatusBadge` with Arabic text and are never communicated by color alone.

### Manual Import Page

The first implementation supports manual batch entry (P1). Spreadsheet/CSV upload is included as a P2 increment in spec 063 with its contract in `specs/063-opening-assets-import/contracts/api.md` (template download and preview returning parsed rows).

The page has two unframed working sections:

1. Batch header: fiscal year, fiscal period, opening date, and notes.
2. Asset rows: an editable desktop grid and a compact row editor on narrow viewports.

Each asset row contains the reusable asset-master fields required by `CreateAssetCommand`, plus `OpeningAccumulatedDepreciation`. `OpeningDate` belongs to the batch header and is not repeated as an independently editable value on every row. The minimum row fields are:

```text
Name
AssetGroupId
LocationId / EmployeeId
AssetTag / Barcode / SerialNumber
CurrencyId / ExchangeRateId
OriginalValue / AcquisitionCost
PurchaseDate / DepreciationStartDate
AcquisitionType / UsefulLifeYears
OpeningAccumulatedDepreciation
Notes
Required AttributeValues for the selected asset group
```

Required custom attributes appear in the responsive row editor after the asset group is selected and use the existing attribute definitions and validation rules. Per-asset attachments are not part of batch entry; they remain available from the existing asset detail page after the draft asset has been created.

The row displays these read-only derived values after the group and monetary fields are known:

```text
ResidualValue
NetBookValue = OriginalValue - OpeningAccumulatedDepreciation
IsFullyDepreciated
```

Users can add, duplicate, and remove draft rows. Icon actions use Lucide icons with accessible Arabic labels and tooltips. Changing any header or row value invalidates the previous preview.

The page sends all rows to a server-side preview before saving. Client validation provides immediate required-field feedback, but it never replaces server validation. Server row errors are mapped by row index and field, shown beside the affected control, and summarized above the rows with focus links to each invalid row. The page preserves valid user input after a failed preview. The preview returns a server-computed input hash; save and update requests must carry the matching hash or the server rejects them as stale.

A persistent summary band shows:

```text
AssetsCount
TotalOriginalValue
TotalOpeningAccumulatedDepreciation
TotalNetBookValue
ValidRows / InvalidRows
```

`Save Draft` remains disabled until the latest server preview has no errors and still matches the current inputs. Saving calls `ImportOpeningAssetsCommand` once for the entire batch and navigates to the resulting batch detail page. Repeated clicks and retries must not create duplicate assets or opening lines.

### Opening-Batch Detail

The detail page is the review and posting surface. It shows the batch status, fiscal period, opening date, totals, notes, imported assets, and linked journal entry. Its asset table shows code, name, group, original value, opening accumulated depreciation, net book value, and fully-depreciated state.

Only a draft batch exposes the `Post Opening Balances` action. The confirmation dialog states the three accounting totals without presenting opening depreciation as current-period expense. While posting, actions are disabled and the status is refreshed. After posting, the page exposes the existing journal preview to authorized accounting users and links each asset to the existing asset detail page.

Loading, empty, validation, authorization, posting, posted, and failed-request states must be explicit. The page must be Arabic-first RTL, keyboard operable, responsive without page-level horizontal overflow, compatible with light and dark modes, and built only from existing design tokens and shared UI primitives.

### Existing Asset Screens

The existing asset create/edit form never accepts either stored or opening accumulated depreciation. The asset detail page continues to display these read-only values supplied by `IAssetValuationService`:

```text
AccumulatedDepreciation
CurrentValue / NetBookValue
IsFullyDepreciated
```

Use the Arabic term `مجمع الإهلاك` consistently instead of alternating with `الإهلاك المتراكم`. The asset list adds set-based derived accumulated depreciation and net book value columns; it must not issue one valuation query per row. The asset depreciation history shows the opening line as `رصيد افتتاحي`, with `Amount = 0`, and does not label that zero as depreciation expense.

### Frontend Data Flow

Add React Query hooks and stable query keys for opening-batch list, preview, import, detail, and post. Mutations invalidate opening batches, asset lists/details, depreciation history, and journal queries as appropriate. Request and response DTOs come from regenerated OpenAPI output; `web-api-client.ts` must never be edited manually.

## Write and Read Flow

1. Opening import creates draft assets, one draft opening batch, and zero-amount opening schedule lines.
2. Review validates asset totals, opening accumulated depreciation, net book values, account mappings, and duplicate protection.
3. The accounting path creates and posts the balanced opening journal; posting marks the opening batch `Posted` and permits asset activation.
4. Preview loads eligible active assets and derives their accumulated depreciation through the valuation service, including the first posted opening seed.
5. A normal run uses the same calculator and valuation result, stores only the retained schedule-line facts, and returns the sum of the newly created line amounts.
6. Normal depreciation posting validates `scheduleLines.Sum(Amount) > 0` and creates journal-entry lines from stored `Amount`; opening batches are rejected from this path.
7. Journal posting marks a normal run `Posted`; it no longer writes accumulated depreciation, current value, or fully-depreciated flags to `Assets`.
8. Asset and depreciation queries derive balances through set-based projections or the valuation service. No per-row database query is allowed.

## Implementation Scope

### Domain

- Remove `TotalDepreciation` from `AssetDepreciationRun`.
- Delete `DepreciationSchedule` and remove `AssetDepreciationRun.Schedules`.
- Remove the eight derived properties listed above from `DepreciationScheduleLine`.
- Remove `AccumulatedDepreciation`, `CurrentValue`, and `IsFullyDepreciated` from `Asset`.
- Refactor `DepreciationCalculator` to accept explicit original value and derived opening depreciation instead of reading cached asset balances.
- Remove the obsolete depreciation-reversal event and handler required by spec 061 task T029.
- Define `OpeningBalance` once as the domain marker for opening schedule lines.

### Application

- Add the valuation abstraction and a set-based implementation contract.
- Update depreciation preview, run, post, list, detail, and asset-history queries.
- Update asset creation, update, disposal, revaluation, impairment, impairment reversal, and eligibility paths to use derived values.
- Remove writes to the deleted asset fields from accounting integration handlers.
- Derive run totals from schedule-line amounts.
- Remove irreproducible historical fields from response DTOs and frontend views; keep preview calculations.
- Add `ImportOpeningAssetsCommand` with preview/review and confirmation boundaries; do not model it as a depreciation calculation service.
- Update the valuation service to use the first posted opening seed plus posted amounts, including correct as-of filtering.
- Add an opening-accounting integration path that creates the balanced draft journal without debiting depreciation expense.
- Prevent normal depreciation posting from accepting an opening batch.

### Web and Frontend

- Add protected opening-batch list, manual import, detail, preview, and post endpoints.
- Add `AssetDepreciation.Import` to backend permission codes and the frontend permission map, then require it on every opening route and endpoint.
- Add the `الأصول الافتتاحية` navigation item and the three routes documented above.
- Implement the opening frontend under `src/Web/ClientApp/src/features/assets/opening-assets/` using React Query and shared UI primitives.
- Reuse core asset inputs and lookup hooks without reusing the normal asset-create submit handler.
- Keep opening accumulated depreciation out of the normal asset create/edit form.
- Display the derived accumulated depreciation, net book value, and fully-depreciated state on existing asset views; add the first two to the asset list through a set-based API response.
- Render opening schedule lines with opening-specific Arabic labels instead of periodic-depreciation wording.
- Regenerate OpenAPI and `web-api-client.ts`, then run frontend lint, design checks, component tests, and the opening-import acceptance journey.

### Infrastructure and Schema

- Remove the legacy `DepreciationSchedules` DbSet and configuration.
- Remove EF configuration for deleted properties and columns.
- Update `IApplicationDbContext` and `ApplicationDbContext`.
- Update spec 061 (`spec.md`, `data-model.md`, and `tasks.md`) so it no longer requires the deleted columns.
- Recreate the single `InitialCreate` baseline with the repository reset workflow after the model builds successfully.
- Before running the destructive reset, resolve and display the exact database target and verify that it is the disposable local/development database.
- Do not hand-edit EF migration, designer, or model snapshot files.
- Regenerate OpenAPI and `web-api-client.ts` because historical DTOs change.

No data migration, compatibility view, backfill, or dual-write period is required. Existing project data is intentionally discarded.

## Verification

Add focused tests that prove:

1. Preview and run calculate the same amount for identical inputs.
2. A stored line amount is the amount used to build both sides of its journal entry.
3. Run totals equal the sum of line amounts without a stored total column.
4. Only posted depreciation contributes to accumulated depreciation.
5. Revaluation and impairment affect current value while leaving the depreciation base unchanged.
6. Impairment reversal includes both the original `Reversed` fact and the completed negative reversal fact, restoring current value exactly once.
7. Eligibility and `IsFullyDepreciated` use the same derived accumulated balance.
8. Asset list/detail, disposal, revaluation, and impairment paths return the same valuation for the same as-of date.
9. Historical response contracts no longer contain fields that cannot be reproduced after their columns are removed.
10. An opening line with `OpeningAccumulatedDepreciation = 40,000` and `Amount = 0` produces accumulated depreciation of `40,000` after posting.
11. Later schedule-line opening snapshots are not summed a second time.
12. An as-of date before the opening line returns zero; an as-of date after it includes the opening seed and only posted amounts up to that date.
13. Opening import rejects negative balances, balances above the depreciable amount, duplicate opening balances, and invalid dates.
14. Opening accounting debits asset cost, credits accumulated depreciation and opening equity, balances exactly, and never debits depreciation expense.
15. The first normal depreciation run starts from the imported opening accumulated depreciation.
16. The normal asset-create page contains no opening accumulated depreciation field and still creates only a normal draft asset.
17. Editing any opening-import input invalidates the prior preview; saving is blocked until a matching error-free server preview exists.
18. Row-level server errors remain attached to the correct row and field without clearing valid rows.
19. Opening-batch totals displayed before save equal the saved batch totals and opening journal totals.
20. Posting cannot be triggered twice, and pending actions prevent duplicate submissions.
21. Existing asset detail, list, and depreciation history display the imported opening balance through derived read models without per-row queries.
22. Opening lines are labelled as opening balances and are never presented as current-period depreciation expense.

Run:

```text
dotnet build
dotnet test tests/Application.UnitTests
dotnet test tests/Application.FunctionalTests
```

Functional tests require Docker. Regenerate the OpenAPI document and TypeScript client, then run frontend lint and relevant acceptance tests.

## Consequences

- Current project data is destroyed when the local database is reset; this is explicitly accepted.
- Stored totals and cached asset balances cannot drift from transaction facts.
- Reads become more complex and must use set-based aggregation with appropriate indexes.
- Historical depreciation output is intentionally smaller; preview retains the full transient calculation breakdown.
- `Amount` remains stored because it is the financial fact posted to accounting, not a replaceable display cache.
- Imported opening accumulated depreciation contributes once as the seed from the first posted line. Opening snapshots on later lines remain explanatory and are not additional balances.
- Reusing `AssetDepreciationRun` and `Method = OpeningBalance` avoids a new table or column but requires explicit guards so opening batches cannot enter normal depreciation posting.
- The change is breaking for the database and API and must be implemented as one coordinated change.
