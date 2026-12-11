# Database schema — وحدة الأصول (23 جدولًا)

**Branch**: `065-asset-operations-redesign` | **Spec**: [065-asset-operations-redesign](../specs/065-asset-operations-redesign/spec.md) | **DEP**: [DEP-034](decision-records/DEP-034-asset-operations-redesign.md)

This document is the map of the Assets-module schema after the redesign. The
authoritative, column-level definition is
[`specs/065-asset-operations-redesign/data-model.md`](../specs/065-asset-operations-redesign/data-model.md);
every table below is implemented by an EF configuration under
`src/Infrastructure/Data/Configurations/Assets/` and this file records where each
table lives and why.

---

## 1. Conventions applied to every table

| Aspect | Rule |
| --- | --- |
| Schema | All tables `dbo` (no schema), mapped with `builder.ToTable("Name")` |
| Primary key | `Id int` identity everywhere, **including the 8 line tables and `AssetOperationJournalEntries`** (DEP-034: `BaseLongEntity` was not used; `long` appears only as a reference) |
| Header/line keys | Each operation-type header shares the operation's key: `AssetOperationId int` is its own PK and FK to `AssetOperations` |
| Long references | Only `JournalEntryLineId` / `JournalEntryLineIdTo` are `long` (`JournalEntryLine.Id` is `long`) |
| Concurrency | `RowVersion` `rowversion` token on every table |
| Foreign keys | `OnDelete(DeleteBehavior.Restrict)` — no cascading deletes anywhere in the module |
| Money | `decimal(23,2)`; exchange rates `decimal(23,10)`; rates `decimal(18,10)`; percentages `decimal(5,2)` |
| Enums | stored as `int` via `HasConversion<int>()` |
| Audit columns | only on the tables that extend `BaseAuditableEntity` (reference tables + the operation header), never re-declared |

## 2. The 23 tables

### Reference data (5)

| Table | Purpose |
| --- | --- |
| `Assets` | The asset card: identity, group, custody (location/employee/department), status and condition, per-asset life overrides. **No financial balances** (FR-005) — carrying value is never stored on the card. |
| `AssetGroups` | Classification, five account wirings (asset, accumulated depreciation, depreciation expense, disposal, accumulated impairment), depreciation defaults, `IsDepreciable`. |
| `AssetAttributeDefinitions` | Reusable attribute definitions (typed: text/int/decimal/date/boolean). |
| `AssetGroupAttributes` | Group ↔ attribute binding, composite key `(AssetGroupId, AssetAttributeDefinitionId)`, no surrogate `Id`. |
| `AssetAttributeValues` | Typed attribute values on one asset's card. |

### The operation spine (1)

| Table | Purpose |
| --- | --- |
| `AssetOperations` | Every asset document — receipt, registration, transfer, disposal, revaluation, impairment, depreciation, count — one header, number sequence, status, reversal pointer (`ReversalOfOperationId`), audit. Document producers add their type-specific header beside it. |

### Per-operation-type tables (14 = 7 headers + 7 lines)

| Table | Purpose |
| --- | --- |
| `AssetReceipts` / `AssetReceiptLines` | Receiving goods as assets: total quantity, acceptance ceiling; every line carries exactly one internal source (stock transaction `long JournalEntryLineId`-like `long SourceStockTransactionId`-styling: stock `long`, purchase order `int`) and inspection outcome (accepted/rejected/pending). |
| `AssetRegistrations` / `AssetRegistrationLines` | The accounting recognition of an asset: source (receipt/opening balance/count/direct), accounting mode (create entry / link existing entry), cost path or valuation path (`MeasurementAmount` = «مبلغ التقييم», DEP-041), frozen rate, `RecognizedCost` base. |
| `AssetTransfers` / `AssetTransferLines` | Custody movement only: pre/post location, employee and department values; no money columns at all (FR-055). |
| `AssetDisposals` / `AssetDisposalLines` | Retirement by sale or write-off: frozen snapshot (gross, accumulators, book value), proceeds in base currency, gain/loss. |
| `AssetRevaluations` / `AssetRevaluationLines` | Upward revaluation of depreciable assets; positive surplus only; frozen before/after values. |
| `AssetImpairments` / `AssetImpairmentLines` | Downward impairment; frozen before/after book values. |
| `AssetDepreciationRuns` / `AssetDepreciationLines` | Batch depreciation per period; per-asset monthly amounts and accumulators. |

### Observations (2)

| Table | Purpose |
| --- | --- |
| `AssetCounts` | Count headers: scope label frozen at start, snapshot time, review fields (`ReviewedById/At`), completion time. A count's status belongs to its `AssetOperation`; the review is documented while `Approved`. |
| `AssetCountLines` | One observation per line: item identity (registered/unregistered), physical observation fields vs. the frozen system snapshot (`SystemLocationId/EmployeeId/DepartmentId/Condition`), `FoundState`, `IsMatch`, discrepancy notes. |

### Ledger linking (1)

| Table | Purpose |
| --- | --- |
| `AssetOperationJournalEntries` | Every entry an operation produced, or shared entry line an operation draws on. `LinkPurpose` (`ProducedEntry`/`Allocation`) + the four allocation fields (`JournalEntryLineId`, `AssetRegistrationLineId`, `AllocationRole`, `AllocatedBaseAmount`) + `JournalEntryType`. An `OR`-joined check constraint enforces produced-entry vs. all-four-fields shape. |

## 3. Legacy tables removed (11)

Deleted with this feature — their behaviour moved as the mapping below. Actual
names: `AssetRegistrationLines` absorbed recognition; `AssetTransferLines`
absorbed custody rows; depreciation discovers its cost from recognition lines
plus accumulator movements rather than stored balance columns.

| Removed table | Successor |
| --- | --- |
| `AssetTransactions` | `AssetOperations` + per-type operations, and the audit trail is the rendered card, not a second ledger |
| `AssetRecognitionDetails` | `AssetRegistrations` + `AssetRegistrationLines` (shared operation PK) |
| `AssetTransferDetails` | `AssetTransfers` + `AssetTransferLines` |
| `AssetDisposalDetails` | `AssetDisposals` + `AssetDisposalLines` |
| `AssetRevaluationDetails` | `AssetRevaluations` + `AssetRevaluationLines` |
| `AssetImpairmentDetails` | `AssetImpairments` + `AssetImpairmentLines` |
| `DepreciationScheduleLines` | per-period `AssetDepreciationLines` produced with the run |
| `AssetPhysicalCounts` | `AssetCounts` |
| `AssetPhysicalCountDetails` | `AssetCountLines` |
| `AssetOpeningBalanceBatches` | `AssetRegistrations` with `SourceType = OpeningBalance` |
| `AssetOpeningBalanceDetails` | `AssetRegistrationLines` under those registrations |

Beyond the Assets module, the redesign depends — without altering — on the
following existing tables: `Accounts` and `JournalEntry`/`JournalEntryLine`
(ledger and `PostingSnapshot` seats), `FiscalYear` / `FiscalPeriod`
(period locks), `DocumentSequences` (document numbers), `Locations`,
`Employees`, `OrganizationalUnits` (custody), `Parties` (source parties), and
`Items`/`StockTransactions`/`PurchaseOrderDetails` (receipt sources).

## 4. Key invariants this schema serves

1. **The card never stores money** (FR-005): `Assets` has no balance, cost or
   accumulator columns; valuation is the projection built on the line tables.
2. **One recognition per asset** (FR-040): registrations' uniqueness combined
   with `AssetOperations` status yields an effective-recognition check at
   execution.
3. **One settlement claim per count line** (FR-039c): a filtered unique index
   over `AssetRegistrationLines.SourceCountLineId` (non-null) lets the first
   registration win and the claim re-read withdraw the losing transaction.
4. **One reversal per operation** (FR-022a): filtered unique index over
   reversible operations' `ReversalOfOperationId`.
5. **The ledger link row carries exactly one of two shapes** (FR-093/FR-050):
   the check constraint on `AssetOperationJournalEntries` admits either a
   `ProducedEntry` link with no allocation fields, or an `Allocation` link
   carrying all four fields.
6. **Rate freeze** (FR-047): `ExchangeRate`/`ExchangeRateDate` and the frozen
   `RecognizedCost` land on the registration line; the ledger's own
   `PostingSnapshot` freezes conversion facts at posting time.

## 5. Enum inventory

`AssetOperationType`, `AssetOperationStatus`, `AssetOperationAction`,
`AssetRegistrationSource`, `AccountingMode`, `AssetReceiptType`,
`AssetAcquisitionType`, `AssetInspectionStatus`, `AssetDisposalMethod`,
`AssetCountType`, `AssetCountFoundState`, `AssetCondition`,
`AssetDepreciationMethod`, `AssetJournalEntryType`,
`AssetJournalLinkPurpose`, `AssetAllocationRole`, `AssetAssetStatus`
(all in `src/Domain/Assets/Enums/`), plus the five shared DataTypes used by
attribute definitions.
