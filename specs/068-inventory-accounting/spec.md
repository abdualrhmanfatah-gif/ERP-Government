# Feature Specification: Inventory Completion & Accounting Integration

**Feature Branch**: `068-inventory-accounting`
**Created**: 2026-12-19
**Status**: Draft
**Input**: User description: "استكمال نظام المخزون وربطه بالنظام المحاسبي في النظام الحكومي الحالي — اعتماد تصميم v6 Final."

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Receive Goods into Inventory with Automatic Accounting (Priority: P1)

A procurement officer confirms a Goods Receipt Note (GRN) for accepted quantities. The system records the stock movement, updates the item's weighted-average cost and available quantity, and posts a balanced journal entry to the general ledger automatically.

**Why this priority**: Receiving purchased goods is the primary inbound flow; without it inventory and accounting are disconnected.

**Independent Test**: Confirm a GRN with accepted quantities; verify StockTransaction (Receipt) exists, item AverageCost updated, AvailableQuantity increased, and a balanced journal entry posted (idempotent on re-delivery).

**Acceptance Scenarios**:
1. **Given** a draft GRN with accepted quantities, **When** confirmed, **Then** one StockTransaction (Receipt) is created per accepted line, AvailableQuantity increases, AverageCost is recalculated, and a balanced journal entry is posted.
2. **Given** a confirmed GRN, **When** confirmation is re-triggered, **Then** no duplicate StockTransaction or journal entry is created.
3. **Given** a GRN for a non-stock-managed item, **When** confirmed, **Then** the system rejects it (must be received via direct acquisition).

---

### User Story 2 - Issue Stock to Departments (Priority: P1)

A warehouse keeper issues stock to a department. The system reduces the warehouse quantity, records the issue at the current weighted-average cost, and posts a journal entry (Dr Expense / Cr Inventory). The system prevents issuing more than available.

**Why this priority**: Outbound flow is essential for inventory to reflect actual consumption.

**Independent Test**: Issue a quantity ≤ available; verify StockTransaction (Issue), AvailableQuantity decreases, journal entry posted. Issue exceeding available is rejected.

**Acceptance Scenarios**:
1. **Given** sufficient stock in a warehouse, **When** an issue is posted, **Then** stock decreases by the issued quantity, cost is taken from current WMA, and a balanced journal entry is posted.
2. **Given** insufficient stock, **When** an issue is attempted, **Then** the system rejects it with an availability error.
3. **Given** an issue, **When** re-submitted, **Then** no duplicate movement or journal entry is created.

---

### User Story 3 - Continuous Inventory Balance & Cost (Priority: P1)

A user views item balances per warehouse and the system-derived weighted-average cost. Balances reflect all non-reversed movements (receipts, issues, adjustments, openings).

**Why this priority**: Accurate balances are the core value of the inventory module.

**Independent Test**: After receipts and issues, the per-warehouse balance and item AverageCost match expected values computed from movements.

**Acceptance Scenarios**:
1. **Given** movements for an item, **When** viewing balances, **Then** per-warehouse quantities and global AverageCost are correct (base units).
2. **Given** reserved quantities, **When** computing available quantity, **Then** reserved quantities are subtracted.

---

### User Story 4 - Stock Take & Adjustment (Priority: P2)

An inventory controller performs a physical count (StockTake). After review, the responsible manager approves the count. The system creates adjustment movements for differences and posts journal entries (surplus: Dr Inventory / Cr Revenue; shortage: Dr Expense / Cr Inventory). Approval is blocked if no AverageCost exists for a surplus item.

**Why this priority**: Physical verification and reconciliation is required for government accountability.

**Independent Test**: Complete a stock take with a surplus and a shortage; approve; verify adjustment StockTransactions and balanced journal entries. Approval with null AverageCost on a surplus item is rejected.

**Acceptance Scenarios**:
1. **Given** a completed count with differences, **When** approved, **Then** adjustment movements and journal entries are created automatically.
2. **Given** a surplus item with no AverageCost, **When** approval is attempted, **Then** the system rejects approval.
3. **Given** a count not yet approved, **When** viewed, **Then** no adjustment or GL entry exists.

---

### User Story 5 - Opening Stock Valuation (Priority: P2)

An administrator records opening quantities per item and warehouse with unit costs. The system uses these as the initial WMA basis and posts the opening value once (via the fiscal-year opening entry), without duplicating in the general ledger.

**Why this priority**: Opening balances must enter WMA correctly for subsequent cost calculations.

**Independent Test**: Record opening stock for an item across two warehouses at different costs; verify AverageCost = total value / total quantity; verify no duplicate GL posting.

**Acceptance Scenarios**:
1. **Given** opening quantities at different costs across warehouses, **When** recorded, **Then** AverageCost = Σ(qty×cost)/Σqty.
2. **Given** opening stock, **When** the fiscal-year opening entry is posted, **Then** the inventory value is included once (no duplicate from StockTransactions).

---

### User Story 6 - Reversal of Posted Movements (Priority: P3)

An authorized user reverses a posted inventory movement (receipt, issue, or adjustment). The system creates a reversing journal entry and marks the original movement as reversed. No deletion of posted records occurs.

**Why this priority**: Corrections must be auditable; deletion is prohibited.

**Independent Test**: Reverse a posted movement; verify the original is marked reversed, a reversing journal entry exists, and balances reflect the reversal.

**Acceptance Scenarios**:
1. **Given** a posted movement, **When** reversed, **Then** the original is marked reversed, a reversing journal entry is posted, and quantities/costs are adjusted.
2. **Given** a reversed movement, **When** viewed, **Then** it is excluded from balance calculations.

---

### Edge Cases

- What happens when a GRN is confirmed twice? → No duplicate StockTransaction or journal entry (idempotency).
- What happens when issuing more than available? → Rejected with availability error.
- What happens when approving a stock take with a surplus item lacking AverageCost? → Approval blocked.
- What happens when an accrual (Draft) exists and goods are received? → Accrual cannot be posted later (block).
- What happens when received value exceeds remaining accrual balance? → Capped at remaining balance; variance stays in expense.
- What happens when a movement's ConversionFactor is null? → Treated as 1.
- What happens when ReservedQuantity exceeds available? → AvailableQuantity reflects reservation; issue blocked if insufficient.
- What happens on concurrent receipt for the same item? → RowVersion conflict → retry; GL guarded by unique index.

---

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: System MUST manage items, categories, units, and warehouses (existing capability).
- **FR-002**: System MUST record stock receipts from confirmed Goods Receipt Notes, creating one StockTransaction (Receipt) per accepted line.
- **FR-003**: System MUST record stock issues via a StockIssue document (header only; lines are StockTransactions with TransactionType="Issue").
- **FR-004**: System MUST prevent issuing a quantity greater than the available balance in the target warehouse.
- **FR-005**: System MUST compute and maintain a weighted-average cost per item (whole organization), recalculated on each receipt.
- **FR-006**: System MUST derive available quantity per item as net of all non-reversed movements (signed by type) minus reserved quantities, in base units.
- **FR-007**: System MUST derive per-warehouse quantities from StockTransactions grouped by warehouse.
- **FR-008**: System MUST convert movement quantities to the item's base unit using the ConversionFactor stored at movement time.
- **FR-009**: System MUST post a balanced journal entry automatically upon receipt, issue, and approved stock take.
- **FR-010**: System MUST link journal entries to their source document via the existing source-tuple mechanism (SourceType, SourceId, SourceAttempt, SourceOperation).
- **FR-011**: System MUST prevent duplicate journal entries under concurrent execution (database-level unique constraint + application retry).
- **FR-012**: System MUST maintain AverageCost safely under concurrent receipts (optimistic concurrency via RowVersion).
- **FR-013**: System MUST complete stock takes (Start, Complete, Approve) using existing StockTakes/StockTakeDetails tables.
- **FR-014**: System MUST create adjustment StockTransactions and journal entries automatically upon stock take approval (surplus: Dr Inventory / Cr Revenue; shortage: Dr Expense / Cr Inventory).
- **FR-015**: System MUST block stock take approval for a surplus item lacking AverageCost.
- **FR-016**: System MUST record opening stock per item/warehouse as Opening StockTransactions (quantity tracking only, no duplicate GL posting).
- **FR-017**: System MUST compute opening AverageCost from total opening value / total opening quantity across warehouses.
- **FR-018**: System MUST post opening inventory value via the existing fiscal-year opening entry mechanism (no duplicate).
- **FR-019**: System MUST reverse posted movements via documented reversal (reversing journal entry + marked movement), never by deletion.
- **FR-020**: System MUST use InventoryAccountId and ExpenseAccountId from ItemCategory for GL posting.
- **FR-021**: System MUST allow the responsible accountant to select the revenue account for stock take surplus from existing accounts (Group 4).
- **FR-022**: System MUST block posting of a Draft accrual entry if goods have been received for that purchase order.
- **FR-023**: System MUST cap accrual reclassification at the remaining accrual balance (no exceed).
- **FR-024**: System MUST ensure atomicity: stock movement + AverageCost update + GL entry in one transaction (rollback on failure).
- **FR-025**: System MUST exclude reversed movements from balance calculations.

### Key Entities

- **Item**: product master; holds AverageCost (WMA), OpeningStock (deprecated usage), ReservedQuantity.
- **ItemCategory**: classification; holds InventoryAccountId and ExpenseAccountId (linked to Account).
- **StockTransaction**: movement record (Receipt, Issue, Adjustment, Opening); quantity, cost, warehouse, location, unit, conversion factor, reversal fields.
- **StockIssue**: document header for issues (lines are StockTransactions).
- **StockTake / StockTakeDetail**: physical count header and lines (existing).
- **Account**: chart of accounts entry (existing).
- **JournalEntry / JournalEntryLine**: general ledger entries (existing).

---

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: Every confirmed GRN produces a balanced journal entry (debit = credit) within the same transaction.
- **SC-002**: Re-delivering a GRN confirmation creates zero duplicate StockTransactions or journal entries.
- **SC-003**: Issuing more than available is rejected 100% of the time.
- **SC-004**: Per-warehouse and global balances match the sum of non-reversed movements (verified by reconciliation).
- **SC-005**: Weighted-average cost matches manual computation (total value / total quantity) for all items.
- **SC-006**: Stock take approval is blocked when a surplus item lacks AverageCost.
- **SC-007**: Opening inventory value appears exactly once in the general ledger (no duplicate from StockTransactions).
- **SC-008**: Concurrent receipts for the same item do not corrupt AverageCost (RowVersion conflict → retry succeeds).
- **SC-009**: Reversed movements are excluded from balances and a reversing journal entry exists.

---

## Assumptions

- The procurement cycle (PO → accrual entry → GRN) is already implemented; this feature integrates with it.
- Accrual entries are created as Draft and posted by the user.
- The chart of accounts (seed data) provides inventory, expense, and revenue accounts.
- ReservedQuantity is optional (may be 0/null); if unused, no effect on available quantity.
- Opening stock distribution across warehouses is provided by the administrator (per-warehouse quantities).
- Returns, transfers, and per-warehouse valuation are out of scope (deferred).
- Lot/Bin tracking columns exist but are not utilized (nullable, no logic).
- TaxAccountId on ItemCategory is optional and not used in GL posting.

---

## Out of Scope

- Purchase returns.
- Warehouse-to-warehouse transfers.
- Independent valuation per warehouse.
- Serial/batch/expiry tracking.
- Advanced warehouse management.
- Any additional functions not required by the government entity.