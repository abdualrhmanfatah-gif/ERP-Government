# Research: إدخال الأصول الافتتاحية (063-opening-assets-import)

**Date**: 2026-09-20
**Spec**: [spec.md](spec.md)

## D1 — DEP-032 verification (pre-work gate)

**Decision**: DEP-032 is fully implemented in code and schema; no remediation required before this feature.

**Evidence**:
- `src/Domain/Assets/Entities/Asset.cs` — no `AccumulatedDepreciation` / `CurrentValue` / `IsFullyDepreciated` columns (only `OriginalValue`, dates, `LastDepreciationDate` event-date).
- `src/Domain/Assets/Entities/DepreciationScheduleLine.cs` — retains only `OpeningAccumulatedDepreciation` + `Amount` (+ keys, dates, `Method`).
- Migrations (`InitialCreate`, ModelSnapshot, Designer) — zero hits for `DepreciationSchedules`, `TotalDepreciation`, `ClosingBookValue`, `DepreciationBase`.
- Remaining `DepreciationCalculationResult` fields (`DepreciationBase`, `OpeningBookValue`, …) are transient preview-time calculations, explicitly allowed by DEP-032 §"Final Field Decisions".
- All readers derive via `IAssetValuationService`: `RunDepreciationCommand`, `PreviewDepreciationCommand`, `GetAssetByIdQuery`, disposal commands, `AssetDisposedHandler`.

**Alternatives considered**: none — verification only.

## D2 — Opening-batch modeling vs unique indexes

**Constraint** (verified in code):
- `AssetDepreciationRunConfiguration.cs:21` — unique `(FiscalYearId, FiscalPeriodId)`: one run per period.
- `DepreciationScheduleLineConfiguration.cs:31` — unique `(AssetId, FiscalPeriodId)` globally.
- `FiscalPeriod` has no opening-period concept; `PeriodNumber > 0` enforced (`CreateFiscalPeriodCommand.cs:57-58`); periods 1–12 cover the year contiguously with a non-overlap validator — a dedicated `FiscalPeriods` row has no valid dates.

**Decision**: add a `RunKind` discriminator to `AssetDepreciationRun` (`Periodic = 0`, `Opening = 1`, default `Periodic`), extend the run unique index to `(FiscalYearId, FiscalPeriodId, RunKind)`, and scope the line unique index to `(AssetId, FiscalPeriodId, DepreciationRunId)`. The user's "dedicated opening batch that never collides with periodic runs" is satisfied logically: at most one opening run + one periodic run per period, and at most one line of each kind per asset+period. Duplicate protection is preserved (still a single periodic run per period).

**Alternatives considered**:
- Dedicated `FiscalPeriods` row — rejected: no valid non-overlapping dates exist within a fully-covered fiscal year; would require calendar surgery + validator changes.
- Reuse period 1 for the opening batch — rejected: consumes period 1's single-run slot, blocking periodic depreciation for all assets (including newly acquired ones) in that period.
- No run table for opening (opening only on periodic lines / journal) — rejected: breaks DEP-032 canonical valuation rule (valuation reads schedule lines only) and loses the historical opening fact + duplicate guard.

## D3 — Journal creation path (Constitution II + user requirement)

**Decision**: follow the established two-stage system pattern.
- Stage A (transport): opening-batch post sets run `Posting` + adds domain event `OpeningAssetsPosted(SourceEntityId, PeriodId)` in the same `SaveChanges` → persisted by `DispatchDomainEventsInterceptor` into `OutboxMessage` (transactional outbox, `OutboxProcessorService` with retry/backoff). Satisfies Constitution II.
- Stage B (materialization): async integration handler (mirroring `DepreciationPostedHandler.cs`) sends accounting **commands** via mediator — `CreateJournalEntryCommand` (header, `EntryType = Opening`) + one `CreateJournalEntryLineCommand` per **aggregated** line — then the entry follows the standard `Submit → Approve → Post` lifecycle with all posting gates (balance, period lock, year open, postable accounts). Satisfies the user's "approved accounting command path". Idempotency via the existing `FindExistingEntryAsync` pattern (run→entry link + line back-reference).
- Journal lines are **aggregated by `(AccountId, CurrencyId)`** (debit per group asset account, credit per group accumulated-depreciation account, single credit to the opening-equity account) instead of per-asset lines — standard opening-entry shape (cf. `JournalEntrySeedData` blueprint) and avoids N+1 command fan-out on bulk imports.
- On journal `Posted`, a finalizer (mirroring `JournalEntryPostedHandler.cs:37`) flips the opening run to `Posted`, sets imported assets `Draft → Active`, and stamps `LastDepreciationDate = OpeningDate`.

**Alternatives considered**:
- Direct `DbContext` entity construction in the handler (periodic-flow style) — rejected: user explicitly required the accounting command path; commands also give validation + audit behavior for free.
- `PostDepreciationCommand` reuse — rejected per spec FR-008: opening amounts must never post as depreciation expense.

## D4 — Opening-balances equity account setting

**Constraint**: no key-value settings table exists; FinancialSettings exposes 6 typed entities (`IApplicationDbContext.cs:24-29`). Precedent for GL-account configuration is a nullable `AccountId` FK on the owning entity (cf. 4 account FKs on `AssetGroup`).

**Decision**: new typed single-row settings entity in FinancialSettings, e.g. `AssetOpeningSettings { OpeningBalancesEquityAccountId FK→Account (Restrict), IsActive, RowVersion }`, resolved transaction-time like other settings (cf. `IExchangeRateResolver`, period-lock checks). Rationale: the equity account is org-level (seed uses one account, `2822`), not per-asset-group, and matches the user's "system settings" answer.

**Alternatives considered**: per-`AssetGroup` nullable FK (consistent with the 4 asset accounts) — rejected: wrong granularity for a single balancing equity account; would allow divergent equity accounts per group.

## D5 — Excel/CSV import (new capability)

**Constraint**: no file-import intake exists in Web/Application (verified: `IFormFile` only in `Documents.cs:81` attachment plumbing; `ClosedXML` only in exporters; `CsvHelper` zero hits).

**Decision**: new intake reusing proven pieces — multipart upload endpoint (`IFormFile`, `RequireAuthorization`, `DisableAntiforgery` per `Documents.cs:29-31,81`) → ClosedXML parse service in Infrastructure (package already referenced) → `…/import/file/preview` returns row-level errors + totals without persisting → confirm/save reuses the same batch validator as manual import. Template download via the existing Excel exporter. No new NuGet packages.

**Alternatives considered**: CSV-only via manual parsing — rejected: Excel is the business standard here and ClosedXML is already a dependency.

## D6 — Permissions

**Decision**: `AssetDepreciation.Import = "AssetDepreciation.Import"` in the Assets block of `PermissionCodes.cs` (auto-registered as policy via the `PermissionCodes.All` loop in `Web/DependencyInjection.cs:45-55`; enforced at startup by `AuthorizationStartupValidator`). One permission covers the whole import operation (create assets + opening run + entry) for clean separation of duties; handler-level `[Authorize]` mirrors `RunDepreciationCommand.cs:15`.

**Alternatives considered**: `Assets.OpeningImport` — rejected: splits the operation across families although its lifecycle (run/post/finalize) lives entirely in the depreciation area.

## D7 — Valuation formula (FR-011)

**Decision**: `AccumulatedDepreciation = OpeningAccumulatedDepreciation` of the **first** posted line ordered by `(DepreciationDate, Id)` `+ SUM(Amount)` of all posted lines with `DepreciationDate <= asOfDate`. No double counting: later lines carry cumulative opening snapshots which are ignored; only `Amount`s accumulate. Invariant guaranteeing "first line = opening line": imported assets stay `Draft` until the opening entry posts and activates them, and `RunDepreciationCommand` only processes `Active` assets — so no periodic line can predate an asset's opening line.

**Alternatives considered**: summing `ClosingAccumulatedDepreciation` — rejected: column removed by DEP-032; summing per-line closings would multiply-count.

## D8 — Currency

**Decision**: opening journal lines carry the asset's `CurrencyId` with `ExchangeRate` resolved at `OpeningDate` via `IExchangeRateResolver` (Official rate type); base-currency balancing stays ephemeral at post time via `ICurrencyConversionService`, unchanged. (Improvement over the periodic handler's hardcoded `ExchangeRate = 1`, required for correct foreign-asset opening balances.)

## D9 — Sequences and constants

**Decision**: reuse document keys — opening runs take `DEP-######` (`AssetDepreciationRun` key), the opening entry takes `JRN-######` (`JournalEntry` key); no `PrefixMap`/seed changes. New `DepreciationMethods` constants class in `Domain/Assets/Constants` (mirroring `AssetAcquisitionTypes`) holding `OpeningBalance`; existing free-text group methods untouched.

## Open minor point (deferred to tasks)

- Exact finalizer placement for run→`Posted` + bulk activation (extend `JournalEntryPostedHandler` vs dedicated handler) — internal structure, no spec impact.
