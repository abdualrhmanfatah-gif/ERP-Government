# DEP-033: Asset Recognition Separation — فصل بطاقة الأصل عن الإثبات والأرصدة الافتتاحية

**Date:** 2026-09-20
**Status:** Accepted
**Deciders:** ERP-Government Team
**Spec:** [064-asset-recognition-separation](../../specs/064-asset-recognition-separation/spec.md)

## Context

The current `Asset` entity stores identity, ownership, lifecycle, AND financial data (OriginalValue, AcquisitionCost, PurchaseDate, AcquisitionType, CurrencyId, ExchangeRateId) in a single table. This conflates the asset master record with its acquisition proof and opening balance data, causing:

1. **Single-currency assumption**: One CurrencyId per asset cannot handle multi-currency scenarios (e.g., purchase in USD, improvement in YER).
2. **Mixed sources**: No clear distinction between operational recognition and opening balance import.
3. **Tight coupling**: Changes to financial facts require touching the asset master, risking concurrency conflicts.
4. **Missing independent department**: DepartmentId is derived from EmployeeId, not matching organizational reality.

The user confirmed (2026-09-20) that independent department management is required. This DEP records the architectural decisions for the separation.

## Decision

### D01 — Opening Balance Storage

**Decision**: Opening balances are stored in independent `AssetOpeningBalanceBatch`/`AssetOpeningBalanceDetail` tables, NOT in `AssetDepreciationRun` with an Opening kind.

**Rationale**: Mixing opening balances with periodic depreciation runs conflates two different operations. Opening balances are a one-time import; depreciation runs are recurring. Independent tables allow separate lifecycle management, independent journal entries, and cleaner audit trails.

**Rejected alternative**: `AssetDepreciationRun` with `RunKind = Opening` (the 063 approach). This was rejected because it couples opening with depreciation, complicates the depreciation run lifecycle, and requires zero-amount schedule lines as a workaround.

### D02 — Independent Department Management

**Decision**: `Asset.DepartmentId` references `OrganizationalUnit` directly and is independent of `EmployeeId`. Transfer rules accept any combination of location/department/employee changes, with explicit "change" flags per field.

**Rationale**: The user confirmed that the actual managing department of an asset can differ from the custodian employee's department. Deriving department from employee does not match organizational reality.

**Rejected alternative**: Deriving `DepartmentId` from `Employee.OrganizationalUnitId`. This was rejected because it does not match the user's confirmed organizational structure.

### D03 — Asset Lifecycle States

**Decision**: `AssetStatus` enum with values `Draft(0)`, `Registered(1)`, `Active(2)`, `UnderMaintenance(3)`, `Disposed(4)`, `WrittenOff(5)`. State transitions:

- `Draft → Registered`: When first source (recognition or opening) is posted.
- `Registered → Active`: When asset is activated with valid readiness date.
- `Active → UnderMaintenance`: Via explicit maintenance command (does NOT stop depreciation).
- `UnderMaintenance → Active`: Via explicit resume command.
- `Active/WrittenOff → Disposed`: Via disposal document (posted through accounting).
- Any → `Draft`: Only via full reversal of the initial source (FR-028).

**Rationale**: The user confirmed that maintenance does not automatically stop depreciation, and disposal requires a posted accounting document. The Draft state after reversal preserves historical facts in the reversal record.

### D04 — Posting Snapshot on JournalEntry

**Decision**: `JournalEntry` gains a `PostingSnapshot` owned value (JSON/owned) containing `SchemaVersion`, `BaseCurrencyId`, `EffectiveDate`, and per-line conversion facts (exchange rate, base amounts). Written atomically with `Posted` status and the completion event.

**Rationale**: Prevents re-resolution of exchange rates for posted entries, ensures each journal entry has a unique source identity (sourceType/sourceId/sourceAttempt/sourceOperation), and avoids relying on `SecurityAuditLog.NewValues` for financial reconstruction.

**Rejected alternatives**:
- Separate provenance table: duplicates journal entry ownership.
- Rebuild from audit log: audit log is not financially dedicated.
- Stored balance table: violates DEP-026/DEP-032 principles.

**Implementation note**: This is the D04/P0 architectural decision required before implementation begins. The PostingSnapshot is an owned value on JournalEntry, not a separate table.

### D05 — Link Existing Journal Entry

**Decision**: `AccountingMode = CreateEntry | LinkExistingEntry` with `AssetAccountingAllocation` tracking allocations. Draft reservations are concurrent-safe and do not exceed the journal entry line's available amount.

**Rationale**: Allows reuse of existing posted journal entries (e.g., from purchasing) without creating duplicate entries. The allocation table prevents double-use of the same line amount.

**Rejected alternatives**:
- Unique index on journal entry line: prevents distributing one line across multiple assets.
- Updating posted line for reservation: violates posted-line immutability.

### D06 — Account Mapping

**Decision**: Asset account and accumulated depreciation account come from `AssetGroup`. An `AccumulatedImpairmentAccountId` is added to `AssetGroup` for opening/disposal impairment entries. The counterpart account for each recognition/improvement is explicitly selected from allowed accounts, not guessed from acquisition type.

**Rationale**: Explicit account selection prevents silent misclassification. The asset group remains the single source for standard accounts, while the user explicitly picks the counterpart.

### D07 — Depreciation Basis

**Decision**: `DepreciationBasisBaseAmount` and `ResidualValueBaseAmount` are snapshots committed at source approval time. They are NOT derived from current asset group rates. Capital improvements are independent depreciable components with their own in-service date, useful life, and residual value.

**Rationale**: Prevents retroactive changes to depreciation when asset group rates change. Each improvement is a separate depreciation component, preserving the historical cost of the original asset.

### D08 — Reversal Rules

**Decision**: No direct modification of posted sources. Reversal is a full, documented reversal through accounting, creating an independent reversal record. After complete reversal of the initial source, the asset returns to `Draft` with no source, and historical facts remain in the reversal record.

**Rationale**: Preserves audit trail integrity. The asset remains visible in historical queries even after reversal. New sources can be registered with independent attempt identities.

### D09 — Identity Rules

**Decision**: `Code` is unique. `AssetTag` and `Barcode` have filtered unique indexes (IS NOT NULL). `SerialNumber` is NOT assumed globally unique across organizations. Empty strings are converted to null before indexing.

**Rationale**: User confirmed that serial numbers may not be globally unique across different organizations/devices, but asset tags and barcodes should be unique within the organization.

### D10 — Deferred Scope

**Decision**: Partial disposal, general asset components (beyond capital improvements), and CIP capitalization are OUT OF SCOPE for this bundle. The existing accounting flow is sufficient; no additional government financial framework was identified.

**Rationale**: User confirmed (2026-09-20) that no additional regulatory framework is required.

## Consequences

### Impact on Existing Specs

| Spec | Impact |
|------|--------|
| DEP-030 (Drop Legacy Tables) | No change; legacy tables already removed |
| DEP-032 (Remove Computed Fields) | Opening balance approach replaced; computed field removal preserved |
| 058 (Asset Module Spec) | Data model updated to reflect separated entities |
| 060 (Asset Transfers) | Transfer rules updated for independent department |
| 061 (Depreciation Rebuild) | Depreciation basis snapshot approach preserved |
| 063 (Opening Assets Import) | **SUPERSEDED** by 064 |

### New Entities

1. `AssetRecognitionDetail` — operational recognition details (1:1 with AssetTransaction of type Recognition)
2. `AssetOpeningBalanceBatch` — independent opening balance batch header
3. `AssetOpeningBalanceDetail` — opening balance per asset
4. `AssetCapitalImprovementDetail` — capital improvement as independent depreciable component
5. `AssetAccountingAllocation` — journal entry line allocation tracking

### Modified Entities

1. `Asset` — remove financial fields, add DepartmentId, InitialEntryMode, controlled Status
2. `AssetTransaction` — add accounting cycle data, attempt tracking, reversal reference
3. `AssetGroup` — add AccumulatedImpairmentAccountId
4. `AssetPhysicalCountDetail` — add department snapshot fields
5. `JournalEntry` — add source identity and PostingSnapshot
6. `DepreciationScheduleLine` — add capital improvement reference and basis snapshots

### Deleted Fields from Asset

- `OriginalValue`, `AcquisitionCost`, `PurchaseDate`, `AcquisitionType` — moved to AssetRecognitionDetail
- `CurrencyId`, `ExchangeRateId` — moved to AssetTransaction (each transaction carries its own currency)
- `LastDepreciationDate` — derived from latest posted depreciation schedule line
- `IsActive` — replaced by Status enum
