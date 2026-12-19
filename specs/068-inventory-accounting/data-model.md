# Data Model: Inventory Completion & Accounting Integration

## Entities (existing, modified)

### Item (existing)
- `Id`, `Code`, `Name`, `NameEn`, `Description`
- `CategoryId` (FK → ItemCategory), `UnitId` (FK → Unit)
- `SupplierId?`, `Barcode`, `ItemType`
- `OpeningStock` (decimal?, deprecated usage — set to 0 going forward)
- `AvailableQuantity` (decimal?, derived — not independently maintained)
- `ReservedQuantity` (decimal?)
- `AverageCost` (decimal?, WMA; required when opening qty > 0)
- `MinimumStock`, `MaximumStock`, `ReorderLevel`, `ReorderQuantity`, `LeadTimeDays`
- `IsActive`, `IsStockManaged`, `RowVersion`

### ItemCategory (existing, modified)
- `Id`, `Code`, `Name`, `NameEn`, `Description`
- `ParentItemCategoryId?` (self-FK, Restrict)
- `Level`, `Breadcrumb`
- `ExpenseAccountId?` (FK → Account, Restrict, indexed) — **NEW FK/Navigation**
- `InventoryAccountId?` (FK → Account, Restrict, indexed) — **NEW FK/Navigation**
- `TaxAccountId?` (nullable, no FK mandated)
- `TaxClass`, `IsActive`, `RowVersion`

### StockTransaction (existing, no new columns)
- `Id`, `TransactionNumber` (unique, STX sequence)
- `TransactionType` (string: "Receipt", "Issue", "Adjustment", "Opening")
- `TransactionDate`, `ReferenceType?`, `ReferenceId?`, `ReferenceNumber?`
- `WarehouseId` (FK → Warehouse), `LocationId` (FK → Location), `BinId?`, `ItemId` (FK → Item), `LotId?`, `UnitId` (FK → Unit)
- `ConversionFactor?` (decimal, stored at movement time)
- `Quantity` (decimal), `AssetUnitsConsumedBase`
- `UnitCost?`, `TotalCost?`, `QuantityBefore?`, `QuantityAfter?`
- `Notes?`, `IsReversed`, `ReversalOfId?`, `ReversalReason?`, `ReversalDate?`
- `RowVersion`, audit columns

### StockTake (existing, status handling added)
- `Id`, `StockTakeNumber` (unique), `StockTakeDate`, `WarehouseId`, `LocationId?`
- `StockTakeType`, `Status` (Draft/InProgress/Completed/Approved)
- `StartedAt`, `CompletedAt`, `CountedById?`, `ReviewedById?`, `Notes?`
- `RowVersion`, audit columns

### StockTakeDetail (existing)
- `Id`, `StockTakeId` (FK), `ItemId`, `UnitId`, `ConversionFactor?`
- `SystemQuantity`, `CountedQuantity`, `QuantityDifference`, `UnitCost?`, `DifferenceAmount?`
- `LotId?`, `BinId?`, `Notes?`, `RowVersion`

## Entities (new)

### StockIssue (new — header only)
- `Id` (int PK)
- `IssueNumber` (nvarchar(50), unique) — SI sequence
- `IssueDate` (datetime)
- `WarehouseId` (FK → Warehouse, Restrict)
- `LocationId?` (FK → Location, Restrict)
- `Notes?` (nvarchar)
- `RowVersion` (rowversion)
- audit columns (`Created`, `CreatedBy`, `LastModified`, `LastModifiedBy`)

**Lines**: rows in `StockTransactions` with `TransactionType="Issue"`, `ReferenceType="StockIssue"`, `ReferenceId=StockIssue.Id`.

## Relationships

- `ItemCategory` 1→N `Item`
- `Item` 1→N `StockTransaction`
- `Warehouse` 1→N `StockTransaction`
- `StockIssue` 1→N `StockTransaction` (via ReferenceType/ReferenceId)
- `StockTake` 1→N `StockTakeDetail`
- `ItemCategory` N→1 `Account` (ExpenseAccountId, InventoryAccountId) — NEW
- `JournalEntry` ↔ source document via (SourceType, SourceId, SourceAttempt, SourceOperation) — existing

## State Transitions

### StockTake Status
- Draft → InProgress (Start)
- InProgress → Completed (Complete; computes differences)
- Completed → Approved (Approve; creates adjustment movements + GL entries; blocks if surplus item lacks AverageCost)

### StockIssue
- Created (draft) → Posted (creates StockTransactions + GL entry)
- Posted → Reversed (creates reversing GL entry + marks movements reversed)

## Validation Rules

- Issue quantity ≤ available in warehouse (base units).
- Stock take approval blocked if surplus item has null AverageCost.
- Accrual reclassification capped at remaining accrual balance.
- Draft accrual cannot be posted if GRN confirmed.
- AverageCost required when opening qty > 0.
- ConversionFactor null → 1.
- Reversed movements excluded from balances.