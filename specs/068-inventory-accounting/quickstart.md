# Quickstart: Inventory Completion & Accounting Integration

## Prerequisites

- Docker running (Aspire SQL Server container).
- .NET 10 SDK + Node.js (for frontend, deferred).
- User with permissions: `StockTransactions.View`, `StockIssues.*`, `StockTakes.*`, `Items.*`, `GoodsReceiptNotes.Confirm`.

## Validation Scenarios

### 1. Receive goods (GRN confirm)
1. Create a draft GRN with accepted quantities for a stock-managed item.
2. Confirm the GRN.
3. Verify: `StockTransactions` (Receipt) created per line; `Item.AverageCost` updated; `AvailableQuantity` increased.
4. Verify: a balanced journal entry exists (Dr Inventory / Cr Expense or AP).
5. Re-confirm the same GRN → no duplicate movement or entry.

### 2. Issue stock
1. Issue a quantity ≤ available in a warehouse.
2. Verify: `StockTransactions` (Issue) created; `AvailableQuantity` decreased; journal entry posted (Dr Expense / Cr Inventory).
3. Issue more than available → rejected with `Inventory.InsufficientStock`.

### 3. Stock take & adjustment
1. Create and start a stock take; complete with counts.
2. Approve (provide revenue account from Group 4).
3. Verify: adjustment `StockTransactions` (Adjustment) created; journal entries posted (surplus: Dr Inventory / Cr Revenue; shortage: Dr Expense / Cr Inventory).
4. Approve a stock take with a surplus item lacking AverageCost → rejected with `Inventory.MissingAverageCost`.

### 4. Opening stock
1. Record opening quantities per item/warehouse at different costs.
2. Verify: `AverageCost = Σ(qty×cost)/Σqty`.
3. Verify: opening value appears once in GL (via fiscal-year opening entry, not duplicated by StockTransactions).

### 5. Reversal
1. Reverse a posted movement.
2. Verify: original marked reversed; reversing journal entry posted; balances reflect reversal.

### 6. Concurrency
1. Trigger concurrent receipts for the same item.
2. Verify: no corrupted AverageCost; retries succeed; no duplicate GL entries.

## Expected Outcomes

- All movements balanced in base currency.
- Per-warehouse quantities match sum of non-reversed movements.
- No duplicate entries under re-delivery or concurrency.