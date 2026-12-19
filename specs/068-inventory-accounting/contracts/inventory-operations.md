# Contracts: Inventory Operations

## Overview

This feature adds stock-issue and stock-take workflow endpoints plus automatic GL posting. All endpoints follow the existing permission-based authorization pattern and OpenAPI contract.

## New Endpoints

### StockIssues (under `/api/Inventory/StockIssues`)

- `POST /` — Create a stock issue (header). Permission: `StockIssues.Create`. Body: warehouseId, locationId?, issueDate, notes?.
- `POST /{id}/post` — Post the issue (creates StockTransactions + GL entry). Permission: `StockIssues.Post`. Body: lines (itemId, unitId, quantity, notes?).
- `POST /{id}/reverse` — Reverse a posted issue. Permission: `StockIssues.Reverse`. Body: reason.
- `GET /{id}` — Get issue by id. Permission: `StockIssues.View`.
- `GET /` — List issues (paged). Permission: `StockIssues.View`.

### StockTakes (workflow under `/api/Inventory/StockTakes`)

- `POST /{id}/start` — Start a stock take. Permission: `StockTakes.Start`.
- `POST /{id}/complete` — Complete (compute differences). Permission: `StockTakes.Complete`.
- `POST /{id}/approve` — Approve (creates adjustments + GL entries). Permission: `StockTakes.Approve`. Body: revenueAccountId (for surplus) — selected from Group 4 accounts.
- `GET /{id}` — Get stock take. Permission: `StockTakes.View`.

## GL Posting (automatic, event-driven)

Triggered by domain event `StockMovementPostingRequested` (outbox). Handler calls `CreateSystemJournalEntryCommand`.

Source tuple keys:
- Receipt: `("GoodsReceiptNote", grnId, 1, "Create")`
- Issue: `("StockIssue", issueId, 1, "Create")`
- StockTake: `("StockTake", stockTakeId, 1, "Create")`
- Reversal: SourceOperation = "Reverse", SourceAttempt = 2

## Permission Codes (new)

- `StockIssues.View`, `StockIssues.Create`, `StockIssues.Post`, `StockIssues.Reverse`
- `StockTakes.Start`, `StockTakes.Complete`, `StockTakes.Approve` (existing: `StockTakes.View`, `StockTakes.Create`)

## Error Codes (new)

- `Inventory.InsufficientStock` — issue exceeds available.
- `Inventory.MissingAverageCost` — stock take approval blocked (surplus item lacks cost).
- `Inventory.AccrualAlreadyConsumed` — Draft accrual cannot be posted (GRN confirmed).
- `Inventory.OverReceipt` — received value exceeds remaining accrual balance.