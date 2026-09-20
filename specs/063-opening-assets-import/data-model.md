# Data Model: إدخال الأصول الافتتاحية (063-opening-assets-import)

**Source**: [spec.md](spec.md) · [research.md](research.md) (D2, D4, D7, D9)

## Changed entities

### `AssetDepreciationRun` (+ column)

| Field | Type | Notes |
|---|---|---|
| `RunKind` (NEW) | `AssetDepreciationRunKind` enum (`Periodic = 0`, `Opening = 1`), default `Periodic` | Discriminator (research D2) |
| `RunNumber` | string, unique | Reuses `DEP-######` sequence (research D9) |
| `Status` | `Draft → Posting → Posted` | Same lifecycle as periodic runs |
| `JournalEntryId` | int?, unique-filtered | Opening entry link (idempotency anchor) |

Index change: unique `(FiscalYearId, FiscalPeriodId)` → unique `(FiscalYearId, FiscalPeriodId, RunKind)`.

### `DepreciationScheduleLine` (index change + new method value)

| Field | Type | Notes |
|---|---|---|
| `Method` | string | New allowed value `OpeningBalance` (constant, research D9) |
| `OpeningAccumulatedDepreciation` | decimal(23,6) | Historical opening balance on opening lines; calculation snapshot on periodic lines |
| `Amount` | decimal(23,6) | `0` on opening lines; posted periodic amounts otherwise |

Index change: unique `(AssetId, FiscalPeriodId)` → unique `(AssetId, FiscalPeriodId, DepreciationRunId)`.
Valuation rule (research D7): opening from first posted line by `(DepreciationDate, Id)` + `SUM(Amount)`.

## New entities

### `AssetOpeningSettings` (FinancialSettings module)

| Field | Type | Notes |
|---|---|---|
| `OpeningBalancesEquityAccountId` | int FK → `Account`, `Restrict` | Credit account for total net book value (research D4) |
| `IsActive` | bool | Exactly one active row (enforced server-side) |
| `RowVersion` | concurrency token | Per Constitution VI |

### `OpeningAssetsPosted` (domain event)

Shape mirrors `DepreciationPosted`: `{ SourceEntityId (opening run id), PeriodId, OccurredAt }`, implements `IHasSourceEntity`. Transported via transactional outbox (research D3).

## Unchanged entities (read/drive only)

- `Asset` — no schema change (DEP-032 verified). Lifecycle used: `Draft → Active` (existing `UpdateAssetCommand` transitions); `LastDepreciationDate` stamped with `OpeningDate` on finalization (mirrors `JournalEntryPostedHandler.cs:37`).
- `JournalEntry` / `JournalEntryLine` — entry created with `EntryType = Opening`, `IsSystemGenerated = true`, `Ref = opening run number`; lines aggregated by `(AccountId, CurrencyId)` with `AssetDepreciationRunId` link (research D3).
- `FiscalYear` / `FiscalPeriod` — no change; posting requires unlocked+active period and `Open` year (existing gates).
- `DocumentSequence` — no new keys (research D9).

## Validation rules (from spec FR-003/FR-004, server-side per Constitution III)

- Per line: `OpeningAccumulatedDepreciation >= 0`; `<= OriginalValue − ResidualValue`; `OpeningDate >= DepreciationStartDate`.
- One opening balance per asset (guarded by the scoped unique index + application check with stable error code + Arabic message per Constitution XIII).
- Fully-depreciated-at-import assets accepted and activated, excluded from periodic runs by the existing `DepreciationEligibilityFilter`.

## Schema delivery

Model changes ship through the repo's single-baseline flow: edit entities/configs → re-baseline `InitialCreate` locally via `scripts/reset-ef-database.ps1` (local dev only) → never hand-edit migration/Designer/snapshot files (AGENTS.md).
