# DEP-032: Remove Stored Computed Depreciation State

**Date:** 2026-09-20
**Status:** Accepted
**Deciders:** ERP-Government Team

## Context

The assets module stores totals, intermediate depreciation calculations, and current asset balances that can drift from their source transactions. The active depreciation flow uses `DepreciationScheduleLines`; `DepreciationSchedules` is a legacy table left from the replaced model.

All current project data is disposable. No production data, historical rows, or identifiers need to be migrated or preserved. The database may be recreated from the current model after the code and tests are ready. This authorization applies to the project's local/development database only; it does not authorize wiping an unknown, shared, or production database.

The wipe decision removes the need for data conversion and backfill. It does not make future posted accounting facts disposable. New depreciation runs must remain deterministic, auditable, and tied to their journal-entry lines.

## Decision

Remove stored values that can be derived from canonical transaction data. Remove the legacy `DepreciationSchedule` model completely. Replace the three stored asset balance fields with one read-time asset valuation service used by commands and queries.

`DepreciationScheduleLine.Amount` is retained. Although produced by a calculation, it becomes the approved financial fact for that asset and period when the draft is created and is the amount posted to the journal. Recomputing it later from mutable policy would allow the draft, journal entry, and historical display to disagree.

`DepreciationScheduleLine.OpeningAccumulatedDepreciation` is also retained as the calculation snapshot used to explain the approved amount. It is not the live accumulated balance of the asset.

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
| `OpeningAccumulatedDepreciation` | Keep | Opening snapshot used to calculate and explain `Amount`. |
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
| `AccumulatedDepreciation` | Remove | Sum `Amount` from posted depreciation runs for the asset. |
| `CurrentValue` | Remove | Derive through the asset valuation service from original value and posted depreciation, revaluation, and impairment facts. |
| `IsFullyDepreciated` | Remove | Compare derived accumulated depreciation with `OriginalValue - current residual value`. |

`LastDepreciationDate` remains stored because it is an event date maintained when posting completes, not a financial balance.

## Canonical Calculation Rules

Introduce a single application abstraction, for example `IAssetValuationService`, and use it everywhere that currently reads one of the removed `Assets` fields.

For a given asset and optional as-of date:

```text
AccumulatedDepreciation = SUM(DepreciationScheduleLines.Amount)
  where run status = Posted
  and DepreciationDate <= as-of date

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

## Write and Read Flow

1. Preview loads eligible assets and derives their accumulated depreciation through the valuation service.
2. Run uses the same calculator and valuation result, stores only the retained schedule-line facts, and returns the sum of the newly created line amounts.
3. Post validates `scheduleLines.Sum(Amount) > 0` and creates journal-entry lines from the stored `Amount` values.
4. Journal posting marks the run `Posted`; it no longer writes accumulated depreciation, current value, or fully-depreciated flags to `Assets`.
5. Asset and depreciation queries derive balances through set-based projections or the valuation service. No per-row database query is allowed.

## Implementation Scope

### Domain

- Remove `TotalDepreciation` from `AssetDepreciationRun`.
- Delete `DepreciationSchedule` and remove `AssetDepreciationRun.Schedules`.
- Remove the eight derived properties listed above from `DepreciationScheduleLine`.
- Remove `AccumulatedDepreciation`, `CurrentValue`, and `IsFullyDepreciated` from `Asset`.
- Refactor `DepreciationCalculator` to accept explicit original value and derived opening depreciation instead of reading cached asset balances.
- Remove the obsolete depreciation-reversal event and handler required by spec 061 task T029.

### Application

- Add the valuation abstraction and a set-based implementation contract.
- Update depreciation preview, run, post, list, detail, and asset-history queries.
- Update asset creation, update, disposal, revaluation, impairment, impairment reversal, and eligibility paths to use derived values.
- Remove writes to the deleted asset fields from accounting integration handlers.
- Derive run totals from schedule-line amounts.
- Remove irreproducible historical fields from response DTOs and frontend views; keep preview calculations.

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
- The change is breaking for the database and API and must be implemented as one coordinated change.
