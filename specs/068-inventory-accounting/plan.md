# Implementation Plan: Inventory Completion & Accounting Integration

**Branch**: `068-inventory-accounting` | **Date**: 2026-12-19 | **Spec**: [spec.md](./spec.md)

**Input**: Feature specification from `/specs/068-inventory-accounting/spec.md`

## Summary

Complete the Inventory module so it covers the government's core stock operations (receipt, issue, continuous balance, weighted-average valuation, stock take & adjustment, opening stock) and integrates with the general ledger. The design reuses existing tables, the existing accounting posting service (`CreateSystemJournalEntryCommand`), the event/outbox integration pattern (as in Assets), and the existing reversal command. Only one new table (`StockIssues`, header-only) and one FK/Navigation upgrade on `ItemCategory` are required. No new accounting service or fixed account codes.

## Technical Context

**Language/Version**: C# / .NET 10 (SDK pinned in `global.json`); React 19 + TypeScript 5.9 (frontend, deferred to later phases)
**Primary Dependencies**: EF Core 10 / SQL Server, MediatR 14, FluentValidation, AutoMapper, NUnit 4 (tests), Aspire (functional tests)
**Storage**: SQL Server (Aspire container in dev/test; local SQL Express for EF tooling)
**Testing**: Unit (`tests/Application.UnitTests`), Functional (`tests/Application.FunctionalTests`, real DB + Respawn), Acceptance (Playwright, deferred)
**Target Platform**: Linux containers / Windows dev; Web API + SPA host
**Project Type**: Web application (Clean Architecture: Domain → Application → Infrastructure → Web)
**Performance Goals**: Standard web-app expectations; inventory balance derivation uses indexed queries (ItemId, WarehouseId)
**Constraints**: Warnings-as-errors; no hard-coded accounts; idempotent postings; optimistic concurrency (RowVersion); Restrict FKs; no hard deletes
**Scale/Scope**: Government entity; thousands of items; per-warehouse quantities; single WMA per item

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

- **I. Layered Architectural Integrity**: All new logic in Application (commands/queries/handlers) + Domain entities. Endpoints delegate. ✅
- **II. Bounded Contexts & Event-Carried Integration**: Inventory GL postings triggered via a domain event + outbox handler (consistent with `AssetOperationPostingRequested`), NOT direct cross-module table writes. Reuses `CreateSystemJournalEntryCommand`. ✅
- **III. Server-Side Business-Rule Integrity**: All rules (availability, WMA, approval gates, period lock) enforced server-side. ✅
- **IV. Financial Integrity**: Balanced entries; posting gates (approved, fiscal year open, period unlocked, account postable); reversal via `ReverseJournalEntryCommand`; system-generated flagged. ✅
- **V. Budget Control**: GRN confirms liquidate encumbrance (existing). No new budget logic. ✅
- **VI. Data Integrity**: New table via migration; Restrict FKs; RowVersion on mutable records; explicit decimal precision; idempotent seeding. ✅
- **VII. Authorization**: New endpoints/commands declare permissions (`StockIssues.*`, `StockTakes.*` workflow). ✅
- **VIII. Approval Workflows & Audit Immutability**: StockTake approval persisted as status transition; audit via existing infrastructure. ✅
- **IX. API & Frontend Contract Integrity**: OpenAPI regeneration after endpoint changes. ✅
- **X. UI & Design System**: Frontend (deferred phases) follows tokens/RTL. ✅
- **XI. Testing, Verification, Evidence**: Unit + functional tests for new use cases; financial invariants covered by functional tests. ✅
- **XII. Controlled Architectural Change**: No new module; no new integration pattern (reuses existing). No decision record required. ✅
- **XIII. Error Handling**: Structured errors with codes/categories (per `docs/error-handling.md`). ✅

**Constitution Check: PASS** (no violations; no complexity justification needed).

## Project Structure

### Documentation (this feature)

```text
specs/068-inventory-accounting/
├── plan.md              # This file
├── research.md          # Phase 0 output
├── data-model.md        # Phase 1 output
├── quickstart.md        # Phase 1 output
├── contracts/           # Phase 1 output
│   └── inventory-operations.md
└── tasks.md             # Phase 2 output (/speckit.tasks - not yet created)
```

### Source Code (repository root)

```text
src/
├── Domain/Inventory/Entities/
│   ├── StockIssue.cs            # NEW (header only)
│   ├── Item.cs                 # existing (AverageCost, RowVersion)
│   ├── ItemCategory.cs         # existing (add FK/Navigation to Account)
│   ├── StockTransaction.cs     # existing (no new columns)
│   ├── StockTake.cs            # existing (status handling)
│   └── StockTakeDetail.cs      # existing
├── Application/Inventory/
│   ├── StockIssues/            # NEW (Commands: Create, Post, Reverse; Queries)
│   ├── StockTakes/             # NEW (Commands: Start, Complete, Approve)
│   ├── Items/                  # existing (WMA, AvailableQuantity derivation)
│   └── ItemCategories/         # existing (account validation)
├── Application/Accounting/Integration/Inventory/
│   └── StockMovementPostingRequestedHandler.cs   # NEW (outbox handler)
├── Infrastructure/Data/Configurations/Inventory/
│   ├── StockIssueConfiguration.cs   # NEW
│   └── ItemCategoryConfiguration.cs # MODIFIED (FK+Navigation+index)
└── Web/Endpoints/Inventory/
    ├── StockIssues.cs          # NEW
    └── StockTakes.cs           # NEW (workflow endpoints)
```

**Structure Decision**: Follows the existing Clean Architecture layout. New code is added within the existing Inventory and Accounting modules; no new projects. The `StockIssues` header is the only new table; stock-take workflow reuses existing tables.

## Complexity Tracking

> No violations — section left empty.

---

## Phase 0: Research (see research.md)

All NEEDS CLARIFICATION items resolved from the agreed v6 Final design and codebase inspection. See `research.md` for decisions and rationale.

## Phase 1: Design (see data-model.md, contracts/, quickstart.md)

Data model, contracts, and validation guide are in the companion files. Key design decisions:
- Event/outbox pattern for GL posting (Principle II).
- `StockIssues` header-only; lines = `StockTransactions`.
- `ItemCategory` ↔ `Account` FK + Navigation (2 accounts: Inventory, Expense).
- WMA at item level; per-warehouse quantities derived.
- Opening stock as Opening StockTransactions (quantity only; GL via existing opening entry).
- RowVersion concurrency on Item; DB unique index on JournalEntry source tuple.

## Done When

- [ ] Phase 0 research complete (`research.md`)
- [ ] Phase 1 design complete (`data-model.md`, `contracts/`, `quickstart.md`)
- [ ] Extension hooks dispatched or skipped
- [ ] Completion reported with branch, plan path, and generated artifacts