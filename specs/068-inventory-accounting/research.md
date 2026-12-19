# Research: Inventory Completion & Accounting Integration

## Decisions

### D1 — GL posting mechanism: event/outbox (Principle II)
- **Decision**: Inventory postings are triggered by a domain event (`StockMovementPostingRequested`) persisted atomically with the movement, processed by an accounting integration handler (`StockMovementPostingRequestedHandler`) that calls `CreateSystemJournalEntryCommand`. Manual re-drive supported.
- **Rationale**: Consistent with Asset module (`AssetOperationPostingRequestedHandler`); satisfies Principle II (cross-module financial effects via events/outbox).
- **Alternatives considered**: Direct synchronous call to `CreateSystemJournalEntryCommand` (as Revenue does) — rejected because it bypasses the outbox and durability guarantees for financial effects.

### D2 — WMA scope: item-level (whole organization)
- **Decision**: Single `AverageCost` per `Item`. Per-warehouse quantities derived from `StockTransactions` grouped by warehouse. No per-warehouse valuation.
- **Rationale**: Government requirement (agreed); simpler; no new tables.
- **Alternatives considered**: Per-warehouse valuation — rejected (out of scope, added complexity).

### D3 — StockIssue: header-only
- **Decision**: `StockIssues` table is a document header only. Lines are `StockTransactions` rows (`TransactionType="Issue"`, `ReferenceType="StockIssue"`, `ReferenceId=issue.Id`).
- **Rationale**: Reuses existing movement table; no duplicate detail table.
- **Alternatives considered**: Separate `StockIssueDetails` table — rejected (redundant).

### D4 — ItemCategory ↔ Account link
- **Decision**: Add FK + Navigation + index for `ExpenseAccountId` and `InventoryAccountId` only. `TaxAccountId` stays nullable/optional (no FK mandated).
- **Rationale**: Focus on inventory and expense accounts (per agreed design). Tax not in scope.
- **Alternatives considered**: Link all three — rejected (unnecessary).

### D5 — Opening stock handling
- **Decision**: Opening quantities recorded as `StockTransactions` (TransactionType="Opening"), one row per (Item, Warehouse). `Item.OpeningStock` usage deprecated (set to 0). `AverageCost` (opening) = Σ(qty×cost)/Σqty. GL value posted via existing `CreateNextYearOpeningCommand` (quantity tracking only, no duplicate).
- **Rationale**: Per-warehouse extractability + single source of truth + no GL duplicate.
- **Alternatives considered**: Keep `Item.OpeningStock` as global — rejected (no per-warehouse extractability).

### D6 — Idempotency & concurrency
- **Decision**: (a) DB filtered unique index on `JournalEntries (SourceType, SourceId, SourceAttempt, SourceOperation)` already exists. (b) App-level: try create → on unique violation → re-lookup → reuse. (c) `Item.RowVersion` optimistic concurrency for `AverageCost` update → retry on conflict.
- **Rationale**: Dual guard (DB + application) for correctness under concurrency.
- **Alternatives considered**: Lookup-only — rejected (race condition).

### D7 — Stock take surplus account
- **Decision**: Accountant selects revenue account from Group 4 at approval time (verified candidate: 429 "إيرادات أخرى ومختلفة"). Not hardcoded. Block approval if `AverageCost` is null for a surplus item.
- **Rationale**: Government accounting requires appropriate revenue account; not fixed in code.

### D8 — Accrual handling
- **Decision**: If accrual entry is Posted → reclassify (Dr Inventory / Cr Expense) capped at remaining accrual balance. If Draft/null → record liability (Dr Inventory / Cr AP). Block posting of Draft accrual if GRN confirmed.
- **Rationale**: Prevents duplicate commitment; price variance absorbed in expense.

### D9 — Issue guard
- **Decision**: Block issue if `issueQty > available in warehouse` (base units). Error returned.
- **Rationale**: No over-issue.

### D10 — Unit conversion
- **Decision**: Use `StockTransaction.ConversionFactor` stored at movement time (null → 1). Do not recompute from `ItemUnit`.
- **Rationale**: Historical accuracy.

## Alternatives Considered (Rejected)

- Per-warehouse valuation (out of scope).
- Separate `StockIssueDetails` table (redundant).
- Fixed account codes (rejected per design).
- Direct GL write bypassing outbox (violates Principle II).
- Deleting posted movements (prohibited; reversal only).