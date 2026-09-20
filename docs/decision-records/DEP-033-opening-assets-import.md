# DEP-033: Opening Asset Balances Import

**Date:** 2026-09-20
**Status:** Accepted
**Deciders:** Product owner (spec 063 session: discovery answers + plan/tasks approval)

## Context

DEP-032 removed stored computed depreciation fields; `AssetValuationService` derives accumulated
depreciation as `SUM(Amount)` over posted schedule lines. There is no path to onboard assets that
already carry historical accumulated depreciation: the service ignores `OpeningAccumulatedDepreciation`,
and no import, opening run, or opening journal flow exists. Seed data proves the need
(`JournalEntrySeedData` carries 95.9M of accumulated-depreciation opening credits with no
asset-level facts behind them).

All project data is disposable (same authorization as DEP-032, local/dev database only).

## Decision

1. **Valuation**: `AccumulatedDepreciation = OpeningAccumulatedDepreciation` of the first posted
   line ordered by `(DepreciationDate, Id)` `+ SUM(Amount)` of posted lines within `asOfDate`.
   Later lines' opening snapshots are explanatory only. For assets without an opening line the
   result is identical to today (first-line opening is 0), so legacy behavior is unchanged.
2. **Opening batch modeling**: `AssetDepreciationRun.RunKind` (`Periodic = 0`, `Opening = 1`);
   run unique key becomes `(FiscalYearId, FiscalPeriodId, RunKind)`; line unique key becomes
   `(AssetId, FiscalPeriodId, DepreciationRunId)`. A dedicated `FiscalPeriods` row was rejected
   (periods 1–12 cover the year; overlap validator leaves no valid dates). Duplicate protection
   is preserved: at most one periodic + one opening line per asset and period.
3. **Accounting**: `OpeningAssetsPosted` outbox event (Constitution II transport) → async handler
   creates a Draft `Opening` entry through `CreateJournalEntryCommand` + aggregated
   `CreateJournalEntryLineCommand`s by `(AccountId, CurrencyId)` → standard
   Submit/Approve/Post with all gates. `PostDepreciationCommand` is never used for opening
   amounts. Finalization on journal `Posted`: run → `Posted`, assets → `Active`,
   `LastDepreciationDate = OpeningDate`.
4. **Equity account**: typed `AssetOpeningSettings` entity in FinancialSettings (no key-value
   store exists); org-level account, resolved transaction-time.
5. **Intake**: manual grid + Excel upload (new capability; ClosedXML already referenced, no new
   packages); template download; preview-with-errors before any persistence.
6. **Authorization**: single `AssetDepreciation.Import` permission covering the whole operation.

## Consequences

- Schema evolves through the single-baseline reset flow (local dev only); API contract grows
  (OpenAPI + `web-api-client.ts` regenerated, never hand-edited).
- Periodic depreciation behavior for existing assets is unchanged (verification: legacy-parity tests).
- Opening lines (`Amount = 0`, `Method = OpeningBalance`) are permanent historical facts and
  participate in valuation exactly once via the first-line rule.

## Verification

- Unit: standard example 100,000 / 40,000 / +2,000 → 42,000 / 58,000; `asOfDate`; draft exclusion.
- Functional (Docker): import → balanced entry → post → activation; gate rejections; idempotent retry.
- Acceptance: quickstart.md scenarios 1–3.
