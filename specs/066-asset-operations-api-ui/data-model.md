# Data Model — Asset Operations HTTP Contracts

**Feature**: `066-asset-operations-api-ui` | **Date**: 2026-12-04
**Sources**: [spec.md](spec.md), [plan.md](plan.md), [research.md](research.md),
[spec-065 use-case contracts](../../065-asset-operations-redesign/contracts/use-cases.md),
[spec-065 data model](../../065-asset-operations-redesign/data-model.md).

This file defines the **delivery model**: HTTP request/response DTOs, filters, paging,
endpoint-to-use-case mapping, authorization rows, state presentation, and error codes.
Domain entities are unchanged and remain defined by spec 065. Application response records
already defined by spec 065 are reused unchanged; this file names them and adds only the
records the HTTP surface needs.

---

## 1. Serialization conventions

| Concern | Convention |
|---|---|
| JSON | camelCase (ASP.NET Core default) |
| Enums | string names (`JsonStringEnumConverter` is configured in `src/Web/DependencyInjection.cs`) |
| Dates | `DateOnly` as `yyyy-MM-dd`; `DateTimeOffset` as ISO 8601 with offset |
| Optimistic concurrency | `byte[] rowVersion` serialized as a base64 string; every mutating command receives it |
| Money | decimal, base currency unless the DTO explicitly names a source currency; amounts are displayed with the shared money formatter |
| Paging | `PaginatedList<T>` → `{ items, totalCount, page, pageSize, totalPages, hasPreviousPage, hasNextPage }` |
| Lists | page default 20; line pages default 20/50 and clamp 1–200; no total line cap |
| Errors | RFC 9457 `ProblemDetails` with `code`, `traceId`, `errors[]`; validation is `ValidationProblemDetails` keyed by canonical field path |
| Endpoint identity | every route has an explicit `.WithName(...)` |

---

## 2. Enum reference

| Enum | Values used by the contract |
|---|---|
| `AssetOperationType` | `Receipt=1, Registration=2, Transfer=3, Disposal=4, Revaluation=5, Impairment=6, Depreciation=7, Count=8` |
| `AssetOperationStatus` | `Draft, Submitted, Approved, Completed, Cancelled, Reversed` |
| `AssetProcessingStage` | `PostingRequest, JournalConfirmation` |
| `AssetProcessingEffect` | `Recognition, Depreciation, Disposal, Revaluation, Impairment, Reversal` |
| `AssetProcessingState` | `Idle, Pending, NeedsIntervention, Complete` |
| `AssetCountType` | `Comprehensive=0, Partial=1` |
| `AssetCountFoundState` | `NotExamined=0, Found=1, NotFound=2, Unverifiable=3` |
| `AssetReceiptSource` | `InventoryIssue, DirectAcquisition` |
| `AssetRegistrationSource` | `OpeningBalance, Receipt, Count, Direct` (names per domain enum) |
| `AccountingMode` | `CreateEntry, LinkExistingEntry` |
| `AssetImpairmentAction` | `Recognise, Recover` |
| `AssetImpairmentAssessmentBasis` | domain enum values |
| `AssetRevaluationMeasurementBasis` | domain enum values |
| `AssetAccumulatedAmountsTreatment` | domain enum values |
| `AssetDisposalMethod` | domain enum values |
| `AssetCondition` | domain enum values |
| `MissedPeriodsPolicy` | `CurrentPeriodOnly, CatchUp` |
| `AssetDepreciationMethod` | `StraightLine, DecliningBalance, UnitsOfProduction` |
| `AssetProrationConvention` | `None, Daily, Monthly, Yearly` |
| `AssetAllocationRole` | domain enum values |

---

## 3. Shared operation DTOs

### 3.1 Existing response records (reused)

| Record | Used by |
|---|---|
| `OperationByIdResponse` | generic detail header + processing indicator |
| `ProcessingStatusItem` | processing monitor |
| `AssetOperationProcessingStatus` | `{ assetOperationId, stages[], state }` |
| `AssetProcessingStageStatus` | `{ stage, effect, state, outboxMessageId, lastAttemptAt, errorCode, message, traceId, retryCount }` |
| `JournalLinkResponse` / `OperationJournalLinksResponse` | journal links |
| `PaginatedList<T>` | every list query |

### 3.2 New response records

```csharp
// Application/Assets/Operations/Queries/GetAssetOperations
public record AssetOperationListResponse(
    int AssetOperationId,
    string OperationNumber,
    AssetOperationType OperationType,
    AssetOperationStatus Status,
    DateOnly OperationDate,
    int? FiscalPeriodId,
    int? CreatedByUserId,
    string? CreatedByName,
    int? ApprovedByUserId,
    string? ApprovedByName,
    int? OrganizationalUnitId,
    string? OrganizationalUnitName,
    int LineCount,
    bool HasReversal,
    DateTimeOffset? LastModified);

// Application/Assets/Operations/Queries/GetReviewQueue
public record ReviewQueueItemResponse(
    int AssetOperationId,
    string OperationNumber,
    AssetOperationType OperationType,
    AssetOperationStatus Status,
    DateOnly OperationDate,
    int? CreatedByUserId,
    string? CreatedByName,
    DateTimeOffset? SubmittedAt,
    int? OrganizationalUnitId,
    string? OrganizationalUnitName,
    int LineCount);

// Application/Assets/Operations/Queries/GetOperationHistory
public record OperationHistoryItemResponse(
    int Id,
    int ApprovalStep,
    string Action,
    string? Decision,
    int? ApproverUserId,
    string? ApproverName,
    DateTimeOffset? DecisionAt,
    string? RequiredRole,
    string? Reason,
    string? EvaluationSnapshot);

// Application/Assets/Counts/Queries/GetCounts
public record CountListResponse(
    int AssetOperationId,
    string OperationNumber,
    AssetOperationStatus Status,
    DateOnly OperationDate,
    AssetCountType CountType,
    string ResolvedScopeLabel,
    DateTimeOffset SnapshotAt,
    int TotalLines,
    int FoundCount,
    int NotFoundCount,
    int UnverifiableCount,
    int NotExaminedCount,
    DateTimeOffset? ReviewedAt,
    DateTimeOffset? CompletedAt,
    byte[] RowVersion);

// Application/Assets/Depreciation/Queries/GetDepreciationRuns
public record DepreciationRunListResponse(
    int AssetOperationId,
    string OperationNumber,
    AssetOperationStatus Status,
    DateOnly OperationDate,
    int? FiscalPeriodId,
    DateOnly PeriodFrom,
    DateOnly PeriodTo,
    MissedPeriodsPolicy? MissedPeriodsPolicy,
    int ProcessedAssetCount,
    int LineCount,
    decimal TotalAmount,
    byte[] RowVersion);

// Application/Assets/Counts/Commands/ImportCountLines
public record CountImportResult(
    int ProcessedRows,
    int UpdatedLines,
    int CreatedLines,
    byte[] RowVersion);
```

### 3.3 New query filters

```csharp
// Shared list
public record GetAssetOperationsQuery(
    string? Search = null,
    AssetOperationType? Type = null,
    AssetOperationStatus? Status = null,
    DateOnly? FromDate = null,
    DateOnly? ToDate = null,
    int? AssetId = null,
    int? AssetGroupId = null,
    int? OrganizationalUnitId = null,
    int? CreatedById = null,
    int? ApprovedById = null,
    int Page = 1,
    int PageSize = 20);

// Shared review queue
public record GetReviewQueueQuery(
    AssetOperationType? Type = null,
    AssetOperationStatus? Status = AssetOperationStatus.Submitted,
    DateOnly? FromDate = null,
    DateOnly? ToDate = null,
    int? CreatedById = null,
    int? OrganizationalUnitId = null,
    int Page = 1,
    int PageSize = 20);

// Approval history
public record GetOperationHistoryQuery(int AssetOperationId);

// Count list
public record GetCountsQuery(
    string? Search = null,
    AssetOperationStatus? Status = null,
    DateOnly? FromDate = null,
    DateOnly? ToDate = null,
    int Page = 1,
    int PageSize = 20);

// Depreciation run list
public record GetDepreciationRunsQuery(
    string? Search = null,
    AssetOperationStatus? Status = null,
    int? FiscalPeriodId = null,
    DateOnly? FromDate = null,
    DateOnly? ToDate = null,
    int Page = 1,
    int PageSize = 20);

// Count line list (extended)
public record GetCountLinesQuery(
    int AssetOperationId,
    string? Search = null,
    AssetCountFoundState? FoundState = null,
    bool? IsMatch = null,
    int? PhysicalLocationId = null,
    int? AssetId = null,
    int Page = 1,
    int PageSize = 20);

// Processing monitor (extended)
public record GetProcessingStatusQuery(
    bool FailedOnly = true,
    AssetOperationType? Type = null,
    AssetProcessingStage? Stage = null,
    AssetProcessingEffect? Effect = null,
    DateOnly? FromDate = null,
    DateOnly? ToDate = null,
    int Page = 1,
    int PageSize = 20);
```

### 3.4 Authorization and row-filtering model

| Query | Route policy | Row rule |
|---|---|---|
| `GetAssetOperationsQuery` | `AssetOperations.View` | include a row only if caller holds `{row.OperationType}.View` |
| `GetReviewQueueQuery` | `AssetOperations.View` | include a row only if caller holds `{row.OperationType}.Approve` |
| `GetOperationByIdQuery` | `AssetOperations.View` | handler requires `{row.OperationType}.View` |
| `GetOperationJournalLinksQuery` | `AssetOperations.View` | handler requires `{row.OperationType}.View` |
| `GetOperationHistoryQuery` | `AssetOperations.View` | handler requires `{row.OperationType}.View`; history is for that operation only |
| `GetProcessingStatusQuery` | `AssetOperations.ReDriveProcessing` | no per-type widening; the monitor is an operator screen |
| `GetCountsQuery` | `AssetCounts.View` | type is fixed |
| `GetDepreciationRunsQuery` | `AssetDepreciation.View` | type is fixed |
| every type-specific route | exact `{Type}.{Action}` | handler re-checks the loaded operation's real type |

Permissions are resolved per request and cached in a small dictionary keyed by
`AssetOperationType`; a failed permission lookup excludes the row (fail closed).

---

## 4. Request DTOs

Existing receipt DTOs (`CreateReceiptRequest`, `AddReceiptLineRequest`,
`RecordInspectionRequest`, `ExecuteReceiptRequest`) are reused. New request records follow
the same "route request → `ToCommand()`" pattern and parse string enums only where the
existing endpoint style already does so.

### 4.1 Shared lifecycle bodies

```csharp
public record SubmitOperationRequest(byte[] RowVersion);
public record ApproveOperationRequest(byte[] RowVersion, string? Comments);
public record ReturnOperationRequest(byte[] RowVersion, string Reason);
public record CancelOperationRequest(byte[] RowVersion, string Reason);
public record ReverseOperationRequest(byte[] RowVersion, DateOnly EffectiveDate, string Reason);
```

All are accepted by every type group's lifecycle route and forwarded to the existing
generic command. `rowVersion` is mandatory and validated non-empty.

### 4.2 Registration

```csharp
public record CreateRegistrationRequest(
    DateOnly OperationDate,
    AssetRegistrationSource SourceType,
    AccountingMode AccountingMode,
    int? CounterAccountId,
    string? DocumentNumber,
    string? Notes);

public record AddRegistrationLineRequest(
    int? AssetId,
    int? SourceAssetReceiptLineId,
    int? SourceCountLineId,
    int? AssetGroupId,
    AssetAcquisitionType AcquisitionType,
    DateOnly? AcquisitionDate,
    int? SourcePartyId,
    string? DocumentNumber,
    decimal? PurchaseCost,
    decimal AdditionalCosts,
    decimal? MeasurementAmount,
    decimal AccumulatedDepreciation,
    decimal AccumulatedImpairment,
    decimal? ResidualValueBaseAmount,
    DateOnly? AvailableForUseDate,
    string? Notes);

public record AllocateEntryLineRequest(
    long JournalEntryLineId,
    AssetAllocationRole AllocationRole,
    decimal AllocatedBaseAmount);
```

`AllocateEntryLineRequest` is mapped to `AllocateExistingEntryLineCommand` with the
registration-line id supplied by the route (`POST /api/AssetRegistrations/lines/{lineId}/allocations`).

`MeasurementAmount` is labelled «مبلغ التقييم» in the UI: the first-recognition amount of an
asset acquired without a purchase price (grant, transfer, inherited/opening, self-constructed),
from an approved document, valuation or construction cost. It is the alternative to the cost
path, not a revaluation measurement basis. See DEP-041 for the concept and terminology decision. DEP-042 makes `AcquisitionType` select the path: `Purchase` derives the cost facts on the server, other types take «مبلغ التقييم» from the user.

### 4.3 Transfer

```csharp
public record TransferDestinationRequest(bool IsSpecified, int? Value);
public record TransferLineRequest(
    int AssetId,
    TransferDestinationRequest ToLocation,
    TransferDestinationRequest ToEmployee,
    TransferDestinationRequest ToDepartment,
    string? Notes);

public record CreateTransferRequest(
    IReadOnlyList<TransferLineRequest> Lines,
    DateOnly? OperationDate = null,
    string? Reason = null,
    string? Notes = null);

public record UpdateTransferRequest(
    IReadOnlyList<TransferLineRequest> Lines,
    byte[] RowVersion,
    DateOnly? OperationDate = null,
    string? Reason = null,
    string? Notes = null);
```

`TransferDestinationRequest` mirrors the domain tri-state: `IsSpecified=false` means
"keep", `IsSpecified=true, Value=null` means "clear", `IsSpecified=true, Value=n` means
"set".

### 4.4 Disposal

```csharp
public record DisposalLineRequest(
    int AssetId,
    AssetDisposalMethod DisposalMethod,
    decimal? SaleProceeds = null,
    int? SaleCurrencyId = null,
    decimal? ExchangeRateToBase = null,
    decimal DisposalCostBase = 0m,
    int? RecipientPartyId = null,
    string? ExclusionDocumentReference = null,
    string? Notes = null);

public record CreateDisposalRequest(
    string DecisionReference,
    IReadOnlyList<DisposalLineRequest>? Lines,
    DateOnly? OperationDate = null,
    string? Reason = null,
    string? Notes = null);
```

### 4.5 Revaluation

```csharp
public record CreateRevaluationRequest(
    int AssetGroupId,
    AssetRevaluationMeasurementBasis MeasurementBasis,
    AssetAccumulatedAmountsTreatment AccumulatedAmountsTreatment,
    string AppraiserName,
    string ReportNumber,
    DateOnly ReportDate,
    DateOnly? OperationDate = null);

public record AddRevaluationLineRequest(
    int AssetId,
    decimal NewGrossAmount,
    decimal NewAccumulatedDepreciation,
    decimal NewAccumulatedImpairment,
    decimal NewBookValue,
    string? Notes = null);
```

### 4.6 Impairment

```csharp
public record CreateImpairmentRequest(
    AssetImpairmentAction ImpairmentAction,
    AssetImpairmentAssessmentBasis AssessmentBasis,
    string AssessorName,
    string ReportNumber,
    DateOnly ReportDate,
    DateOnly? OperationDate = null);

public record AddImpairmentLineRequest(
    int AssetId,
    decimal Amount,
    decimal RecoverableAmount,
    decimal? RecoveryCeiling,
    string Reason,
    string? Notes = null);
```

### 4.7 Depreciation

```csharp
public record DepreciationUnitsRequest(int AssetId, decimal UnitsUsed, decimal RemainingUnitsBefore);

public record RunDepreciationRequest(
    int? AssetOperationId,
    DateOnly PeriodFrom,
    DateOnly PeriodTo,
    MissedPeriodsPolicy? MissedPeriodsPolicy = null,
    int? AssetGroupId = null,
    IReadOnlyList<DepreciationUnitsRequest>? Units = null,
    int BatchSize = 1000);

public record PreviewDepreciationRequest(
    DateOnly PeriodFrom,
    DateOnly PeriodTo,
    MissedPeriodsPolicy? MissedPeriodsPolicy = null,
    int? AssetGroupId = null,
    IReadOnlyList<DepreciationUnitsRequest>? Units = null);
```

### 4.8 Count

```csharp
public record StartCountRequest(
    DateOnly OperationDate,
    AssetCountType CountType,
    int? LocationId = null,
    int? DepartmentId = null,
    string? Notes = null);

public record RecordCountLineRequest(
    int? AssetId,
    string? UnregisteredDescription,
    string? ObservedSerialNumber,
    int? PhysicalLocationId,
    int? PhysicalEmployeeId,
    int? PhysicalDepartmentId,
    AssetCondition? PhysicalCondition,
    AssetCountFoundState FoundState,
    string? DiscrepancyNotes);

public record UpdateCountLineRequest(
    byte[] RowVersion,
    string? UnregisteredDescription,
    string? ObservedSerialNumber,
    int? PhysicalLocationId,
    int? PhysicalEmployeeId,
    int? PhysicalDepartmentId,
    AssetCondition? PhysicalCondition,
    AssetCountFoundState FoundState,
    string? DiscrepancyNotes);

public record ReviewCountRequest(byte[] RowVersion);
public record CompleteCountRequest(byte[] RowVersion);
```

`DELETE /api/AssetCounts/{id}/lines/{lineId}` accepts `rowVersion` as a base64 query
parameter and maps it to `DeleteCountLineCommand(AssetOperationId, LineId, RowVersion)`.

### 4.9 Count import

`POST /api/AssetCounts/{id}/lines/import` is `multipart/form-data` with one `file` part.
Web enforces:

- file present and non-empty;
- extension `.xlsx`;
- ≤ 5 MB (413 or 400 `Request.ValidationFailed` with a field error);
- ≤ 1,000 data rows (400 `Request.ValidationFailed`).

The command is:

```csharp
public record ImportCountLinesCommand(
    int AssetOperationId,
    byte[] Content,
    string FileName) : IRequest<Result<CountImportResult>>;
```

Spreadsheet columns (header row required, case-insensitive):

| Column | Type | Rule |
|---|---|---|
| `LineNumber` | int? | blank = new line; present = existing generated line |
| `AssetCode` | string? | informational for existing lines; resolved for new registered lines |
| `UnregisteredDescription` | string? | required for a new unregistered line |
| `ObservedSerialNumber` | string? | optional |
| `PhysicalLocationId` | int? | required for a new unregistered line |
| `PhysicalEmployeeId` | int? | optional |
| `PhysicalDepartmentId` | int? | optional |
| `PhysicalCondition` | enum string? | optional |
| `FoundState` | enum string | required |
| `DiscrepancyNotes` | string? | optional |
| `RowVersion` | base64 string? | required when `LineNumber` is present |

Row-error keys: `rows.{index}.{field}` (for example
`rows.3.physicalLocationId`). The index is the data-row order in the sheet, starting at 0.
`FieldPathCanonicalizer` normalizes the key. The response is a `ValidationProblemDetails`
dictionary; nothing is saved when any row fails.

---

## 5. Endpoint-to-use-case mapping

Every route below calls an existing or newly added Application use case. The route handler
contains no business rule.

### 5.1 `/api/AssetOperations` (shared)

| Method | Path | Policy | Use case | Success |
|---|---|---|---|---|
| GET | `/` | `AssetOperations.View` | `GetAssetOperationsQuery` | 200 `PaginatedList<AssetOperationListResponse>` |
| GET | `/review-queue` | `AssetOperations.View` | `GetReviewQueueQuery` | 200 `PaginatedList<ReviewQueueItemResponse>` |
| GET | `/processing` | `AssetOperations.ReDriveProcessing` | `GetProcessingStatusQuery` | 200 `PaginatedList<ProcessingStatusItem>` |
| GET | `/{id:int}` | `AssetOperations.View` | `GetOperationByIdQuery` | 200 `OperationByIdResponse` |
| GET | `/{id:int}/journal-links` | `AssetOperations.View` | `GetOperationJournalLinksQuery` | 200 `OperationJournalLinksResponse` |
| GET | `/{id:int}/history` | `AssetOperations.View` | `GetOperationHistoryQuery` | 200 `IReadOnlyList<OperationHistoryItemResponse>` |
| POST | `/{id:int}/processing/redrive` | `AssetOperations.ReDriveProcessing` | `ReDriveOperationProcessingCommand` | 200 `Result` |

### 5.2 `/api/AssetReceipts`

| Method | Path | Policy | Use case |
|---|---|---|---|
| GET | `/` | `AssetReceipts.View` | `GetReceiptsQuery` |
| GET | `/{id:int}` | `AssetReceipts.View` | `GetReceiptByIdQuery` |
| GET | `/{id:int}/processing-status` | `AssetReceipts.View` | `GetReceiptProcessingStatusQuery` |
| POST | `/` | `AssetReceipts.Prepare` | `CreateReceiptCommand` |
| POST | `/{id:int}/lines` | `AssetReceipts.Prepare` | `AddReceiptLineCommand` |
| POST | `/{id:int}/lines/{lineId:int}/inspection` | `AssetReceipts.Inspect` | `RecordInspectionCommand` |
| POST | `/{id:int}/submit` | `AssetReceipts.Submit` | `SubmitOperationCommand` |
| POST | `/{id:int}/approve` | `AssetReceipts.Approve` | `ApproveOperationCommand` |
| POST | `/{id:int}/return` | `AssetReceipts.ReturnForCorrection` | `ReturnOperationForCorrectionCommand` |
| POST | `/{id:int}/cancel` | `AssetReceipts.Cancel` | `CancelOperationCommand` |
| POST | `/{id:int}/reverse` | `AssetReceipts.Reverse` | `ReverseOperationCommand` |
| POST | `/{id:int}/execute` | `AssetReceipts.Execute` | `ExecuteReceiptCommand` |

### 5.3 `/api/AssetRegistrations`

| Method | Path | Policy | Use case |
|---|---|---|---|
| GET | `/` | `AssetRegistrations.View` | `GetRegistrationsQuery` |
| GET | `/{id:int}` | `AssetRegistrations.View` | `GetRegistrationByIdQuery` |
| POST | `/` | `AssetRegistrations.Prepare` | `CreateRegistrationCommand` |
| POST | `/{id:int}/lines` | `AssetRegistrations.Prepare` | `AddRegistrationLineCommand` |
| POST | `/lines/{lineId:int}/allocations` | `AssetRegistrations.Approve` | `AllocateExistingEntryLineCommand` |
| POST | `/{id:int}/submit` | `AssetRegistrations.Submit` | `SubmitOperationCommand` |
| POST | `/{id:int}/approve` | `AssetRegistrations.Approve` | `ApproveOperationCommand` |
| POST | `/{id:int}/return` | `AssetRegistrations.ReturnForCorrection` | `ReturnOperationForCorrectionCommand` |
| POST | `/{id:int}/cancel` | `AssetRegistrations.Cancel` | `CancelOperationCommand` |
| POST | `/{id:int}/reverse` | `AssetRegistrations.Reverse` | `ReverseOperationCommand` |
| POST | `/{id:int}/execute` | `AssetRegistrations.Execute` | `ExecuteRegistrationCommand` |

### 5.4 `/api/AssetTransfers`

| Method | Path | Policy | Use case |
|---|---|---|---|
| GET | `/` | `AssetTransfers.View` | `GetTransfersQuery` |
| GET | `/{id:int}` | `AssetTransfers.View` | `GetTransferQuery` |
| POST | `/` | `AssetTransfers.Prepare` | `CreateTransferCommand` |
| PUT | `/{id:int}` | `AssetTransfers.Prepare` | `UpdateTransferCommand` |
| POST | `/{id:int}/submit` | `AssetTransfers.Submit` | `SubmitOperationCommand` |
| POST | `/{id:int}/approve` | `AssetTransfers.Approve` | `ApproveOperationCommand` |
| POST | `/{id:int}/return` | `AssetTransfers.ReturnForCorrection` | `ReturnOperationForCorrectionCommand` |
| POST | `/{id:int}/cancel` | `AssetTransfers.Cancel` | `CancelOperationCommand` |
| POST | `/{id:int}/reverse` | `AssetTransfers.Reverse` | `ReverseOperationCommand` |
| POST | `/{id:int}/execute` | `AssetTransfers.Execute` | `ExecuteTransferCommand` |

### 5.5 `/api/AssetDisposals`

| Method | Path | Policy | Use case |
|---|---|---|---|
| GET | `/` | `AssetDisposals.View` | `GetDisposalsQuery` |
| GET | `/{id:int}` | `AssetDisposals.View` | `GetDisposalQuery` |
| POST | `/` | `AssetDisposals.Prepare` | `CreateDisposalCommand` |
| POST | `/{id:int}/submit` | `AssetDisposals.Submit` | `SubmitOperationCommand` |
| POST | `/{id:int}/approve` | `AssetDisposals.Approve` | `ApproveOperationCommand` |
| POST | `/{id:int}/return` | `AssetDisposals.ReturnForCorrection` | `ReturnOperationForCorrectionCommand` |
| POST | `/{id:int}/cancel` | `AssetDisposals.Cancel` | `CancelOperationCommand` |
| POST | `/{id:int}/reverse` | `AssetDisposals.Reverse` | `ReverseOperationCommand` |
| POST | `/{id:int}/execute` | `AssetDisposals.Execute` | `ExecuteDisposalCommand` |

### 5.6 `/api/AssetRevaluations`

| Method | Path | Policy | Use case |
|---|---|---|---|
| GET | `/` | `AssetRevaluations.View` | `GetRevaluationsQuery` |
| GET | `/{id:int}` | `AssetRevaluations.View` | `GetRevaluationQuery` |
| POST | `/` | `AssetRevaluations.Prepare` | `CreateRevaluationCommand` |
| POST | `/{id:int}/lines` | `AssetRevaluations.Prepare` | `AddRevaluationLineCommand` |
| POST | `/{id:int}/submit` | `AssetRevaluations.Submit` | `SubmitOperationCommand` |
| POST | `/{id:int}/approve` | `AssetRevaluations.Approve` | `ApproveOperationCommand` |
| POST | `/{id:int}/return` | `AssetRevaluations.ReturnForCorrection` | `ReturnOperationForCorrectionCommand` |
| POST | `/{id:int}/cancel` | `AssetRevaluations.Cancel` | `CancelOperationCommand` |
| POST | `/{id:int}/reverse` | `AssetRevaluations.Reverse` | `ReverseOperationCommand` |
| POST | `/{id:int}/execute` | `AssetRevaluations.Execute` | `ExecuteRevaluationCommand` |

### 5.7 `/api/AssetImpairments`

| Method | Path | Policy | Use case |
|---|---|---|---|
| GET | `/` | `AssetImpairments.View` | `GetImpairmentsQuery` |
| GET | `/{id:int}` | `AssetImpairments.View` | `GetImpairmentQuery` |
| POST | `/` | `AssetImpairments.Prepare` | `CreateImpairmentCommand` |
| POST | `/{id:int}/lines` | `AssetImpairments.Prepare` | `AddImpairmentLineCommand` |
| POST | `/{id:int}/submit` | `AssetImpairments.Submit` | `SubmitOperationCommand` |
| POST | `/{id:int}/approve` | `AssetImpairments.Approve` | `ApproveOperationCommand` |
| POST | `/{id:int}/return` | `AssetImpairments.ReturnForCorrection` | `ReturnOperationForCorrectionCommand` |
| POST | `/{id:int}/cancel` | `AssetImpairments.Cancel` | `CancelOperationCommand` |
| POST | `/{id:int}/reverse` | `AssetImpairments.Reverse` | `ReverseOperationCommand` |
| POST | `/{id:int}/execute` | `AssetImpairments.Execute` | `ExecuteImpairmentCommand` |

### 5.8 `/api/AssetDepreciation`

| Method | Path | Policy | Use case |
|---|---|---|---|
| GET | `/` | `AssetDepreciation.View` | `GetDepreciationRunsQuery` |
| GET | `/{id:int}` | `AssetDepreciation.View` | `GetDepreciationRunQuery` |
| GET | `/{id:int}/lines` | `AssetDepreciation.View` | `GetDepreciationLinesQuery` |
| GET | `/schedules/asset/{assetId:int}` | `AssetDepreciation.View` | `GetDepreciationScheduleQuery` |
| POST | `/` | `AssetDepreciation.Run` | `RunDepreciationCommand` |
| POST | `/preview` | `AssetDepreciation.Run` | `PreviewDepreciationCommand` |
| POST | `/{id:int}/submit` | `AssetDepreciation.Submit` | `SubmitOperationCommand` |
| POST | `/{id:int}/approve` | `AssetDepreciation.Approve` | `ApproveOperationCommand` |
| POST | `/{id:int}/return` | `AssetDepreciation.ReturnForCorrection` | `ReturnOperationForCorrectionCommand` |
| POST | `/{id:int}/cancel` | `AssetDepreciation.Cancel` | `CancelOperationCommand` |
| POST | `/{id:int}/reverse` | `AssetDepreciation.Reverse` | `ReverseOperationCommand` |
| POST | `/{id:int}/execute` | `AssetDepreciation.Post` | `PostDepreciationCommand` |

`AssetDepreciation.Execute` remains declared but is not used by this route (D11).

### 5.9 `/api/AssetCounts`

| Method | Path | Policy | Use case |
|---|---|---|---|
| GET | `/` | `AssetCounts.View` | `GetCountsQuery` |
| GET | `/{id:int}` | `AssetCounts.View` | `GetCountByIdQuery` |
| GET | `/{id:int}/lines` | `AssetCounts.View` | `GetCountLinesQuery` |
| GET | `/lines/import-template` | `AssetCounts.Prepare` | template bytes (Infrastructure parser header) |
| POST | `/` | `AssetCounts.Prepare` | `StartCountCommand` |
| POST | `/{id:int}/lines` | `AssetCounts.Prepare` | `RecordCountLineCommand` |
| POST | `/{id:int}/lines/import` | `AssetCounts.Prepare` | `ImportCountLinesCommand` |
| PUT | `/{id:int}/lines/{lineId:int}` | `AssetCounts.Prepare` | `UpdateCountLineCommand` |
| DELETE | `/{id:int}/lines/{lineId:int}` | `AssetCounts.Prepare` | `DeleteCountLineCommand` |
| POST | `/{id:int}/review` | `AssetCounts.Review` | `ReviewCountCommand` |
| POST | `/{id:int}/submit` | `AssetCounts.Submit` | `SubmitOperationCommand` |
| POST | `/{id:int}/approve` | `AssetCounts.Approve` | `ApproveOperationCommand` |
| POST | `/{id:int}/return` | `AssetCounts.ReturnForCorrection` | `ReturnOperationForCorrectionCommand` |
| POST | `/{id:int}/cancel` | `AssetCounts.Cancel` | `CancelOperationCommand` |
| POST | `/{id:int}/reverse` | `AssetCounts.Reverse` | `ReverseOperationCommand` |
| POST | `/{id:int}/execute` | `AssetCounts.Execute` | `CompleteCountCommand` |

---

## 6. State model

### 6.1 Document lifecycle

```text
Draft ──submit──▶ Submitted ──approve──▶ Approved ──execute──▶ (Completed after confirmations)
  ▲                    │                     │
  └──return(reason)────┘                     ├──cancel(reason)──▶ Cancelled
                                             └──(no execution)──▶ Cancelled
Completed ──reverse(reason)──▶ new linked operation; original stays Completed*/
```

`Reversed` is a terminal display status for an original that has a reversal operation;
the original row remains visible. The server guards every edge; the UI only reflects the
current status and permission.

### 6.2 Processing presentation

| Processing state | Document status | UI indicator | Arabic label | Action |
|---|---|---|---|---|
| `Idle` | Draft/Submitted/Approved before execute | `inactive` | لا يوجد ترحيل | none |
| `Pending` | Approved after execute | `pending` | بانتظار الترحيل | none; poll detail |
| `NeedsIntervention` | Approved after execute | `closed` | فشل الترحيل — يحتاج تدخلاً | re-drive if permitted |
| `Complete` | Completed | `approved` | تم الترحيل | none |

A stage row shows stage, effect, state, `lastAttemptAt`, `errorCode`, Arabic `message`,
`traceId`, and `retryCount`. Raw exception text is never included. A failed confirmation
overrides a processed request. Partial multi-effect confirmation shows `Pending`, never
`Complete`.

---

## 7. Error codes used by this surface

All codes already exist in `ErrorCodes.Assets` unless marked *new*.

| Area | Codes |
|---|---|
| Shared lifecycle | `OperationNotSubmittable`, `OperationHasNoLines`, `CorrectionReasonRequired`, `OperationNotCancellable`, `OperationPostingInProgress`, `OperationAlreadyReversed`, `ReversalNotAllowed`, `CannotReverseReversal`, `OperationCancelled`, `OperationContentLocked`, `OperationImmutable`, `SourceNoLongerValid`, `PeriodLocked` |
| Processing | `OutboxMessageNotFound`, `OutboxMessageAmbiguous`, `OperationNotBlocked` |
| Receipt | `ReceiptLocationRequired`, `ReceiptEmployeeRequired`, `ReceiptPurchaseOrderRequired`, `ReceiptLineSourceRequired`, `ReceiptLineSourceConflicted`, `ReceiptSourceInvalid`, `ReceiptSourceReversed`, `ReceiptSourceNotAssetDirected`, `ReceiptSourceItemMismatch`, `ReceiptQuantityExceeded`, `ReceiptLineNotInspected`, `ReceiptLineAlreadyAccepted`, `InspectionRejectionReasonRequired` |
| Registration | `RegistrationOpeningBalancesNotAllowed`, `RegistrationSourceMismatch`, `RegistrationCounterAccountRequired`, `RegistrationDocumentRequired`, `RecognitionAlreadyExists`, `CountSourceNotCompleted`, `CountSourceNotReviewed`, `CountSourceInvalid`, `CountLineAlreadyRegistered`, `ExchangeRateRequired`, `ExchangeRateMissing`, `AllocationFieldsRequired`, `AllocationRoleMismatch`, `AllocationExceedsAvailableAmount`, `AllocationShareNotReversible` |
| Transfer | `TransferNoDimensionChanged`, `TransferSourceStateMismatch`, `TransferNotAnAdministrativeCustodyChange` |
| Disposal | `DisposalDecisionReferenceRequired`, `DisposalMustBeWholeAsset`, `DisposalDepreciationNotAccrued`, `DisposalCostDeductedTwice`, `DisposalSaleCurrencyRequired`, `DisposalExchangeRateRequired` |
| Revaluation | `RevaluationReportRequired`, `RevaluationPolicyNotConfigured`, `RevaluationAssetGroupMismatch`, `RevaluationBookValueMismatch`, `RevaluationAmountMismatch` |
| Impairment | `ImpairmentRecoveryCeilingRequired`, `ImpairmentReasonRequired`, `ImpairmentCarryingAmountNegative`, `ImpairmentRecoveryExceedsCeiling` |
| Depreciation | `DepreciationPeriodInvalid`, `DepreciationOverlappingPeriod`, `DepreciationExceedsBalance`, `DepreciationMethodInputMissing`, `DepreciationAlreadyPosted` |
| Count | `CountScopeRequired`, `CountSourceInvalid`, `CountAssetAlreadyCounted`, `CountUnregisteredItemNeedsDescription`, `CountUnregisteredItemNeedsLocation`, `CountAlreadyCompleted`, `CountAlreadyReviewed`, `CountReviewRequired`, `CountHasUncountedLines`, `CountNotFound`, `CountLineNotFound`, `CountSettlementMustReferenceCount` |
| Import *new* | `CountImportFileRequired`, `CountImportFileTooLarge`, `CountImportTooManyRows`, `CountImportTemplateInvalid` — add under `Assets` and mirror the Arabic messages in `docs/error-handling.md` when implemented |
| Generic | `Request.ValidationFailed`, `Request.Forbidden`, `Request.NotFound`, `Request.ConcurrencyConflict`, `Request.InternalError` |

HTTP mapping: Validation/BusinessRule 400, Authorization 403 (401 anonymous), NotFound 404,
Conflict 409, Internal 500. 429/503 are delivered by existing middleware and are unchanged.

---

## 8. Validation and limits

| Rule | Value |
|---|---|
| List page size | 1–100 (default 20) |
| Line page size | 1–200 (default 20 or 50 per query) |
| Import file size | ≤ 5 MB |
| Import data rows | ≤ 1,000 per batch |
| Total operation/count lines | uncapped |
| `rowVersion` | mandatory on every mutating request; base64 |
| Date range | `fromDate <= toDate`; violation is a field error |
| Search | trimmed; blank is treated as absent |
| Count import | all-or-nothing; completed count rejects the batch |
| Asset/group filters | server-side; no client-side full-set load |

---

## 9. Frontend shared types

The generated `@/web-api-client` owns the transport types. Feature-local `shared/types.ts`
files may add view-only types (for example a composed page model) but must not restate a
server DTO field with a different shape. The canonical status and processing presentation
maps live in `src/Web/ClientApp/src/features/assets/shared/status.ts`; count and
depreciation features import from there rather than keeping local copies.
