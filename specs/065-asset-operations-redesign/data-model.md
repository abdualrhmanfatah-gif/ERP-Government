# Phase 1 Data Model — وحدة الأصول (23 جدولًا)

**Branch**: `065-asset-operations-redesign` | **Date**: 2026-09-25 | **Spec**: [spec.md](spec.md) | **Research**: [research.md](research.md)

This document is the concrete form of the user's design: it fixes every column name, type, precision, nullability, default, key, index, and foreign-key behaviour that the specification deliberately deferred. It introduces no new tables beyond the 23 and no decisions beyond those recorded in `research.md`.

---

## 1. Conventions applied to every table

| Aspect | Rule | Evidence |
| --- | --- | --- |
| Table mapping | `builder.ToTable("Name")`, no schema (all tables `dbo`) | 109 existing configurations; snapshot `ApplicationDbContextModelSnapshot.cs:100` |
| Primary key | `Id int` identity, `builder.HasKey(e => e.Id)` — **every** table and line, including `AssetOperationJournalEntries` | `BaseEntity.cs:9`; 164 `Restrict` FKs; D18 |
| Header/line keys | Header PK is `int` FK to `AssetOperations.Id`; `builder.Ignore(e => e.Id); builder.HasKey(e => e.AssetOperationId);` | `AssetRecognitionDetailConfiguration.cs:14-15` (existing shared-PK pattern) |
| Line keys | All 8 line tables derive from `BaseEntity` → PK `int`. Concurrency is served by `RowVersion`, not by key width; `BaseLongEntity` is unused in this feature | D18; FR-018a |
| Long reference | Only `JournalEntryLineId` / `JournalEntryLineIdTo` are `long`, because `JournalEntryLine.Id` is `long` | `JournalEntry.cs`; D18 |
| Composite key table | `AssetGroupAttributes` uses a true composite key | design §3.4 |
| Concurrency token | `public byte[] RowVersion { get; set; } = [];` + `.IsRowVersion()` on **every** table | D5; `AssetConfiguration.cs:60-61` |
| Audit columns | Only where the design lists them (5 reference tables + operation header), inherited from `BaseAuditableEntity`; never re-declared | `BaseAuditableEntity.cs:5-11`; `AuditableEntityInterceptor.cs:61-65` |
| Foreign keys | Database action is `NO_ACTION` for every FK. Use EF `Restrict` for required links and `ClientNoAction` for optional historical links to prevent EF from nulling tracked FKs; no cascade or `SET NULL` | Principle VI; preserves both dependent rows and optional provenance links |
| String lengths | `HasMaxLength(n)`; `Code` 50, `Name` 200, notes 500/1000, document references 100 | design §3 |
| Money | `HasColumnType("decimal(23,2)")` | 114 existing declarations; D1 |
| Exchange rate | `HasColumnType("decimal(23,10)")` | design §2; D1 |
| Depreciation rate | `HasColumnType("decimal(18,10)")` | design §11.2 |
| Remaining life (months) | `HasColumnType("decimal(18,6)")` | design §11.2 |
| Production units | `HasColumnType("decimal(19,4)")` | design §11.2 |
| Percentage | `HasColumnType("decimal(5,2)")` | `AssetGroupConfiguration.cs:38` |
| Enums | `HasConversion<int>()` stored as `int` | `AssetGroupConfiguration.cs:16-19` region; `InitialEntryMode` pattern |
| Row audit on count lines | Count lines keep `RowVersion` (no audit columns) per design §12.2 | FR-089 |

**Reconciliation of the 23 tables against the current 17**

| Outcome | Count | Tables |
| --- | --- | --- |
| Kept unchanged | 5 | `Assets`, `AssetGroups`, `AssetAttributeDefinitions`, `AssetGroupAttributes`, `AssetAttributeValues` |
| Kept by name, reshaped | 1 | `AssetDepreciationRun` → `AssetDepreciationRuns` |
| Deleted | 11 | `AssetTransactions`, `AssetRecognitionDetails`, `AssetTransferDetails`, `AssetDisposalDetails`, `AssetRevaluationDetails`, `AssetImpairmentDetails`, `DepreciationScheduleLines`, `AssetPhysicalCounts`, `AssetPhysicalCountDetails`, `AssetOpeningBalanceBatches`, `AssetOpeningBalanceDetails` |
| Created | 17 | `AssetOperations`, 8 headers, 7 of 8 line tables, `AssetOperationJournalEntries` |
| **Total** | **23** | |

---

## 2. Reference data (5 tables)

### 2.1 `Assets` — the individual asset (no financial balances)

Base: `BaseAuditableEntity` (int Id + 4 audit columns) + `RowVersion`.

| Column | Type | Null | Notes |
| --- | --- | --- | --- |
| `Id` | `int` | no | PK identity |
| `Code` | `string(50)` | no | **unique** index |
| `Name` | `string(200)` | no | required |
| `Description` | `string(2000)` | yes | |
| `AssetGroupId` | `int` | no | FK → `AssetGroups`, Restrict, indexed |
| `ItemId` | `int` | yes | FK → `Items`, Restrict, indexed; inferred from the receipt source and frozen on the card (FR-031) |
| `AssetTag` | `string(100)` | yes | **unique filtered** where not null |
| `Barcode` | `string(100)` | yes | **unique filtered** where not null |
| `SerialNumber` | `string(100)` | yes | not globally unique; indexed non-unique |
| `LocationId` | `int` | yes | FK → `Locations`, Restrict, indexed |
| `EmployeeId` | `int` | yes | FK → `Employees`, Restrict, indexed |
| `DepartmentId` | `int` | yes | FK → `OrganizationalUnits`, Restrict, indexed |
| `Status` | `AssetAssetStatus` (int) | no | operational status; `HasConversion<int>()` |
| `Condition` | `AssetCondition` (int) | yes | technical condition |
| `AvailableForUseDate` | `DateOnly` | yes | actual readiness |
| `DepreciationStartDate` | `DateOnly` | yes | per approved policy |
| `UsefulLifeYears` | `int` | yes | overrides the group default |
| `Notes` | `string(2000)` | yes | |
| `RowVersion` | `byte[]` `rowversion` | no | `.IsRowVersion()` |

**Removed** (FR-005): `OriginalValue`, `AcquisitionCost`, `CurrencyId`, `ExchangeRateId`, `PurchaseDate`, `LastDepreciationDate`, the string `AcquisitionType`, `InitialEntryMode`, `ActivationDate`.

**Validation rules**: unique `Code`; `AssetTag`/`Barcode` unique when present; `UsefulLifeYears > 0` when present; a group with `IsDepreciable = false` must not carry a per-asset life (server rule).

**Indexes**: `Code` (unique), `AssetTag` (filtered unique), `Barcode` (filtered unique), `SerialNumber`, plus one index per FK and one on `Status`.

### 2.2 `AssetGroups` — classification, account wiring, depreciation defaults

Base: `BaseAuditableEntity` + `RowVersion`.

| Column | Type | Null | Notes |
| --- | --- | --- | --- |
| `Id` | `int` | no | PK |
| `Code` | `string(50)` | no | **unique** |
| `Name` | `string(200)` | no | required |
| `Description` | `string(2000)` | yes | |
| `ParentAssetGroupId` | `int` | yes | self FK, Restrict, indexed |
| `AssetCategory` | `string(50)` | no | e.g. مبانٍ، أثاث، أجهزة |
| `AssetAccountId` | `int` | yes | FK → `Accounts`, Restrict, indexed |
| `AccumulatedDepreciationAccountId` | `int` | yes | FK → `Accounts`, Restrict, indexed |
| `DepreciationExpenseAccountId` | `int` | yes | FK → `Accounts`, Restrict, indexed |
| `DisposalAccountId` | `int` | yes | FK → `Accounts`, Restrict, indexed |
| `AccumulatedImpairmentAccountId` | `int` | yes | FK → `Accounts`, Restrict, indexed |
| `DepreciationMethod` | `AssetDepreciationMethod` (int) | yes | default method |
| `DepreciationRate` | `decimal(18,10)` | yes | aligns with `AssetDepreciationLines.DepreciationRate` so a default and an applied value are directly comparable |
| `DefaultUsefulLifeYears` | `int` | yes | |
| `ResidualValuePercentage` | `decimal(5,2)` | yes | 0–100 |
| `IsDepreciable` | `bool` | no | required |
| `IsActive` | `bool` | no | required, default `true` |
| `RowVersion` | `byte[]` `rowversion` | no | |

**New**: `IsActive` (the entity has no activity flag today) and the typed `DepreciationMethod`. **Kept**: all five account FKs, the parent self-reference, the three depreciation defaults.

**Validation rules**: the five accounts are required *at the moment a group is used by an operation that needs them* (FR-007) — not at group creation; `ResidualValuePercentage` in [0,100]; `DepreciationRate` in [0,1] when the method is rate-based; changing a default must not alter completed operations (FR-007) — enforced because operation lines snapshot their own inputs.

### 2.3 `AssetAttributeDefinitions` — reusable attribute

Base: `BaseAuditableEntity` + `RowVersion`. **Unchanged** except that `AttributeDataType` stays the existing 5-member `AssetAttributeDataType` (D7).

`Id int` PK · `Code string(50)` **unique** · `Name string(200)` required · `Description string(2000)` · `AttributeDataType` (int) required · `Unit string(50)` · `SortOrder int` required · `IsActive bool` required default `true` · `RowVersion`.

### 2.4 `AssetGroupAttributes` — group ↔ attribute binding (composite key)

Base: `BaseEntity` (no audit columns, no `Id`).

| Column | Type | Null | Notes |
| --- | --- | --- | --- |
| `AssetGroupId` | `int` | no | PK/FK → `AssetGroups`, Restrict |
| `AssetAttributeDefinitionId` | `int` | no | PK/FK → `AssetAttributeDefinitions`, Restrict |
| `IsRequired` | `bool` | no | required |
| `SortOrder` | `int` | yes | ordering within the group |

`builder.HasKey(e => new { e.AssetGroupId, e.AssetAttributeDefinitionId });` — no surrogate id (design §3.4).

### 2.5 `AssetAttributeValues` — typed attribute values

Base: `BaseAuditableEntity` + `RowVersion`.

| Column | Type | Null | Notes |
| --- | --- | --- | --- |
| `Id` | `int` | no | PK |
| `AssetId` | `int` | no | FK → `Assets`, Restrict, indexed |
| `AssetAttributeDefinitionId` | `int` | no | FK → `AssetAttributeDefinitions`, Restrict |
| `TextValue` | `string(1000)` | yes | used when the data type is `Text` |
| `IntegerValue` | `int` | yes | when `Integer` |
| `DecimalValue` | `decimal(18,4)` | yes | when `Decimal` (matches the existing configuration) |
| `DateValue` | `DateOnly` | yes | when `Date` |
| `BooleanValue` | `bool` | yes | when `Boolean` |
| `RowVersion` | `byte[]` `rowversion` | no | |

**Constraint**: `unique (AssetId, AssetAttributeDefinitionId)`; exactly one typed column populated, matching the definition's data type; the definition must be bound to the asset's group (FR-009).

---

## 3. The central operation record (1 table)

### 3.1 `AssetOperations`

Base: `BaseAuditableEntity` + `RowVersion`.

| Column | Type | Null | Notes |
| --- | --- | --- | --- |
| `Id` | `int` | no | PK |
| `OperationNumber` | `string(50)` | no | **unique**; `ASOP-000001` style from `IDocumentSequenceService` (D4) |
| `OperationType` | `AssetOperationType` (int) | no | the eight types |
| `OperationDate` | `DateOnly` | no | effective date |
| `Status` | `AssetOperationStatus` (int) | no | lifecycle state |
| `FiscalPeriodId` | `int` | yes | FK → `FiscalPeriods`, Restrict, indexed; mandatory when a financial effect is fixed (FR-017); the year is derived from the period |
| `SourceOperationId` | `int` | yes | self FK, Restrict, indexed (e.g. the count that caused a settlement) |
| `ReversalOfOperationId` | `int` | yes | self FK, Restrict, unique filtered (one reversal per original) |
| `Reason` | `string(1000)` | yes | mandatory for correction, reversal, and cancellation (FR-014) |
| `Notes` | `string(2000)` | yes | the only place notes live — headers never repeat them (FR-051) |
| `ApprovedById` | `int` | yes | FK → `Users`, Restrict, indexed |
| `ApprovedAt` | `DateTimeOffset` | yes | |
| `ExecutedById` | `int` | yes | FK → `Users`, Restrict, indexed |
| `ExecutedAt` | `DateTimeOffset` | yes | |
| `RowVersion` | `byte[]` `rowversion` | no | |
| `Created`, `CreatedBy`, `LastModified`, `LastModifiedBy` | | | inherited audit columns |

**No `AssetId`** — assets exist only in lines (FR-016). **No `JournalEntryId`** — links live in `AssetOperationJournalEntries` (FR-091). **No posting-status column** — the processing indicator is derived from the outbox (FR-014b).

**No cancellation-guard column either.** The guard for `Approved → Cancelled` needs to know whether posting has begun, and this table deliberately does **not** record it: the answer is read from the outbox by the operation's compound key, and `ExecutedById`/`ExecutedAt` cover the part after execution (FR-013c). Storing a duplicate flag here would create a second source of truth that can disagree with the outbox — the same class of defect as a denormalised balance (D14).

**Validation rules**
- Exactly one specialised header of the matching type exists per operation (FR-015).
- `Status` follows `Draft → Submitted → Approved → Completed`, plus `Cancelled` and `Reversed`; the single permitted backward edge is `Submitted → Draft` via an authorised return-for-correction with a reason (FR-013, FR-013a).
- `Cancelled` is terminal: it has no outgoing transition, in particular not to `Completed` (FR-013d).
- `Approved → Cancelled` requires the cancel permission and a reason, **and** requires that no posting message exists for this operation and that `ExecutedById`/`ExecutedAt` are both null; otherwise the request is rejected with `Assets.OperationPostingInProgress` (FR-013c).
- `SourceOperationId` and `ReversalOfOperationId` may not equal `Id`, and no directed cycle may exist through either edge (FR-019).
- An operation that needs lines cannot be executed without them (FR-020).
- An operation with a financial effect stays `Approved` until the ledger effect is confirmed; only then may it become `Completed`, and only if it is not `Cancelled` at that moment — re-read under `RowVersion` inside the entry-writing transaction (FR-014a, FR-013d).
- The same asset may not appear twice in one operation's lines (FR-022).

**Indexes**: `OperationNumber` unique; `(Status, OperationDate)` for the operations list; `FiscalPeriodId`; `SourceOperationId`; `ReversalOfOperationId` (filtered unique); `ApprovedById`; `ExecutedById`.

---

## 4. Receipt (2 tables)

### 4.1 `AssetReceipts` — header, PK is the operation id

Base: `BaseEntity`.

`AssetOperationId int` PK/FK → `AssetOperations`, Restrict · `SourceType` (`InventoryIssue`|`DirectAcquisition`, int) required · `SourcePurchaseOrderId int?` FK → `PurchaseOrders`, Restrict, indexed · `SourcePartyId int?` FK → `Parties`, Restrict · `LocationId int` FK → `Locations`, Restrict, required · `ReceivedByEmployeeId int` FK → `Employees`, Restrict, required · `ReceivedAt DateTimeOffset?` required at execution · `HandoverReference string(100)?`.

**Validation**: `LocationId` and `ReceivedByEmployeeId` are mandatory (FR-024); `SourcePurchaseOrderId` is mandatory when `SourceType = DirectAcquisition`; a building (non-stock-managed item) must use `DirectAcquisition` (FR-035a).

### 4.2 `AssetReceiptLines` — one physical unit per line

Base: `BaseEntity` (`int` id, **no audit columns** per design §2) — the line carries a concurrency token (`RowVersion`) because it reserves a quantity; the header, not the line, is the auditable record.

| Column | Type | Null | Notes |
| --- | --- | --- | --- |
| `Id` | `int` | no | PK identity |
| `AssetOperationId` | `int` | no | FK → `AssetReceipts`, Restrict, **indexed** (line paging) |
| `LineNumber` | `int` | no | **unique (AssetOperationId, LineNumber)** |
| `SourceStockTransactionId` | `int` | yes | FK → `StockTransactions`, Restrict, indexed; only when `InventoryIssue` |
| `SourcePurchaseOrderDetailId` | `int` | yes | FK → `PurchaseOrderDetails`, Restrict, indexed; only when `DirectAcquisition` |
| `AssetId` | `int` | yes | FK → `Assets`, Restrict, indexed; set at execution for accepted lines |
| `Description` | `string(500)` | no | unit description, required |
| `SerialNumber` | `string(100)` | yes | |
| `Condition` | `AssetCondition` (int) | yes | recorded after inspection |
| `InspectionStatus` | `AssetInspectionStatus` (int) | no | `PendingInspection`/`Accepted`/`Rejected` |
| `RejectionReason` | `string(1000)` | yes | mandatory when rejected |
| `InspectedById` | `int` | yes | FK → `Users`, Restrict |
| `InspectedAt` | `DateTimeOffset` | yes | |
| `Notes` | `string(2000)` | yes | |
| `RowVersion` | `byte[]` `rowversion` | no | |

**No `Quantity` column** — one row is one unit (FR-025). The quantity is implicit: 1 unit of the source. FR-030's cap ("accepted must not exceed the available quantity") is therefore evaluated as *the number of accepted lines citing a source must not exceed the source's issuable quantity*, computed by counting existing accepted lines and comparing with the source quantity normalised through `ItemUnit.ConversionFactor` / `Unit.ConversionToBase`.

**Validation rules**
- Exactly one of the two source FKs is populated, never both and never neither (FR-026).
- An inventory source must be a valid, non-reversed, asset-directed stock transaction (FR-027).
- A direct source must be a purchase-order detail under the header's `SourcePurchaseOrderId` (FR-028).
- One source may feed many receipt lines (FR-029).
- An accepted line is bound to exactly one asset at execution; a rejected line produces no asset and no recognition (FR-032).
- The item is inferred from the source and frozen on the card (FR-031).

---

## 5. Registration (2 tables)

### 5.1 `AssetRegistrations` — header, PK is the operation id

Base: `BaseEntity`.

`AssetOperationId int` PK/FK · `SourceType` (`Receipt`|`OpeningBalance`|`Count`|`Direct`, int) required · `AccountingMode` (`CreateEntry`|`LinkExistingEntry`, int) required · `DocumentNumber string(100)?` · `CounterAccountId int?` FK → `Accounts`, Restrict, indexed.

**Validation**: `SourceType` must agree with the line's populated internal source FK (FR-039); `CounterAccountId` is required when `AccountingMode = CreateEntry`; a direct registration requires a supporting document reference (FR-049).

### 5.2 `AssetRegistrationLines` — the recognition

Base: `BaseEntity` (`int` id, **no audit columns** per design §2).

| Column | Type | Null | Notes |
| --- | --- | --- | --- |
| `Id` | `int` | no | PK |
| `AssetOperationId` | `int` | no | FK → `AssetRegistrations`, Restrict, **indexed** |
| `LineNumber` | `int` | no | **unique (AssetOperationId, LineNumber)** |
| `AssetId` | `int` | no | FK → `Assets`, Restrict, indexed |
| `SourceAssetReceiptLineId` | `int` | yes | FK → `AssetReceiptLines`, Restrict, indexed |
| `SourceCountLineId` | `int` | yes | FK → `AssetCountLines`, Restrict, indexed |
| `AcquisitionType` | `AssetAcquisitionType` (int) | no | purchase, grant, transfer in, donation, inherited, self-constructed |
| `AcquisitionDate` | `DateOnly` | yes | the real date when known |
| `SourcePartyId` | `int` | yes | FK → `Parties`, Restrict |
| `DocumentNumber` | `string(100)` | yes | when it differs from the header |
| `CurrencyId` | `int` | no | FK → `Currencies`, Restrict — document currency |
| `PurchaseCost` | `decimal(23,2)` | yes | in document currency |
| `AdditionalCosts` | `decimal(23,2)` | no | in document currency, default `0` |
| `MeasurementAmount` | `decimal(23,2)` | yes | «مبلغ التقييم»: initial-recognition amount of an asset acquired without a purchase price (grant, transfer, inherited/opening, self-constructed), from an approved document, valuation or construction cost (DEP-041) |
| `ExchangeRate` | `decimal(23,10)` | yes | fixed at financial approval |
| `ExchangeRateDate` | `DateOnly` | yes | travels with the rate |
| `BaseCurrencyId` | `int` | no | FK → `Currencies`, Restrict |
| `RecognizedCost` | `decimal(23,2)` | yes | **the single gross amount** at recognition, in base currency, final at execution (FR-044) |
| `AccumulatedDepreciation` | `decimal(23,2)` | no | opening accumulator, default `0` |
| `AccumulatedImpairment` | `decimal(23,2)` | no | opening accumulator, default `0` |
| `ResidualValueBaseAmount` | `decimal(23,2)` | yes | approved residual, base currency |
| `AvailableForUseDate` | `DateOnly` | yes | date snapshot |
| `Notes` | `string(2000)` | yes | explains source and measurement |
| `RowVersion` | `byte[]` `rowversion` | no | |

**No `GrossCarryingAmount`** — `RecognizedCost` is it (FR-044). **No book-value column** — it is `RecognizedCost − AccumulatedDepreciation − AccumulatedImpairment` at read time (FR-045, D14).

**Validation rules**
- At most one effective registration per asset, whether operational or opening (FR-040).
- A line may not combine a receipt source and a count source (FR-039).
- The line's `AssetId` must equal the asset of its internal source (FR-039a). For a count line without a registered asset, the registration line creates the new asset and the count line keeps none (FR-039b).
- **At most one effective registration per unregistered-found count line**, enforced under concurrency (FR-039c). The constraint is per source line, not per count: one count may yield several settlement operations for different lines.
- A registration may cite a count line only after that count reaches `Completed` **and** its review is documented; the check runs at link time **and** at execution, and an invalid, reversed, or cancelled source is rejected (FR-039d).
- The completed count and its lines are immutable; later corrections are separate documents (FR-039e).
- `AcquisitionType` selects the path (DEP-042): `Purchase` takes the cost path derived on the server from the receipt/purchase order (or from the registration header plus one exception amount field when no receipt exists); every other type takes the valuation path (`MeasurementAmount` = مبلغ التقييم) entered by the user. Never silently mixed (FR-041). The valuation path is **not** a revaluation measurement basis (`AssetRevaluationMeasurementBasis`): it is the amount at first recognition of a non-purchase acquisition (DEP-041).
- An inventory source's cost comes from that transaction's historical cost facts, never the item's current average cost (FR-042).
- Opening registrations use the base currency and may carry historical accumulators, including a fully depreciated asset (FR-043).
- Linking an existing entry must not create a second recognition (FR-050).

**Indexes**: `(AssetOperationId, LineNumber)` unique; `AssetId`; both source FKs.

---

## 6. Transfer (2 tables)

### 6.1 `AssetTransfers` — header, PK is the operation id

Base: `BaseEntity`. **Single column**: `AssetOperationId int` PK/FK → `AssetOperations`, Restrict. No reason, no notes, no custody dimensions (FR-051).

### 6.2 `AssetTransferLines` — custody dimensions before and after

Base: `BaseEntity` (`int` id, **no audit columns** per design §2).

`Id int` PK · `AssetOperationId int` FK → `AssetTransfers`, Restrict, indexed · `LineNumber int` **unique with the operation** · `AssetId int` FK → `Assets`, Restrict, indexed · `FromLocationId int?` / `ToLocationId int?` FK → `Locations`, Restrict · `FromEmployeeId int?` / `ToEmployeeId int?` FK → `Employees`, Restrict · `FromDepartmentId int?` / `ToDepartmentId int?` FK → `OrganizationalUnits`, Restrict · `OccurredAt DateTimeOffset?` required at execution · `Notes string(2000)?` · `RowVersion`.

**No amount, no currency** (FR-055).

**Validation rules**: at least one dimension changes (FR-053); the *from* values match the card's state at execution (FR-054); an empty *to* value explicitly clears that assignment, and an omitted *to* value leaves it unchanged — the handler distinguishes null (no intent) from an explicit clearing request; a transfer of ownership out of the entity is not an administrative transfer (FR-055).

---

## 7. Disposal (2 tables)

### 7.1 `AssetDisposals` — header, PK is the operation id

Base: `BaseEntity`. `AssetOperationId int` PK/FK · `DecisionReference string(100)` **required**.

### 7.2 `AssetDisposalLines` — disposal snapshot and outcome

Base: `BaseEntity` (`int` id, **no audit columns** per design §2).

| Column | Type | Null | Notes |
| --- | --- | --- | --- |
| `Id` | `int` | no | PK |
| `AssetOperationId` | `int` | no | FK → `AssetDisposals`, Restrict, indexed |
| `LineNumber` | `int` | no | **unique with the operation** |
| `AssetId` | `int` | no | FK → `Assets`, Restrict, indexed |
| `DisposalMethod` | `AssetDisposalMethod` (int) | no | sale, write-off, loss, donation |
| `GrossAmountAtDisposal` | `decimal(23,2)` | no | base currency snapshot |
| `AccumulatedDepreciationAtDisposal` | `decimal(23,2)` | no | base currency snapshot |
| `AccumulatedImpairmentAtDisposal` | `decimal(23,2)` | no | base currency snapshot |
| `BookValueAtDisposal` | `decimal(23,2)` | no | approved snapshot after accruing depreciation to the disposal date |
| `RecipientPartyId` | `int` | yes | FK → `Parties`, Restrict |
| `SaleCurrencyId` | `int` | yes | FK → `Currencies`, Restrict |
| `SaleProceeds` | `decimal(23,2)` | yes | in the sale currency |
| `ExchangeRateToBase` | `decimal(23,10)` | yes | fixed |
| `SaleProceedsBase` | `decimal(23,2)` | no | **explicit `0`** when there is no proceeds (FR-060) |
| `DisposalCostBase` | `decimal(23,2)` | no | disposal cost, base currency |
| `NetProceedsBase` | `decimal(23,2)` | no | **signed** derived value = `SaleProceedsBase − DisposalCostBase`; may be negative (FR-060b) |
| `GainOrLoss` | `decimal(23,2)` | no | **signed** = `SaleProceedsBase − DisposalCostBase − BookValueAtDisposal` |
| `ExclusionDocumentReference` | `string(100)` | yes | |
| `Notes` | `string(2000)` | yes | |
| `RowVersion` | `byte[]` `rowversion` | no | |

**The double-deduction guard.** `DisposalCostBase` is deducted exactly once. The result is computed from `SaleProceedsBase − DisposalCostBase − BookValueAtDisposal`; `NetProceedsBase` is a *derived projection* of the first two terms and is never fed back in as if it were proceeds (FR-059, FR-060, FR-060a). A `check constraint` mirrors the identity at the database level:

```
CK_AssetDisposalLines_GainOrLoss
  ([GainOrLoss] = [SaleProceedsBase] - [DisposalCostBase] - [BookValueAtDisposal])
```

and a second one keeps the accumulators consistent:

```
CK_AssetDisposalLines_AccumNotNegative
  ([GrossAmountAtDisposal] >= 0 AND [AccumulatedDepreciationAtDisposal] >= 0
   AND [AccumulatedImpairmentAtDisposal] >= 0 AND [DisposalCostBase] >= 0
   AND [SaleProceedsBase] >= 0)
```

`NetProceedsBase` and `GainOrLoss` are the only two signed columns on this table (FR-103).

**Validation rules**: disposal is whole-asset (FR-057); the snapshot is taken after accruing depreciation to the disposal date (FR-058); the gross amount and both accumulators leave the effective balance (FR-061); recording proceeds does not imply cash collection (FR-062).

---

## 8. Revaluation (2 tables)

### 8.1 `AssetRevaluations` — header, PK is the operation id

Base: `BaseEntity`.

`AssetOperationId int` PK/FK · `AssetGroupId int` FK → `AssetGroups`, Restrict, indexed, required · `MeasurementBasis` (`AssetRevaluationMeasurementBasis`, int) required · `AccumulatedAmountsTreatment` (`AssetAccumulatedAmountsTreatment`, int) required · `AppraiserName string(200)` **required** · `ReportNumber string(100)` **required** · `ReportDate DateOnly` **required**.

### 8.2 `AssetRevaluationLines` — before and after snapshots

Base: `BaseEntity` (`int` id, **no audit columns** per design §2).

`Id int` PK · `AssetOperationId int` FK → `AssetRevaluations`, Restrict, indexed · `LineNumber int` unique with the operation · `AssetId int` FK → `Assets`, Restrict, indexed · `OldGrossAmount` / `OldAccumulatedDepreciation` / `OldAccumulatedImpairment` / `OldBookValue` `decimal(23,2)` required · `NewGrossAmount` / `NewAccumulatedDepreciation` / `NewAccumulatedImpairment` / `NewBookValue` `decimal(23,2)` required · `RevaluationAmount decimal(23,2)` required, **signed** · `ReserveImpact decimal(23,2)` required, **signed** · `SurplusDeficitImpact decimal(23,2)` required, **signed** · `Notes string(2000)?` · `RowVersion`.

**Validation rules**: every asset belongs to the header's group (FR-065); the book-value identity holds before and after (FR-067); `RevaluationAmount = NewBookValue − OldBookValue` (FR-067); the reserve/surplus split follows the configured policy and the accounting date (FR-068); historical depreciation periods are never recomputed from the new value (FR-069). Identity enforced by check constraint:

```
CK_AssetRevaluationLines_Revaluation
  ([RevaluationAmount] = [NewBookValue] - [OldBookValue])
```

---

## 9. Impairment (2 tables)

### 9.1 `AssetImpairments` — header, PK is the operation id

Base: `BaseEntity`.

`AssetOperationId int` PK/FK · `ImpairmentAction` (`AssetImpairmentAction`, int) required, values recognise/recover · `AssessmentBasis` (`AssetImpairmentAssessmentBasis`, int) required · `AssessorName string(200)` **required** · `ReportNumber string(100)` **required** · `ReportDate DateOnly` **required**.

### 9.2 `AssetImpairmentLines` — loss or recovery

Base: `BaseEntity` (`int` id, **no audit columns** per design §2).

`Id int` PK · `AssetOperationId int` FK → `AssetImpairments`, Restrict, indexed · `LineNumber int` unique with the operation · `AssetId int` FK → `Assets`, Restrict, indexed · `CarryingAmountBefore decimal(23,2)` required · `AccumulatedImpairmentBefore decimal(23,2)` required · `RecoverableAmount decimal(23,2)` required · `Amount decimal(23,2)` required, positive, direction from the action · `CarryingAmountAfter decimal(23,2)` required · `RecoveryCeiling decimal(23,2)?` for recoveries · `ReserveImpact decimal(23,2)` required **signed** · `SurplusDeficitImpact decimal(23,2)` required **signed** · `Reason string(1000)` **required** · `Notes string(2000)?` · `RowVersion`.

**Validation rules**: a recovery is a new event, never a cancellation (FR-072); carrying amount never goes negative (FR-073); a recovery never exceeds the computed ceiling (FR-073); the effect on accumulators and the revaluation reserve follows the approved treatment (FR-074); the effect propagates to future depreciation (FR-075). Two check constraints:

```
CK_AssetImpairmentLines_CarryingNonNegative  ([CarryingAmountAfter] >= 0)
CK_AssetImpairmentLines_RecoveryCeiling      ([RecoveryCeiling] IS NULL OR [CarryingAmountAfter] <= [RecoveryCeiling])

**Corrected in revision 4.** The previous constraint compared `Amount <= RecoveryCeiling`, i.e. it capped the **recovery amount** rather than the resulting carrying value. Two defects followed. First, a recovery of 30 against a ceiling of 100 was accepted even when the pre-impairment carrying value was 80, because 30 <= 100 — the asset could be written back up past the amount it ever lost. Second, `RecoveryCeiling IS NULL OR ...` made the ceiling optional, so a recovery could be booked with no ceiling at all. The constraint now compares **`CarryingAmountAfter <= RecoveryCeiling`**, the quantity the ceiling is actually defined against, and FR-075 makes the ceiling mandatory on every recovery line.

| Case | CarryingBefore | Recovery `Amount` | Ceiling | CarryingAmountAfter | Result |
| --- | --- | --- | --- | --- | --- |
| Over the ceiling | 80 | 30 | 100 | 110 | **rejected** — 110 > 100 |
| Exactly at the ceiling | 70 | 30 | 100 | 100 | accepted — equality is allowed |
| Ordinary recovery | 50 | 20 | 100 | 70 | accepted |
| Recovery above the pre-impairment value | 40 | 50 | 40 | 90 | **rejected** — 90 > 40 |
| No ceiling supplied | 50 | 20 | null | 70 | **rejected** at the handler — the ceiling is mandatory (FR-075) |

The 80 / 30 / 100 case is the regression this correction exists for: the old constraint accepted it and wrote the asset up to 110, more than it had lost. The database constraint and the handler enforce the same comparison, and the numeric table above is the acceptance test for both.

`RecoveryCeiling` is nullable at the column level because a *recognition* line has no ceiling, so the shape check for "a recovery line must carry a ceiling" belongs in the handler and is not expressible as a plain column-level `CHECK` without a conditional constraint over `ImpairmentAction`.
```

---

## 10. Depreciation (2 tables)

### 10.1 `AssetDepreciationRuns` — header, PK is the operation id

Base: `BaseEntity`. Table name survives from the legacy model; the shape does not.

`AssetOperationId int` PK/FK → `AssetOperations`, Restrict · `PeriodFrom DateOnly` required · `PeriodTo DateOnly` required · `MissedPeriodsPolicy` (`MissedPeriodsPolicy`, int) **nullable, now typed** instead of a string.

**Removed** from the legacy run: `RunNumber`, `FiscalYearId`, `FiscalPeriodId`, `DepreciationDate`, `Status`, `JournalEntryId`, `PostedAt`, `PostedBy` — all now live on `AssetOperations` (FR-077).

### 10.2 `AssetDepreciationLines` — method inputs and the approved amount

Base: `BaseEntity` (`int` id, **no audit columns** per design §2).

| Column | Type | Null | Notes |
| --- | --- | --- | --- |
| `Id` | `int` | no | PK |
| `AssetOperationId` | `int` | no | FK → `AssetDepreciationRuns`, Restrict, indexed |
| `LineNumber` | `int` | no | **unique with the operation** |
| `AssetId` | `int` | no | FK → `Assets`, Restrict, indexed |
| `Method` | `AssetDepreciationMethod` (int) | no | method actually applied |
| `CalculationFrom` / `CalculationTo` | `DateOnly` | no | effective per-asset window |
| `CarryingAmountBefore` | `decimal(23,2)` | no | snapshot |
| `AccumulatedDepreciationBefore` | `decimal(23,2)` | no | snapshot |
| `ResidualValue` | `decimal(23,2)` | no | estimate snapshot |
| `RemainingLifeMonths` | `decimal(18,6)` | yes | time-based methods |
| `DepreciationRate` | `decimal(18,10)` | yes | rate-based methods |
| `UnitsUsed` | `decimal(19,4)` | yes | units-of-production |
| `RemainingUnitsBefore` | `decimal(19,4)` | yes | units-of-production |
| `ProrationConvention` | `AssetProrationConvention` (int) | no | approved convention |
| `Amount` | `decimal(23,2)` | no | the approved financial fact |
| `Notes` | `string(2000)` | yes | |
| `RowVersion` | `byte[]` `rowversion` | no | |

**Validation rules**: only the inputs belonging to the selected method are used (FR-078); no depreciation before the ready-for-use date or after the policy stop date (FR-079); effective periods for one asset may not overlap (FR-080); the amount may not exceed the depreciable balance (FR-081); snapshots belong to the operation and are never rewritten when settings change (FR-082); non-depreciable or not-ready assets are skipped rather than failing the whole run (FR-083). Enforced by a check constraint:

```
CK_AssetDepreciationLines_AmountNonNegative  ([Amount] >= 0)
```

and the method-specific input matrix by a check constraint per method family (time / rate / units).

---

## 11. Count (2 tables)

### 11.1 `AssetCounts` — header, PK is the operation id

Base: `BaseEntity`.

| Column | Type | Null | Notes |
| --- | --- | --- | --- |
| `AssetOperationId` | `int` | no | PK/FK |
| `CountType` | `AssetCountType` (int) | no | comprehensive / partial |
| `LocationId` | `int` | yes | FK → `Locations`, Restrict |
| `DepartmentId` | `int` | yes | FK → `OrganizationalUnits`, Restrict |
| `ResolvedScopeLabel` | `string(500)` | no | the scope as it stood when the count started |
| `SnapshotAt` | `DateTimeOffset` | no | system-data freeze reference |
| `StartedAt` | `DateTimeOffset` | yes | |
| `CompletedAt` | `DateTimeOffset` | yes | set by `CompleteCount`, which requires `ReviewedById` and `ReviewedAt` |
| `ReviewedById` | `int` | yes | FK → `Users`, Restrict; **mandatory before completion** |
| `ReviewedAt` | `DateTimeOffset` | yes | documented review; recorded by `ReviewCount` while the operation is still `Approved`, and a hard precondition for `CompleteCount` (FR-039f، FR-084a) |

The legacy `CountStatus` is **not** carried: count progress is the operation's `Status` plus these timestamps (FR-013, D7).

**Ordering: review precedes completion.** The timestamps are the record of that ordering, and the invariant is `ReviewedAt <= CompletedAt` with both non-null once the count is `Completed`. Concretely: freeze the lines → `ReviewCount` (writes `ReviewedById` + `ReviewedAt`, leaves `Status = Approved`) → `CompleteCount` (validates both are set, then sets `Status = Completed` and `CompletedAt`). Attempting `CompleteCount` with either field null is rejected with `Assets.CountReviewRequired` and the count stays `Approved`. Once `Completed`, the header and every line reject create, update, and delete; re-running `ReviewCount` is rejected too, and the frozen scope and timestamps are not editable (FR-039e).

**No new status.** `ReviewCount` is a use case, not a document state. It introduces no enum member and no column beyond the two the design already lists for the review.

**No new column for immutability.** Post-completion immutability is enforced by the `Status` check on the write paths, not by a flag.

### 11.2 `AssetCountLines` — system snapshot versus observation

Base: `BaseEntity` — `int` id with `RowVersion` but no audit columns, per design §12.2 (FR-089 needs the token; the design lists no audit fields here).

| Column | Type | Null | Notes |
| --- | --- | --- | --- |
| `Id` | `int` | no | PK |
| `AssetOperationId` | `int` | no | FK → `AssetCounts`, Restrict, indexed |
| `LineNumber` | `int` | no | **unique with the operation** |
| `AssetId` | `int` | yes | FK → `Assets`, Restrict, indexed; **nullable — present only for unregistered found items** |
| `UnregisteredDescription` | `string(500)` | yes | mandatory when `AssetId` is null |
| `ObservedSerialNumber` | `string(100)` | yes | |
| `SystemLocationId` / `PhysicalLocationId` | `int` | yes | FK → `Locations`, Restrict |
| `SystemEmployeeId` / `PhysicalEmployeeId` | `int` | yes | FK → `Employees`, Restrict |
| `SystemDepartmentId` / `PhysicalDepartmentId` | `int` | yes | FK → `OrganizationalUnits`, Restrict |
| `SystemCondition` / `PhysicalCondition` | `AssetCondition` (int) | yes | snapshot versus observation |
| `FoundState` | `AssetCountFoundState` (int) | no | not-examined / found / not-found / unverifiable |
| `IsMatch` | `bool` | yes | computed |
| `CountedById` | `int` | yes | FK → `Users`, Restrict |
| `CountedAt` | `DateTimeOffset` | yes | |
| `DiscrepancyNotes` | `string(2000)` | yes | |
| `RowVersion` | `byte[]` `rowversion` | no | protects concurrent counters |

**Validation rules**: a registered asset may not repeat within one count (FR-086); an unregistered found item requires a description and a physical location, and no system data is invented for it (FR-087); the count records the observation and never changes value or custody (FR-090); settlement happens through separate operations that reference the count, and one count may yield several (FR-090).

**Index**: the two partial indexes the count workflow needs — `(AssetOperationId, AssetId)` filtered where `AssetId` is not null (duplicate-asset guard) and `(AssetOperationId, LineNumber)` unique (line paging).

---

## 12. Journal linking (1 table)

### 12.1 `AssetOperationJournalEntries`

Base: `BaseEntity` (`int` id, **no audit columns** per design §2).

| Column | Type | Null | Notes |
| --- | --- | --- | --- |
| `Id` | `int` | no | PK |
| `AssetOperationId` | `int` | no | FK → `AssetOperations`, Restrict, **indexed** |
| `JournalEntryId` | `int` | no | FK → `JournalEntries`, Restrict, indexed |
| `LinkPurpose` | `AssetJournalLinkPurpose` (int) | no | produced entry / allocation of an existing entry |
| `JournalEntryType` | `AssetJournalEntryType` (int) | no | recognition, depreciation, disposal, revaluation, impairment, reversal |
| `JournalEntryLineId` | `long` | yes | FK → `JournalEntryLines`, Restrict, indexed; **only for allocations**. Stays `long` because `JournalEntryLine.Id` is `long` — the one long reference in the module (FR-018a, D18) |
| `AssetRegistrationLineId` | `int` | yes | FK → `AssetRegistrationLines`, Restrict, indexed; **only for allocations** |
| `AllocationRole` | `AssetAllocationRole` (int) | yes | asset value / accumulated depreciation / accumulated impairment |
| `AllocatedBaseAmount` | `decimal(23,2)` | yes | positive; base currency |

**Check constraint** — one constraint, two permitted shapes, joined by `OR` (FR-092, FR-093):

```sql
CK_AssetOperationJournalEntries_LinkShape
(
     ([LinkPurpose] = 0
      AND [JournalEntryLineId]      IS NULL
      AND [AssetRegistrationLineId] IS NULL
      AND [AllocationRole]          IS NULL
      AND [AllocatedBaseAmount]     IS NULL)
  OR ([LinkPurpose] = 1
      AND [JournalEntryLineId]      IS NOT NULL
      AND [AssetRegistrationLineId] IS NOT NULL
      AND [AllocationRole]          IS NOT NULL
      AND [AllocatedBaseAmount]     IS NOT NULL
      AND [AllocatedBaseAmount] > 0)
)
```

**Corrected in revision 4.** The previous version declared two separate constraints, one per shape. Two independently-evaluated constraints of that form are unsatisfiable: a produced-entry row violates the allocation constraint, and an allocation row violates the produced constraint, so **no row can be inserted at all** — the table would be permanently unwritable. The single `OR`-joined constraint above accepts both complete shapes and rejects every incomplete or mixed one.

| Row attempted | Constraint result |
| --- | --- |
| Produced shape, all four allocation fields null | **accepted** |
| Allocation shape, all four present and `AllocatedBaseAmount > 0` | **accepted** |
| Produced shape but `AllocatedBaseAmount = 0` (not null) | rejected |
| Produced shape but `AllocatedBaseAmount` negative | rejected |
| Allocation shape with `AllocatedBaseAmount` null | rejected |
| Allocation shape with `AllocatedBaseAmount = 0` | rejected |
| Allocation shape with `AllocatedBaseAmount < 0` | rejected |
| Produced shape carrying a stray `AllocationRole` | rejected |
| Produced shape carrying a stray `JournalEntryLineId` | rejected |
| Allocation shape missing `AssetRegistrationLineId` | rejected |
| Allocation shape missing `JournalEntryLineId` | rejected |
| `LinkPurpose` outside the enum | rejected |

`LinkPurpose` remains a required typed column, so the `OR` admits exactly the two designed shapes and nothing else. Non-null and positivity are enforced **in the database** as well as in the handler, so a defect in one layer cannot write a malformed link. Database-level acceptance is proven by the integration tests listed in Phase 2 (constraint acceptance for both shapes, rejection for every incomplete and mixed form).
**Validation rules**
- The sum of effective allocations on a journal line may never exceed that line's available base amount, including under concurrency (FR-094). Enforced by summing rows in the handler inside the serializable transaction that also inserts the journal line reference; the available amount is `PostingSnapshotLine.BaseAmount` (`decimal(23,2)`, `JournalEntryConfiguration.cs:62`), never a rate (D1, FR-096).
- The account and the debit/credit direction match the allocation role (FR-095).
- Reversing an operation bound to a shared entry handles only that operation's share (FR-097).
- No separate allocation table is introduced (FR-098).

---

## 13. Enum inventory

**Reused** (D7): `AssetAttributeDataType` (Text=1, Integer=2, Decimal=3, Date=4, Boolean=5), `AccountingMode` (CreateEntry=0, LinkExistingEntry=1), `MissedPeriodsPolicy` (CurrentPeriodOnly=0, CatchUp=1), `TemplateLineRole` (relocated to `Domain/Accounting/Enums`).

**Retained as-is** (D7): `AssetAcquisitionType` (Purchase=0, Grant=1, Transfer=2, Donation=3, Inherited=4, SelfConstructed=5) — its existing members already cover the design's acquisition types, so it is reused rather than replaced.

**New — 18 enums, all stored as `int` with explicit values, each covered by a `Domain.UnitTests` contract test**

| Enum | Members | Source requirement |
| --- | --- | --- |
| `AssetOperationType` | Receipt=1, Registration=2, Transfer=3, Disposal=4, Revaluation=5, Impairment=6, Depreciation=7, Count=8 | design §4 |
| `AssetOperationStatus` | Draft=0, Submitted=1, Approved=2, Completed=3, Cancelled=4, Reversed=5 | design §4 + FR-013a edge |
| `AssetAssetStatus` | Draft=0, Registered=1, Active=2, UnderMaintenance=3 | design §3.1 (Disposal/WrittenOff are now operation outcomes) |
| `AssetCondition` | Serviceable=0, NeedsRepair=1, OutOfService=2, Defective=3 | design §3.1 |
| `AssetInspectionStatus` | PendingInspection=0, Accepted=1, Rejected=2 | design §5.2 |
| `AssetRegistrationSource` | Receipt=1, OpeningBalance=2, Count=3, Direct=4 | design §6.1 |
| `AssetDisposalMethod` | Sale=0, WriteOff=1, Loss=2, Donation=3 | design §8.2 |
| `AssetRevaluationMeasurementBasis` | FairValue=0, ReplacementCost=1, RecoverableAmount=2, RealisableValue=3 | design §9.1 (configurable policy) |
| `AssetAccumulatedAmountsTreatment` | RestateGross=0, RestateNet=1, TransferAccumulated=2 | design §9.1 (configurable policy) |
| `AssetImpairmentAction` | Recognise=0, Recover=1 | design §10.1 |
| `AssetImpairmentAssessmentBasis` | ValueInUse=0, FairValueLessCosts=1, MarketApproach=2 | design §10.1 (configurable policy) |
| `AssetDepreciationMethod` | StraightLine=0, DecliningBalance=1, UnitsOfProduction=2 | design §2/§11 |
| `AssetProrationConvention` | None=0, Daily=1, Monthly=2, Yearly=3 | design §11.2 |
| `AssetCountType` | Comprehensive=0, Partial=1 | design §12.1 |
| `AssetCountFoundState` | NotExamined=0, Found=1, NotFound=2, Unverifiable=3 | design §12.2 |
| `AssetJournalLinkPurpose` | ProducedEntry=0, Allocation=1 | design §13 |
| `AssetJournalEntryType` | Recognition=0, Depreciation=1, Disposal=2, Revaluation=3, Impairment=4, Reversal=5 | design §13 |
| `AssetAllocationRole` | AssetGross=0, AccumulatedDepreciation=1, AccumulatedImpairment=2 | design §13 (replaces the 5-member `AllocationRole`) |

**Deleted enums** (D7): `AssetTransactionType`, `AssetTransactionStatus`, `AssetDepreciationRunStatus`, `CountStatus`, `InitialEntryMode`, `AssetStatus`, `AssetStatusExtensions`, `AllocationRole`, `AllocationStatus`, `OpeningBatchStatus`, `Constants/AssetAcquisitionTypes`.

**No `AllocationStatus` replacement.** FR-094's "effective and reserved" is the sum over existing rows plus the row being inserted, compared against the available amount. Adding a status column would create a second source of truth for a quantity that is already derivable.

---

## 14. Cross-cutting constraints

| Rule | Mechanism | Requirement |
| --- | --- | --- |
| A specialised header exists only for its own operation type | handler + navigation check | FR-015 |
| Line numbers unique per operation | unique index on every line table | FR-021 |
| One asset once per operation | handler, per operation type | FR-022 |
| No self-reference and no cycles in source/reversal | handler graph walk | FR-019 |
| Completed operations are immutable | handler; no delete path | FR-099 |
| No hard delete of financial or audit records | no `Remove` path for operations and lines | FR-099, Principle VI |
| Optimistic concurrency on operation, asset, and quantity/amount holders | `RowVersion` on all 23 tables | FR-018, FR-089 |
| Period locking | `FiscalPeriod.IsLockedForPosting` (existing) | FR-101 |
| Base values non-negative, signed fields only | check constraints per table (listed above) | FR-103 |
| Single base currency | existing `CreateSystemJournalEntryCommand` gate | FR-104 |
| Unified rounding | `Currency.RoundingPrecision` (existing, `decimal(18,6)`) | FR-105 |
| Deleting a referenced master record is blocked | Database `NO_ACTION` on every FK; optional links use EF `ClientNoAction` to avoid tracked FK nulling | FR-106 |
| Who did what | `AssetOperations` approver/executor plus the inherited audit columns | FR-107 |
| All business rules enforced server-side | handlers, never the frontend or a database default | FR-108 |
| Data scope | handler-level scope filter on asset, document, and references | FR-109 |
| Asset and reversal remain visible historically | no delete; history query reads all operations | FR-110 |
| Line keys are `int`; only the journal-line reference is `long` | `BaseEntity` on all 8 line tables and the link table; `JournalEntryLineId` `long` | FR-018a, D18 |
| An `Approved` operation with a posting message cannot be cancelled | guard reads the outbox for the operation's compound key; no new column | FR-013c |
| `Cancelled` is terminal | no outgoing transition; handler re-reads the status under `RowVersion` before writing the entry | FR-013d |
| A count cannot complete without a recorded review | `ReviewedById`/`ReviewedAt` non-null check in `CompleteCount`; `ReviewedAt <= CompletedAt` | FR-039f, FR-084a |
| A completed count's header and lines are immutable | `Status == Completed` check on every create/update/delete path | FR-039e |
| The processing indicator reads a real attempt time | `OutboxMessage.LastAttemptAt`, stamped at claim | FR-014b, D15 |
| Request and confirmation messages are resolved per stage/effect | request: operation id + type; confirmation: journal id + type, validated against the source tuple; one match per expected message | FR-014d, D16 |

---

## 15. State transitions

```
        ┌──────────────── return for correction (authorised + reason) ───────────────┐
        ▼                                                                          │
     Draft ──submit──▶ Submitted ──approve──▶ Approved ──execute + ledger confirmed──▶ Completed
        │                   │                    │
        │                   │                    ├──cancel──▶ Cancelled  ← only if no posting
        │                   │                    │                             message exists
        └──cancel──▶ Cancelled ◀──cancel──────────┘
                             (Approved) ──reversal──▶ Reversed
                                             (a reversal operation is itself Draft…Completed,
                                              with ReversalOfOperationId pointing back)

     Cancelled is terminal — no outgoing edge, ever (FR-013d).
```

For a count, the `Approved` state carries two ordered steps before `Completed` (FR-084a):
`freeze lines ──▶ ReviewCount (records reviewer + time, status stays Approved) ──▶ CompleteCount ──▶ Completed`.
Both are use cases, not states.

| From | To | Guard | Requirement |
| --- | --- | --- | --- |
| Draft | Submitted | submit permission; has lines if the type needs them | FR-013 |
| Submitted | Approved | approve permission only (DEP-039 removed separation of duties) | FR-013 |
| Submitted | Draft | authorised reviewer; mandatory reason; guarded against a concurrent approval | FR-013a |
| Approved | Completed | execute permission; source re-verified; all lines processed; **required ledger effect confirmed**; **not cancelled** — re-read under the token in the same transaction as the entry | FR-013, FR-014a, FR-013d |
| Draft/Submitted → Cancelled | Cancelled | cancel permission; mandatory reason | FR-013, FR-014 |
| **Approved → Cancelled** | Cancelled | cancel permission; mandatory reason; **and no posting message exists for this operation, and no `ExecutedById`/`ExecutedAt` recorded** — otherwise rejected with `Assets.OperationPostingInProgress` | FR-013c |
| Completed | (original) `Reversed` | one reversal operation created, pointing back | FR-022a |
| **Cancelled** | **nothing** | terminal: no outgoing transition, in particular not to `Completed` | FR-013d |
| any financial operation | posting failed | stays `Approved`; processing indicator derived from the outbox | FR-014b |

**The Approved-cancellation discriminator, without a new status.** Both safe and unsafe situations read `Status == Approved`, and nothing distinguishes them in the document. The discriminator is **whether posting has begun**, and it is read from the existing outbox, not from a new state:

| Situation | Outbox message for this operation? | `ExecutedById` / `ExecutedAt`? | Cancel result |
| --- | --- | --- | --- |
| approved, not started (FR-013c "معتمدة ولم يبدأ تنفيذها") | no | empty | **allowed** |
| approved, message queued but unprocessed | yes | empty | rejected |
| approved, posting in flight | yes (`Processing`) | being written | rejected |
| approved, posting retried or terminally failed | yes (`Pending`/`Failed`) | empty | rejected |
| approved, ledger confirmed but the transaction has not yet flipped the status | yes (`Processed`) | set | rejected |

A terminally-failed posting therefore has **no cancellation escape** — by rule, once a message exists the operation may not be cancelled. Its only recovery is re-drive (FR-014c) or a reversal decision. This is a deliberate consequence of FR-013c and is recorded as a residual risk in plan.md rather than silently widened.

**Race resolution.** Cancel and the posting completion both mutate the same row, so they contend on the same `RowVersion`:

- Cancel wins (no message yet at commit time) → the operation is `Cancelled`, and the execution handler re-reads the row, sees `Cancelled`, and aborts. **No journal entry is created.**
- Posting wins (the message exists at commit time) → cancel is rejected, and the operation still reads `Approved`, so the handler proceeds to `Completed`.

Exactly one of the two succeeds; `Cancelled → Completed` is unreachable because the handler re-checks the status under the token inside the entry-writing transaction (FR-013d).

**Derived processing indicator** (FR-014b), never a column: evaluate the request and every required confirmation per §17.2. Any terminally failed stage yields needs-intervention; otherwise an attempted outstanding stage yields retrying, an unattempted outstanding stage pending, and all required effects confirmed yields complete. Expose each outstanding stage/effect, its actual `OutboxMessage.LastAttemptAt`, safe Arabic error/code, and message trace id. Show this in operation details and the processing monitor even when the request is already `Processed`. Re-drive a server-resolved failed stage only; no raw exception text or new operation status.

---

## 16. Access paths and their indexes

| Access path | Indexes serving it |
| --- | --- |
| Paged operation lines for any operation | `(AssetOperationId, LineNumber)` unique on all eight line tables |
| Current book value for one asset | `AssetId` on registration, depreciation, revaluation, impairment lines; `AssetId` on `Assets` |
| Asset history as of any date | `(OperationDate, Id)` on `AssetOperations` plus `AssetId` on the line tables |
| Count scope resolution | `LocationId`, `DepartmentId` on `Assets`; `(AssetOperationId, AssetId)` filtered unique on count lines |
| Operations awaiting posting | `(Status, OperationDate)` on `AssetOperations` joined to `OutboxMessages(AggregateId)` |
| Allocation headroom on a journal line | `JournalEntryLineId` on `AssetOperationJournalEntries` |
| Group account wiring and attribute lookups | `Code` unique on `AssetGroups` and `AssetAttributeDefinitions`; composite PK on `AssetGroupAttributes`; `(AssetId, AssetAttributeDefinitionId)` unique on `AssetAttributeValues` |

**Scale.** No cap on lines per operation and no numeric constraint on any line count (FR-115). Paging is the display contract and batching is the input/processing contract (FR-116, FR-117). The numeric targets are **fixed**, not deferred: they are listed in §17.3 above and measured by Step 6 of `quickstart.md` (FR-119, SC-019).

---

## 17. Changes required outside the Assets module

| Table / file | Change | Requirement | Research |
| --- | --- | --- | --- |
| `Items` | add `IsStockManaged bool` default `true`; forbid a goods receipt and forbid an inventory issue for a non-stock-managed item; restrict asset direct acquisition to non-stock-managed items | FR-035, FR-035a, FR-035b | D9 |
| `JournalEntryLine` | **drop** `AssetDepreciationRunId` and `DepreciationScheduleLineId` plus their indexes and FKs — both point at tables this feature deletes | FR-091 | D2 |
| `ApprovalHistory` | widen `Reason` to `nvarchar(1000)`; the assets path must set `Action` and pass a populated `EvaluationSnapshot` | FR-013b | D3 |
| `DocumentSequences` | one `AssetOperation` row (prefix `ASOP`); delete the six legacy asset rows | FR-011 | D4 |
| `PermissionCodes` | 7 actions × 8 operation types plus per-type view codes; delete `AssetImprovements.*` from the seed; reconcile `AssetGroups.Activate`/`Deactivate` | FR-111, FR-112 | D10 |
| `CreateSystemJournalEntryCommand` | `SourceType` allow-list becomes `AssetOperation`; `SourceOperation` stays `Create`/`Reverse` | FR-091, FR-100 | D2 |
| `Domain/Accounting/Enums/` | receive `TemplateLineRole` | — | D4 |
| `ReverseJournalEntryCommand` | asset branches retarget from `AssetTransaction` to `AssetOperation` | FR-022a | D2 |
| `DocumentSequenceService` | `PrefixMap` gains `AssetOperation` | FR-011 | D4 |
| `ApplicationDbContextInitialiser` | asset seed steps retargeted; `RetireObsoleteDepreciationRunSequenceAsync` deleted; `AssetSeedData` rewritten without `OriginalValue` | FR-005 | D11 |

### 17.1 The limited, additive outbox change (required, not optional)

The processing indicator needs a real last-attempt time and re-drive needs to clear a stale lease. Neither exists today, so the following is the complete change set outside the assets module. One nullable column, one assignment, one line of cleanup. No new table, no new status, no behavioural change to retry or backoff.

| File | Change | Requirement |
| --- | --- | --- |
| `src/Domain/Common/OutboxMessage.cs` | add `public DateTimeOffset? LastAttemptAt { get; set; }` | FR-014b |
| `src/Infrastructure/Services/OutboxProcessorService.cs` (`ClaimMessageAsync`, `:129-130`) | set `message.LastAttemptAt = DateTimeOffset.UtcNow;` in the same `SaveChangesAsync` as `Status = Processing` and `LeaseExpiry` | FR-014b |
| `src/Web/Endpoints/Outbox/OutboxEndpoints.cs` (`:100-106`) | add `message.LeaseExpiry = null;` alongside the existing reset of `Status`/`RetryCount`/`ErrorMessage`/`NextRetryAt` | FR-014c, FR-014e |

**Why the column cannot be faked.** Existing columns are `TypeName`, `Payload`, `AggregateId`, `CorrelationId`, `Status`, `CreatedAt`, `ProcessedAt`, `RetryCount`, `NextRetryAt`, `ErrorMessage`, `LeaseExpiry`. `NextRetryAt` is the *next* attempt and is nulled on terminal failure (`:189`); `LeaseExpiry` is a lease deadline cleared on both success (`:173`) and failure (`:184`). Neither is an attempt record, so substituting either would show a wrong time (D15).

**Why the lease cleanup is required for re-drive to work at all.** The claim query skips messages whose lease has not expired (`:79-80`). The processor clears the lease on failure, but the reset endpoint does not — so a message interrupted while `Processing`, then reset, is set to `Pending` yet skipped forever. Without this line, FR-014c re-drive silently does nothing (D15).

### 17.2 Resolving request and confirmation stages (no new operation column)

| Concern | Resolution and guard |
| --- | --- |
| Request | `AggregateId = operation.Id.ToString()` AND the posting-request `TypeName`; one logical request per operation |
| Required journal effects | Enumerate the operation's required effects; find each committed journal through `(SourceType = AssetOperation, SourceId = operation.Id, SourceAttempt, SourceOperation)`; keep this tuple stable across retries |
| Confirmation | For each committed journal, `AggregateId = journal.Id.ToString()` AND the `JournalEntryPosted` type; verify payload journal id and source tuple against the journal and operation |
| Missing link row | Resolve from the ledger source tuple even before `AssetOperationJournalEntries` is saved; a missing link must not hide a failed confirmation |
| Cardinality | Exactly one message for each expected stage/effect. Zero requests before execution is idle; missing required messages after execution/commit are errors; multiple matches are ambiguous. No first-match fallback |
| Indicator | Read all required stages; a Processed request cannot mask a Failed confirmation or complete an unconfirmed operation |
| Re-drive | Accept operation id and a validated stage/effect selector; authorise, resolve exactly one Failed message, then reset only its id with the existing reset logic, clearing the lease |
| Isolation | Reject `Assets.OutboxMessageNotFound`, `Assets.OutboxMessageAmbiguous`, or `Assets.OperationNotBlocked` as appropriate; never trust a caller-supplied message id or restart another operation/module |

One request plus one confirmation per required journal effect does not mean one outbox row for the whole operation. No new operation column or table is needed. Confirmations use the journal aggregate, not the operation aggregate. Retries reuse existing messages and journals (D16, D20).

### 17.3 Performance and volume budget (fixed now, measured later)

Set here and in plan.md; the implementation task measures against them and does not choose them (FR-119, SC-019, D17).

| Dimension | Target | Applies to |
| --- | --- | --- |
| Estate size | **250,000** assets | seed volume for measurement |
| Largest single count or registration document | **250,000** lines, uncapped | FR-115 (no line cap) |
| Page size | **100** rows | FR-116 paged reads |
| Input / processing batch | **1,000** rows or **5 MB** per request | FR-116, FR-118 |
| Asset card read incl. carrying value | p95 **< 500 ms** | FR-110 |
| One page of operation lines | p95 **< 1 s** | FR-116 |
| Asset history as of a date | p95 **< 2 s** | FR-110 |
| List / search | p95 **< 1 s** | — |
| Depreciation run, full estate | **< 4 h** | FR-117 |
| Background throughput | **≥ 2,000 lines/min** sustained | FR-117 |
| Entry creation → posting confirmed | **< 30 s** | FR-014a |
| Re-drive request → visible state | **< 60 s** | FR-014c |
| Concurrency | **50** users | FR-018 |

---

## 18. Carrying-value projection (the one place the arithmetic lives)

```
Eligible original: Status IN (Completed, Reversed), OperationDate <= asOf
Eligible reversal: completed financial effect, OperationDate <= asOf
CarryingValue(asset, asOf) = SUM(eligible signed effects)

  registration  + RecognizedCost - AccumulatedDepreciation - AccumulatedImpairment
  disposal      - BookValueAtDisposal
  depreciation  - Amount
  impairment    - Amount for Recognise; + Amount for Recover
  revaluation   + RevaluationAmount (already signed)
  reversal      - the original operation's frozen signed effect, exactly once
```

All operands use the frozen base-currency basis. `RecognizedCost` remains gross; the two registration accumulators are opening balances, deducted once. No alternative recognised-cost column is introduced. Ordinary registration requires both opening accumulators to be zero (FR-046).

**Status and date rules.** Retain an original whose current status is `Reversed`; filtering only on `Completed` would remove it and then subtract its reversal. A pending reversal contributes nothing, and the original becomes `Reversed` only when its reversal completes. Apply `OperationDate <= asOf` separately to each original and reversal. Draft, Submitted, Approved, and Cancelled operations contribute nothing. Reversing a reversal is forbidden (FR-022a).

**Full disposal.** Remove the entire frozen `BookValueAtDisposal`, regardless of proceeds or disposal costs. The separate result is `SaleProceedsBase - DisposalCostBase - BookValueAtDisposal`; neither that result nor the proceeds are another carrying-value movement.

**Worked examples** (all figures in base currency):

| # | Movements | Carrying value | Separate result / check |
| --- | --- | --- | --- |
| 1 | opening registration gross 1000, opening depreciation 200, opening impairment 50 | **750** | 1000 − 200 − 50; without impairment the result is 800 |
| 2 | registration 1000, depreciation 120, full disposal with proceeds 50 and costs 0 | **0** | 1000 − 120 − 880; disposal loss 830 |
| 3 | registration 100, depreciation 30, full disposal with proceeds 50 and costs 0 | **0** | 100 − 30 − 70; disposal loss 20 |
| 4 | registration 100 now Reversed, completed reversal of that registration | **0** | original +100 remains eligible; reversal −100 |
| 5 | registration 100 at 2026-01-01 now Reversed, reversal at 2026-05-01 | **100** at 2026-03-31; **0** at 2026-05-01 | current Reversed status must not rewrite the earlier report |

Implemented once in the reworked `IAssetValuationService` (D8), consumed by book-value reads, the depreciation cap (FR-081), and the disposal snapshot (FR-058). No table stores this total (FR-005, D14). The grouped query must retain original rows with `Status IN (Completed, Reversed)` and include completed reversal effects once, using each operation's own effective date.
