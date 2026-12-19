# Tasks: Inventory Completion & Accounting Integration

**Input**: Design documents from `/specs/068-inventory-accounting/`
**Prerequisites**: plan.md (required), spec.md (required), research.md, data-model.md, contracts/, quickstart.md

**Tests**: Included (financial feature — functional tests required by constitution XI).

**Organization**: Tasks grouped by user story (US1–US6) to enable independent implementation and testing.

## Path Conventions

- Domain: `src/Domain/Inventory/Entities/`
- Application: `src/Application/Inventory/`, `src/Application/Accounting/Integration/Inventory/`
- Infrastructure: `src/Infrastructure/Data/Configurations/Inventory/`, `src/Infrastructure/Data/Migrations/`, `src/Infrastructure/Data/Seeds/`
- Web: `src/Web/Endpoints/Inventory/`
- Tests (Functional): `tests/Application.FunctionalTests/Inventory/`
- Tests (Unit): `tests/Application.UnitTests/Inventory/`

---

## Phase 1: Setup (Shared Infrastructure)

**Purpose**: Project initialization and basic structure

- [ ] T001 Create `StockIssue` entity in `src/Domain/Inventory/Entities/StockIssue.cs` (header only: Id, IssueNumber, IssueDate, WarehouseId, LocationId?, Notes, RowVersion, audit columns)
- [ ] T002 [P] Create `StockIssueConfiguration` in `src/Infrastructure/Data/Configurations/Inventory/StockIssueConfiguration.cs` (table `StockIssues`, unique IssueNumber, FKs Restrict, indexes)
- [ ] T003 [P] Add `StockIssue` DbSet to `IApplicationDbContext` and `ApplicationDbContext`
- [ ] T004 [P] Add document sequence seed for `StockIssue` (prefix "SI") in `src/Infrastructure/Data/Seeds/DocumentSequenceSeedData.cs`
- [ ] T005 [P] Add permission codes for StockIssues and StockTake workflow in `src/Application/Common/Security/PermissionCodes.cs` (`StockIssues.View/Create/Post/Reverse`, `StockTakes.Start/Complete/Approve`)
- [ ] T006 [P] Register permissions in `src/Infrastructure/Data/Seeds/RolePermissionSeedData.cs`
- [ ] T007 Add `StockIssues` endpoint group in `src/Web/Endpoints/Inventory/StockIssues.cs` (CRUD + post + reverse, with `.RequireAuthorization`)
- [ ] T008 [P] Add `StockTakes` workflow endpoints in `src/Web/Endpoints/Inventory/StockTakes.cs` (start/complete/approve)

**Checkpoint**: Foundation scaffolding ready.

---

## Phase 2: Foundational (Blocking Prerequisites)

**Purpose**: Core infrastructure that MUST be complete before ANY user story can be implemented

**⚠️ CRITICAL**: No user story work can begin until this phase is complete

- [ ] T009 Upgrade `ItemCategoryConfiguration` in `src/Infrastructure/Data/Configurations/Inventory/ItemCategoryConfiguration.cs`: add `HasOne(Account)` FK + index for `ExpenseAccountId` and `InventoryAccountId` (Restrict)
- [ ] T010 [P] Add Navigation properties `ExpenseAccount?` and `InventoryAccount?` to `ItemCategory` in `src/Domain/Inventory/Entities/ItemCategory.cs`
- [ ] T011 [P] Add account validation (IsPostable, IsActive) to Create/Update ItemCategory commands in `src/Application/Inventory/ItemCategories/Commands/`
- [ ] T012 Create domain event `StockMovementPostingRequested` in `src/Domain/Events/Inventory/StockMovementPostingRequested.cs`
- [ ] T013 Create integration handler `StockMovementPostingRequestedHandler` in `src/Application/Accounting/Integration/Inventory/StockMovementPostingRequestedHandler.cs` (outbox, calls `CreateSystemJournalEntryCommand`, idempotent via source tuple)
- [ ] T014 [P] Create unit conversion helper using `StockTransaction.ConversionFactor` (null → 1) in `src/Application/Inventory/Common/`
- [ ] T015 [P] Add `StockIssue` query handlers (`GetStockIssueById`, `GetStockIssues`) in `src/Application/Inventory/StockIssues/Queries/`
- [ ] T016 Create EF migration for `StockIssues` table + `ItemCategory` FK changes (local dev only)
- [ ] T017 [P] Add integration test base fixture for inventory in `tests/Application.FunctionalTests/Inventory/InventoryTestFixture.cs`

**Checkpoint**: Foundation ready — user story implementation can now begin.

---

## Phase 3: User Story 1 — Receive Goods into Inventory with Automatic Accounting (Priority: P1) 🎯 MVP

**Goal**: Confirming a GRN records stock movements, updates WMA and available quantity, and posts a balanced journal entry (idempotent).

**Independent Test**: Confirm a GRN with accepted quantities; verify StockTransaction (Receipt), AverageCost, AvailableQuantity, and balanced GL entry. Re-confirm → no duplicates.

### Tests for User Story 1

- [ ] T018 [P] [US1] Functional test: GRN confirm creates Receipt StockTransaction + balanced GL entry in `tests/Application.FunctionalTests/Inventory/ReceiveGoodsTests.cs`
- [ ] T019 [P] [US1] Functional test: idempotency — re-confirm GRN creates no duplicate in `tests/Application.FunctionalTests/Inventory/ReceiveGoodsIdempotencyTests.cs`
- [ ] T020 [P] [US1] Unit test: WMA calculation on receipt in `tests/Application.UnitTests/Inventory/WeightedAverageCostTests.cs`

### Implementation for User Story 1

- [ ] T021 [US1] Modify `ConfirmGRNCommandHandler` in `src/Application/Procurement/Commands/GoodsReceiptNotes/ConfirmGRN/ConfirmGRNCommandHandler.cs` to raise `StockMovementPostingRequested` event (after StockTransaction creation, within transaction)
- [ ] T022 [US1] Implement WMA update logic (AverageCost recalculation on receipt) in `src/Application/Inventory/Items/Services/WeightedAverageCostService.cs` (or inline in handler)
- [ ] T023 [US1] Update `GetItemsQuery` in `src/Application/Inventory/Items/Queries/GetItems/GetItemsQuery.cs` to derive AvailableQuantity as net of signed movements (inbound − outbound) minus ReservedQuantity
- [ ] T024 [US1] Update `GetItemByIdQuery` in `src/Application/Inventory/Items/Queries/GetItemById/GetItemByIdQuery.cs` similarly
- [ ] T025 [US1] Add RowVersion concurrency handling for AverageCost update (retry on conflict)
- [ ] T026 [US1] Implement accrual status check (Posted vs Draft) and reclassify vs record-liability logic in `StockMovementPostingRequestedHandler`
- [ ] T027 [US1] Implement Draft accrual posting block (error `Inventory.AccrualAlreadyConsumed`) when GRN confirmed
- [ ] T028 [US1] Cap reclassification at remaining accrual balance (error `Inventory.OverReceipt` if exceeded)
- [ ] T029 [US1] Ensure atomicity: wrap StockTransaction + AverageCost + GL posting in single DB transaction

**Checkpoint**: User Story 1 fully functional and testable independently.

---

## Phase 4: User Story 2 — Issue Stock to Departments (Priority: P1)

**Goal**: Issue stock with availability guard, WMA cost, and automatic GL posting (idempotent).

**Independent Test**: Issue ≤ available → stock decreases, GL posted. Issue > available → rejected.

### Tests for User Story 2

- [ ] T030 [P] [US2] Functional test: issue stock creates Issue StockTransaction + GL entry in `tests/Application.FunctionalTests/Inventory/IssueStockTests.cs`
- [ ] T031 [P] [US2] Functional test: over-issue rejected with `Inventory.InsufficientStock` in `tests/Application.FunctionalTests/Inventory/IssueGuardTests.cs`
- [ ] T032 [P] [US2] Functional test: idempotency — re-post issue creates no duplicate in `tests/Application.FunctionalTests/Inventory/IssueIdempotencyTests.cs`

### Implementation for User Story 2

- [ ] T033 [US2] Create `CreateStockIssueCommand` + handler in `src/Application/Inventory/StockIssues/Commands/CreateStockIssue/`
- [ ] T034 [US2] Create `PostStockIssueCommand` + handler in `src/Application/Inventory/StockIssues/Commands/PostStockIssue/` (creates StockTransactions + raises posting event)
- [ ] T035 [US2] Implement availability guard (issueQty ≤ warehouse available, base units) in `PostStockIssueCommandHandler`
- [ ] T036 [US2] Implement WMA cost for issue (value_out = qty × currentAvg; AverageCost unchanged)
- [ ] T037 [US2] Create `ReverseStockIssueCommand` + handler in `src/Application/Inventory/StockIssues/Commands/ReverseStockIssue/` (reversing GL entry + mark reversed)
- [ ] T038 [US2] Raise `StockMovementPostingRequested` event on post (SourceType="StockIssue")
- [ ] T039 [US2] Ensure atomicity: wrap StockTransactions + GL posting in single DB transaction

**Checkpoint**: User Stories 1 and 2 both work independently.

---

## Phase 5: User Story 3 — Continuous Inventory Balance & Cost (Priority: P1)

**Goal**: View per-warehouse balances and global WMA derived from movements.

**Independent Test**: After receipts/issues, per-warehouse and global values match movement sum.

### Tests for User Story 3

- [ ] T040 [P] [US3] Unit test: AvailableQuantity derivation (signed, minus reserved) in `tests/Application.UnitTests/Inventory/AvailableQuantityTests.cs`
- [ ] T041 [P] [US3] Unit test: per-warehouse quantity derivation in `tests/Application.UnitTests/Inventory/PerWarehouseQuantityTests.cs`

### Implementation for User Story 3

- [ ] T042 [US3] Ensure `GetItemsQuery` and `GetItemByIdQuery` derive AvailableQuantity from movements (done in US1; verify here)
- [ ] T043 [US3] Add per-warehouse balance query (group StockTransactions by WarehouseId) in `src/Application/Inventory/Items/Queries/` or `StockTransactions/Queries/`
- [ ] T044 [US3] Verify ConversionFactor usage (null → 1) in all balance derivations

**Checkpoint**: All P1 stories functional.

---

## Phase 6: User Story 4 — Stock Take & Adjustment (Priority: P2)

**Goal**: Complete stock take workflow (Start/Complete/Approve) with automatic adjustment GL posting.

**Independent Test**: Complete count with surplus/shortage; approve; verify adjustments + GL entries. Approval blocked if surplus item lacks AverageCost.

### Tests for User Story 4

- [ ] T045 [P] [US4] Functional test: stock take approve creates adjustment movements + GL entries in `tests/Application.FunctionalTests/Inventory/StockTakeApprovalTests.cs`
- [ ] T046 [P] [US4] Functional test: approve blocked if surplus item lacks AverageCost in `tests/Application.FunctionalTests/Inventory/StockTakeBlockTests.cs`

### Implementation for User Story 4

- [ ] T047 [US4] Create `StartStockTakeCommand` + handler in `src/Application/Inventory/StockTakes/Commands/StartStockTake/`
- [ ] T048 [US4] Create `CompleteStockTakeCommand` + handler in `src/Application/Inventory/StockTakes/Commands/CompleteStockTake/` (compute differences)
- [ ] T049 [US4] Create `ApproveStockTakeCommand` + handler in `src/Application/Inventory/StockTakes/Commands/ApproveStockTake/` (create adjustments + GL entries; block if no AverageCost for surplus)
- [ ] T050 [US4] Implement adjustment logic: surplus → Dr Inventory / Cr Revenue (Group 4, selected by accountant); shortage → Dr Expense / Cr Inventory
- [ ] T051 [US4] Raise `StockMovementPostingRequested` event on approve (SourceType="StockTake")
- [ ] T052 [US4] Ensure atomicity: wrap adjustments + GL posting in single DB transaction

**Checkpoint**: User Story 4 functional.

---

## Phase 7: User Story 5 — Opening Stock Valuation (Priority: P2)

**Goal**: Record opening stock per item/warehouse; compute WMA; no duplicate GL posting.

**Independent Test**: Record opening at different costs across warehouses; verify AverageCost = Σ(qty×cost)/Σqty; verify no duplicate GL.

### Tests for User Story 5

- [ ] T053 [P] [US5] Unit test: opening AverageCost computation in `tests/Application.UnitTests/Inventory/OpeningAverageCostTests.cs`
- [ ] T054 [P] [US5] Functional test: opening stock creates Opening StockTransactions; no duplicate GL in `tests/Application.FunctionalTests/Inventory/OpeningStockTests.cs`

### Implementation for User Story 5

- [ ] T055 [US5] Create `RecordOpeningStockCommand` + handler in `src/Application/Inventory/Items/Commands/RecordOpeningStock/` (creates Opening StockTransactions per warehouse; computes AverageCost)
- [ ] T056 [US5] Set `Item.OpeningStock` usage to 0 (deprecated) — update item creation to use opening stock command instead
- [ ] T057 [US5] Ensure opening value flows through `CreateNextYearOpeningCommand` (no duplicate from StockTransactions)
- [ ] T058 [US5] (Optional) Mid-year new item: post one-time entry (Dr Inventory / Cr Opening Balance Equity) via `CreateSystemJournalEntryCommand` + create Opening StockTransaction

**Checkpoint**: User Story 5 functional.

---

## Phase 8: User Story 6 — Reversal of Posted Movements (Priority: P3)

**Goal**: Reverse posted movements with reversing GL entry and marked movement (no deletion).

**Independent Test**: Reverse a posted movement; verify marked reversed, reversing entry posted, balances reflect.

### Tests for User Story 6

- [ ] T059 [P] [US6] Functional test: reverse receipt creates reversing GL entry in `tests/Application.FunctionalTests/Inventory/ReversalTests.cs`

### Implementation for User Story 6

- [ ] T060 [US6] Create `ReverseStockTransactionCommand` + handler in `src/Application/Inventory/StockTransactions/Commands/ReverseStockTransaction/` (reuse `ReverseJournalEntryCommand`; mark movement reversed)
- [ ] T061 [US6] Ensure reversed movements excluded from balance calculations (filter `!IsReversed`)
- [ ] T062 [US6] Add reverse endpoint to `StockTransactions` endpoint group in `src/Web/Endpoints/Inventory/StockTransactions.cs`

**Checkpoint**: All user stories functional.

---

## Phase 9: Polish & Cross-Cutting Concerns

**Purpose**: Improvements affecting multiple stories

- [ ] T063 [P] Update frontend StockTransactions list filter to include Issue and Adjustment types in `src/Web/ClientApp/src/features/inventory/stock-transactions/pages/StockTransactionsListPage.tsx`
- [ ] T064 [P] Add frontend StockIssues page (list/create/post) in `src/Web/ClientApp/src/features/inventory/stock-issues/`
- [ ] T065 [P] Add frontend StockTakes workflow UI in `src/Web/ClientApp/src/features/inventory/stock-takes/`
- [ ] T066 Run OpenAPI codegen chain: `dotnet build src/Web/Web.csproj -p:OpenApiGenerateDocumentsOnBuild=true` then `npm run generate-api`
- [ ] T067 [P] Update `docs/database-schema.md` or `docs/database-tables-and-columns.md` for StockIssues table
- [ ] T068 Run full test suite: `dotnet test` (unit + functional)
- [ ] T069 Run frontend lint: `npm run lint` (in `src/Web/ClientApp`)
- [ ] T070 Verify no leftover TODO/debug output; `git status` clean except intended files

---

## Dependencies & Execution Order

### Phase Dependencies

- **Setup (Phase 1)**: No dependencies.
- **Foundational (Phase 2)**: Depends on Setup. **BLOCKS all user stories.**
- **User Stories (Phase 3–8)**: All depend on Foundational. Can proceed in parallel or sequential by priority.
- **Polish (Phase 9)**: Depends on all desired user stories.

### User Story Dependencies

- **US1 (P1)**: After Foundational. No dependency on other stories. **MVP**.
- **US2 (P1)**: After Foundational. Independent of US1 (but shares StockTransaction).
- **US3 (P1)**: After Foundational. Depends on US1/US2 movements existing.
- **US4 (P2)**: After Foundational. Independent.
- **US5 (P2)**: After Foundational. Independent.
- **US6 (P3)**: After Foundational. Depends on posted movements (US1/US2/US4).

### Within Each User Story

- Tests (if included) MUST be written and FAIL before implementation.
- Models/entities before services.
- Services before endpoints.
- Core implementation before integration.
- Story complete before moving to next priority.

### Parallel Opportunities

- All Setup tasks marked [P] can run in parallel.
- All Foundational tasks marked [P] can run in parallel.
- Once Foundational completes, US1/US2/US4/US5 can start in parallel.
- US3 and US6 depend on movements existing (run after US1/US2/US4).
- All tests for a story marked [P] can run in parallel.
- Models within a story marked [P] can run in parallel.

---

## Parallel Example: User Story 1

```bash
# Launch all tests for US1 together:
Task: "Functional test GRN confirm in tests/Application.FunctionalTests/Inventory/ReceiveGoodsTests.cs"
Task: "Functional test idempotency in tests/Application.FunctionalTests/Inventory/ReceiveGoodsIdempotencyTests.cs"
Task: "Unit test WMA in tests/Application.UnitTests/Inventory/WeightedAverageCostTests.cs"

# Launch all models for US1 together:
Task: "WMA service in src/Application/Inventory/Items/Services/WeightedAverageCostService.cs"
```

---

## Implementation Strategy

### MVP First (User Story 1 Only)

1. Complete Phase 1: Setup
2. Complete Phase 2: Foundational (CRITICAL)
3. Complete Phase 3: User Story 1
4. **STOP and VALIDATE**: Test US1 independently
5. Deploy/demo if ready

### Incremental Delivery

1. Setup + Foundational → Foundation ready
2. US1 → Test independently → Deploy/Demo (MVP)
3. US2 → Test independently → Deploy/Demo
4. US3 → Test independently → Deploy/Demo
5. US4 → Test independently → Deploy/Demo
6. US5 → Test independently → Deploy/Demo
7. US6 → Test independently → Deploy/Demo
8. Polish → Final validation

### Parallel Team Strategy

With multiple developers:
1. Team completes Setup + Foundational together
2. Once Foundational is done:
   - Developer A: US1
   - Developer B: US2
   - Developer C: US4
   - Developer D: US5
3. US3 and US6 follow after movements exist

---

## Notes

- [P] tasks = different files, no dependencies
- [Story] label maps task to specific user story for traceability
- Each user story should be independently completable and testable
- Verify tests fail before implementing (TDD per constitution XI)
- Commit after each task or logical group
- Stop at any checkpoint to validate story independently
- Avoid: vague tasks, same file conflicts, cross-story dependencies that break independence