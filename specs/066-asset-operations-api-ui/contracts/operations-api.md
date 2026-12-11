# Contract — Asset Operations HTTP API

**Feature**: `066-asset-operations-api-ui` | **Date**: 2026-12-04
**Status**: Phase 1 contract (authoritative for implementation)
**OpenAPI source of truth**: `src/Web/wwwroot/openapi/v1.json` (generated), consumed by
`src/Web/ClientApp/src/web-api-client.ts` (generated, committed).

This contract publishes the eight asset-operation families redesigned by spec 065. It is
additive to the existing `/api/Assets`, `/api/AssetGroups`, `/api/AssetAttributes`, and
`/api/AssetReceipts` surface; the legacy operation endpoints were removed under DEP-034
and are not restored.

---

## 1. Conventions

### 1.1 Base and authentication

- Base path: `/api`
- All routes require an authenticated bearer token.
- Every route declares a named permission policy. `AuthorizationStartupValidator` fails
  startup if a route is missing one.
- The server is the sole authority. A hidden or disabled control is not authorization.

### 1.2 Headers

| Header | Direction | Meaning |
|---|---|---|
| `Authorization: Bearer <token>` | request | required |
| `Content-Type: application/json` | request | JSON bodies |
| `Content-Type: multipart/form-data` | request | count import only |
| `Content-Type: application/json` | response | success and problem details |
| `Content-Type: application/vnd.openxmlformats-officedocument.spreadsheetml.sheet` | response | import template |

### 1.3 JSON conventions

- camelCase properties.
- Enums are strings (`Draft`, `Receipt`, `Found`, …).
- `DateOnly` is `yyyy-MM-dd`; `DateTimeOffset` is ISO 8601 with offset.
- `rowVersion` is a base64 string. It is mandatory on every mutating request.
- Money is decimal; base-currency amounts are labelled by the DTO or the UI.
- Unknown JSON properties are rejected by model binding where the endpoint uses a record;
  clients must send the documented shape.

### 1.4 Paging

Every list returns:

```json
{
  "items": [],
  "totalCount": 0,
  "page": 1,
  "pageSize": 20,
  "totalPages": 0,
  "hasPreviousPage": false,
  "hasNextPage": false
}
```

Page defaults to 1; list page size defaults to 20 and is clamped to 1–100; line page size
defaults to 20 or 50 and is clamped to 1–200. The server never loads the full line set to
simulate paging. There is no total-line cap.

### 1.5 Success responses

| Use case result | HTTP | Body |
|---|---|---|
| `Result.Success()` | 200 | empty or the documented body |
| `Result<T>.Success(value)` | 200 | `value` |
| created aggregate | 201 | new id, `Location` header |
| delete | 204 | empty |

### 1.6 Failure contract

All expected failures use RFC 9457 problem details:

```json
{
  "type": "about:blank",
  "title": "طلب غير صالح",
  "status": 400,
  "detail": "…Arabic message…",
  "instance": "/api/AssetOperations",
  "code": "Assets.OperationHasNoLines",
  "traceId": "0HN…",
  "errors": ["…"]
}
```

Validation failures use `ValidationProblemDetails`:

```json
{
  "type": "about:blank",
  "title": "بيانات غير صالحة",
  "status": 400,
  "detail": "أحد الحقول غير صالح. يرجى تصحيح البيانات المدخلة.",
  "instance": "/api/AssetCounts/12/lines/import",
  "code": "Request.ValidationFailed",
  "traceId": "0HN…",
  "errors": {
    "rows.3.physicalLocationId": ["الموقع الفعلي مطلوب للصنف غير المسجل"]
  }
}
```

Status mapping:

| Category | HTTP |
|---|---|
| Validation | 400 |
| Business rule | 400 |
| Authorization (unauthenticated) | 401 |
| Authorization (authenticated, denied) | 403 |
| Not found | 404 |
| Conflict (stale version, race loser) | 409 |
| Rate limited | 429 |
| Internal fault | 500 |
| Temporary unavailability | 503 |

Raw exception text, SQL, stack traces, and infrastructure detail never appear in a
response. The `traceId` connects the response to server diagnostics.

---

## 2. Shared operation routes — `/api/AssetOperations`

Permission codes: `AssetOperations.View`, `AssetOperations.ReDriveProcessing` (DEP-036).

### 2.1 `GET /api/AssetOperations` — shared list

Policy `AssetOperations.View`. Returns only rows whose `{OperationType}.View` the caller
holds; filtering is server-side and fails closed.

Query parameters:

| Name | Type | Notes |
|---|---|---|
| `search` | string? | operation number, reason, or notes |
| `type` | string? | `Receipt` … `Count` |
| `status` | string? | `Draft` … `Reversed` |
| `fromDate`, `toDate` | date? | operation date inclusive |
| `assetId` | int? | operations with a line citing the asset |
| `assetGroupId` | int? | operations with a line whose asset belongs to the group |
| `organizationalUnitId` | int? | creator's `User.DepartmentId` |
| `createdById` | int? | creator user id |
| `approvedById` | int? | approver user id |
| `page`, `pageSize` | int | paging |

Default sort: newest `operationDate` first, then `assetOperationId` descending.

```json
{
  "items": [
    {
      "assetOperationId": 42,
      "operationNumber": "ASOP-000042",
      "operationType": "Transfer",
      "status": "Approved",
      "operationDate": "2026-12-01",
      "fiscalPeriodId": 12,
      "createdByUserId": 7,
      "createdByName": "ahmed",
      "approvedByUserId": 9,
      "approvedByName": "mona",
      "organizationalUnitId": 3,
      "organizationalUnitName": "إدارة الأصول",
      "lineCount": 2,
      "hasReversal": false,
      "lastModified": "2026-12-02T09:15:00+00:00"
    }
  ],
  "totalCount": 1,
  "page": 1,
  "pageSize": 20,
  "totalPages": 1,
  "hasPreviousPage": false,
  "hasNextPage": false
}
```

### 2.2 `GET /api/AssetOperations/review-queue` — shared review queue

Policy `AssetOperations.View`. Returns submitted operations whose `{OperationType}.Approve`
the caller holds. `status` defaults to `Submitted`. Filters: `type`, `status`, `fromDate`,
`toDate`, `createdById`, `organizationalUnitId`, `page`, `pageSize`. Default sort: oldest
submission first, then operation id.

```json
{
  "items": [
    {
      "assetOperationId": 42,
      "operationNumber": "ASOP-000042",
      "operationType": "Transfer",
      "status": "Submitted",
      "operationDate": "2026-12-01",
      "createdByUserId": 7,
      "createdByName": "ahmed",
      "submittedAt": "2026-12-02T08:00:00+00:00",
      "organizationalUnitId": 3,
      "organizationalUnitName": "إدارة الأصول",
      "lineCount": 2
    }
  ],
  "totalCount": 1,
  "page": 1,
  "pageSize": 20,
  "totalPages": 1,
  "hasPreviousPage": false,
  "hasNextPage": false
}
```

`totalCount` is the visible awaiting-decision count for the caller's permitted types.

### 2.3 `GET /api/AssetOperations/processing` — processing monitor

Policy `AssetOperations.ReDriveProcessing`. Defaults to **failed items only**
(`failedOnly=true`), ordered by the oldest failed attempt first. Filters: `failedOnly`,
`type`, `stage`, `effect`, `fromDate`, `toDate`, `page`, `pageSize`.

```json
{
  "items": [
    {
      "assetOperationId": 51,
      "operationNumber": "ASOP-000051",
      "operationType": "Disposal",
      "status": "Approved",
      "executedAt": "2026-12-02T10:00:00+00:00",
      "processing": {
        "assetOperationId": 51,
        "state": "NeedsIntervention",
        "stages": [
          {
            "stage": "JournalConfirmation",
            "effect": "Disposal",
            "state": "NeedsIntervention",
            "outboxMessageId": 901,
            "lastAttemptAt": "2026-12-02T10:00:20+00:00",
            "errorCode": "Accounting.PeriodClosed",
            "message": "الفترة المحاسبية مغلقة؛ لا يمكن تأكيد ترحيل العملية.",
            "traceId": "901",
            "retryCount": 5
          }
        ]
      }
    }
  ],
  "totalCount": 1,
  "page": 1,
  "pageSize": 20,
  "totalPages": 1,
  "hasPreviousPage": false,
  "hasNextPage": false
}
```

No raw exception text is returned. `state` is one of `Idle | Pending | NeedsIntervention |
Complete`; `message` is safe Arabic; `traceId` equals the message id used in diagnostics.

### 2.4 `GET /api/AssetOperations/{id}` — generic detail header

Policy `AssetOperations.View`; the handler additionally requires the loaded operation's
`{Type}.View`.

```json
{
  "assetOperationId": 42,
  "operationNumber": "ASOP-000042",
  "operationType": "Transfer",
  "status": "Approved",
  "operationDate": "2026-12-01",
  "fiscalPeriodId": 12,
  "approvedAt": "2026-12-01T12:00:00+00:00",
  "executedAt": null,
  "processing": {
    "assetOperationId": 42,
    "state": "Idle",
    "stages": []
  }
}
```

`404 Assets.NotFound` when the operation does not exist; `403 Request.Forbidden` when the
caller lacks the type's `View`.

### 2.5 `GET /api/AssetOperations/{id}/journal-links`

Policy `AssetOperations.View`; handler requires `{Type}.View`.

```json
{
  "assetOperationId": 42,
  "links": [
    {
      "id": 12,
      "assetOperationId": 42,
      "journalEntryId": 300,
      "entryNumber": "JE-000300",
      "entryStatus": "Posted",
      "linkPurpose": "ProducedEntry",
      "journalEntryType": "Recognition",
      "journalEntryLineId": null,
      "journalEntryLineAccountCode": null,
      "assetRegistrationLineId": null,
      "assetCode": null,
      "allocationRole": null,
      "allocatedBaseAmount": null,
      "operationCountOnEntry": 1
    }
  ],
  "totalAllocatedBaseAmount": 0,
  "isLinkedToSharedEntry": false
}
```

### 2.6 `GET /api/AssetOperations/{id}/history`

Policy `AssetOperations.View`; handler requires `{Type}.View`.

```json
[
  {
    "id": 77,
    "approvalStep": 1,
    "action": "Submit",
    "decision": "Submitted",
    "approverUserId": 7,
    "approverName": "ahmed",
    "decisionAt": "2026-12-02T08:00:00+00:00",
    "requiredRole": "AssetTransfers.Submit",
    "reason": null,
    "evaluationSnapshot": "[{\"Sequence\":1,\"RequiredRole\":\"AssetTransfers.Submit\"}]"
  }
]
```

Ordered by `decisionAt` descending. The snapshot is returned as an opaque JSON string.

### 2.7 `POST /api/AssetOperations/{id}/processing/redrive`

Policy `AssetOperations.ReDriveProcessing`.

```json
{
  "stage": "JournalConfirmation",
  "effect": "Disposal"
}
```

Resolves the stage/effect on the server; never accepts a bare message id. `200` on reset;
`404 Assets.OutboxMessageNotFound`, `409 Assets.OutboxMessageAmbiguous`,
`400 Assets.OperationNotBlocked` when the target is missing, ambiguous, or not failed.
Only the failed stage is reset.

---

## 3. Type groups

All type groups follow the same lifecycle block. Each route declares the exact type policy;
the handler re-checks the loaded operation's real type, so a caller cannot use another
type's id to bypass the route.

### 3.1 Lifecycle block (repeated per type)

| Method | Path suffix | Body | Success | Policy |
|---|---|---|---|---|
| POST | `/{id}/submit` | `{ rowVersion }` | 200 | `{Type}.Submit` |
| POST | `/{id}/approve` | `{ rowVersion, comments? }` | 200 | `{Type}.Approve` |
| POST | `/{id}/return` | `{ rowVersion, reason }` | 200 | `{Type}.ReturnForCorrection` |
| POST | `/{id}/cancel` | `{ rowVersion, reason }` | 200 | `{Type}.Cancel` |
| POST | `/{id}/reverse` | `{ rowVersion, effectiveDate, reason }` | 201 (new operation id) | `{Type}.Reverse` |
| POST | `/{id}/execute` | type-specific (below) | 200 | `{Type}.Execute` (depreciation: `.Post`) |

Failure examples:

```json
{
  "status": 400,
  "code": "Assets.CorrectionReasonRequired",
  "detail": "سبب الإرجاع مطلوب",
  "traceId": "0HN…"
}
```

```json
{
  "status": 409,
  "code": "Request.ConcurrencyConflict",
  "detail": "تم تعديل أمر الأصل من قبل مستخدم آخر؛ أعد التحميل ثم أعد المحاولة",
  "traceId": "0HN…"
}
```

```json
{
  "status": 403,
  "code": "Request.Forbidden",
  "detail": "لا يمكن اعتماد أمر أنشأه أو عدّله المستخدم نفسه في دورة المراجعة الحالية",
  "traceId": "0HN…"
}
```

The reverse response is `201` with the new operation id:

```json
{ "assetOperationId": 43 }
```

### 3.2 Receipts — `/api/AssetReceipts`

Existing routes stay; lifecycle routes are added.

| Method | Path | Policy | Body / result |
|---|---|---|---|
| GET | `/` | `AssetReceipts.View` | `PaginatedList<AssetReceiptListResponse>`; `search,status,sourceType,fromDate,toDate,page,pageSize` |
| GET | `/{id}` | `AssetReceipts.View` | `PagedReceiptDetail`; `linePage,linePageSize` |
| GET | `/{id}/processing-status` | `AssetReceipts.View` | `ReceiptProcessingStatusResponse` |
| POST | `/` | `AssetReceipts.Prepare` | `CreateReceiptRequest` → 201 id |
| POST | `/{id}/lines` | `AssetReceipts.Prepare` | `AddReceiptLineRequest` → 201 id |
| POST | `/{id}/lines/{lineId}/inspection` | `AssetReceipts.Inspect` | `RecordInspectionRequest` → 200 |
| POST | `/{id}/execute` | `AssetReceipts.Execute` | `{ assetGroupId }` → 200 |

`CreateReceiptRequest`: `{ operationDate, sourceType, locationId, receivedByEmployeeId,
sourcePurchaseOrderId?, sourcePartyId?, handoverReference?, notes? }`.
`AddReceiptLineRequest`: `{ sourceStockTransactionId?, sourcePurchaseOrderDetailId?,
description, serialNumber?, notes? }`.
`RecordInspectionRequest`: `{ isAccepted, condition?, rejectionReason?, notes? }`.

### 3.3 Registrations — `/api/AssetRegistrations`

| Method | Path | Policy | Body / result |
|---|---|---|---|
| GET | `/` | `AssetRegistrations.View` | `PaginatedList<AssetRegistrationListResponse>`; `search,status,sourceType,fromDate,toDate,page,pageSize` |
| GET | `/{id}` | `AssetRegistrations.View` | `PagedRegistrationDetail`; `linePage,linePageSize` |
| POST | `/` | `AssetRegistrations.Prepare` | `CreateRegistrationRequest` → 201 id |
| POST | `/{id}/lines` | `AssetRegistrations.Prepare` | `AddRegistrationLineRequest` → 201 id |
| POST | `/lines/{lineId}/allocations` | `AssetRegistrations.Approve` | `AllocateEntryLineRequest` → 200 |
| POST | `/{id}/execute` | `AssetRegistrations.Execute` | no body → 200 |

`CreateRegistrationRequest`: `{ operationDate, sourceType, accountingMode,
counterAccountId?, documentNumber?, notes? }`.
`AddRegistrationLineRequest`: the fields of `AddRegistrationLineCommand` (asset, source,
group, acquisition type/date, party, document number, costs, `MeasurementAmount`
(«مبلغ التقييم», DEP-041), opening accumulators, residual value, available-for-use date,
notes). DEP-042: `AcquisitionType` selects the path; for `Purchase` the server derives
the purchase facts from the receipt/purchase order (or the registration header plus one
exception amount field) and ignores caller values for them. DEP-040: no currency or
exchange-rate fields — the server resolves the active base currency.
`AllocateEntryLineRequest`: `{ journalEntryLineId, allocationRole, allocatedBaseAmount }`.

### 3.4 Transfers — `/api/AssetTransfers`

| Method | Path | Policy | Body / result |
|---|---|---|---|
| GET | `/` | `AssetTransfers.View` | `PaginatedList<TransferListResponse>`; `search,status,fromDate,toDate,page,pageSize` |
| GET | `/{id}` | `AssetTransfers.View` | `PagedTransferDetail`; `linePage,linePageSize` |
| POST | `/` | `AssetTransfers.Prepare` | `CreateTransferRequest` → 201 id |
| PUT | `/{id}` | `AssetTransfers.Prepare` | `UpdateTransferRequest` → 200 |
| POST | `/{id}/execute` | `AssetTransfers.Execute` | no body → 200 |

`CreateTransferRequest`: `{ lines: [{ assetId, toLocation: { isSpecified, value? },
toEmployee: {...}, toDepartment: {...}, notes? }], operationDate?, reason?, notes? }`.
`UpdateTransferRequest` adds `rowVersion`.

### 3.5 Disposals — `/api/AssetDisposals`

| Method | Path | Policy | Body / result |
|---|---|---|---|
| GET | `/` | `AssetDisposals.View` | `PaginatedList<DisposalListResponse>`; `search,status,fromDate,toDate,page,pageSize` |
| GET | `/{id}` | `AssetDisposals.View` | `PagedDisposalDetail`; `linePage,linePageSize` |
| POST | `/` | `AssetDisposals.Prepare` | `CreateDisposalRequest` → 201 id |
| POST | `/{id}/execute` | `AssetDisposals.Execute` | no body → 200 |

`CreateDisposalRequest`: `{ decisionReference, lines?: [{ assetId, disposalMethod,
saleProceeds?, saleCurrencyId?, exchangeRateToBase?, disposalCostBase, recipientPartyId?,
exclusionDocumentReference?, notes? }], operationDate?, reason?, notes? }`.

### 3.6 Revaluations — `/api/AssetRevaluations`

| Method | Path | Policy | Body / result |
|---|---|---|---|
| GET | `/` | `AssetRevaluations.View` | `PaginatedList<RevaluationListResponse>`; `search,status,assetGroupId,fromDate,toDate,page,pageSize` |
| GET | `/{id}` | `AssetRevaluations.View` | `PagedRevaluationDetail`; `linePage,linePageSize` |
| POST | `/` | `AssetRevaluations.Prepare` | `CreateRevaluationRequest` → 201 id |
| POST | `/{id}/lines` | `AssetRevaluations.Prepare` | `AddRevaluationLineRequest` → 201 id |
| POST | `/{id}/execute` | `AssetRevaluations.Execute` | no body → 200 |

### 3.7 Impairments — `/api/AssetImpairments`

| Method | Path | Policy | Body / result |
|---|---|---|---|
| GET | `/` | `AssetImpairments.View` | `PaginatedList<ImpairmentListResponse>`; `search,status,action,fromDate,toDate,page,pageSize` |
| GET | `/{id}` | `AssetImpairments.View` | `PagedImpairmentDetail`; `linePage,linePageSize` |
| POST | `/` | `AssetImpairments.Prepare` | `CreateImpairmentRequest` → 201 id |
| POST | `/{id}/lines` | `AssetImpairments.Prepare` | `AddImpairmentLineRequest` → 201 id |
| POST | `/{id}/execute` | `AssetImpairments.Execute` | no body → 200 |

### 3.8 Depreciation — `/api/AssetDepreciation`

| Method | Path | Policy | Body / result |
|---|---|---|---|
| GET | `/` | `AssetDepreciation.View` | `PaginatedList<DepreciationRunListResponse>`; `search,status,fiscalPeriodId,fromDate,toDate,page,pageSize` |
| GET | `/{id}` | `AssetDepreciation.View` | `DepreciationRunResponse` |
| GET | `/{id}/lines` | `AssetDepreciation.View` | `PaginatedList<DepreciationLineResponse>`; `page,pageSize` |
| GET | `/schedules/asset/{assetId}` | `AssetDepreciation.View` | `DepreciationScheduleResponse`; `asOfDate?` |
| POST | `/` | `AssetDepreciation.Run` | `RunDepreciationRequest` → 200 `RunDepreciationResult` |
| POST | `/preview` | `AssetDepreciation.Run` | `PreviewDepreciationRequest` → 200 `PreviewDepreciationResult` |
| POST | `/{id}/execute` | `AssetDepreciation.Post` | no body → 200 |

`RunDepreciationRequest`: `{ assetOperationId?, periodFrom, periodTo,
missedPeriodsPolicy?, assetGroupId?, units?: [{ assetId, unitsUsed,
remainingUnitsBefore }], batchSize }`.
`PreviewDepreciationRequest`: same without `assetOperationId`/`batchSize`.
`/execute` calls `PostDepreciationCommand`; `.Execute` remains defined but unused (D11).

### 3.9 Counts — `/api/AssetCounts`

| Method | Path | Policy | Body / result |
|---|---|---|---|
| GET | `/` | `AssetCounts.View` | `PaginatedList<CountListResponse>`; `search,status,fromDate,toDate,page,pageSize` |
| GET | `/{id}` | `AssetCounts.View` | `CountDetailResponse` |
| GET | `/{id}/lines` | `AssetCounts.View` | `PaginatedList<CountLineResponse>`; `search,foundState,isMatch,physicalLocationId,assetId,page,pageSize` |
| GET | `/lines/import-template` | `AssetCounts.Prepare` | `.xlsx` template |
| POST | `/` | `AssetCounts.Prepare` | `StartCountRequest` → 201 id; generates lines |
| POST | `/{id}/lines` | `AssetCounts.Prepare` | `RecordCountLineRequest` → 201 |
| POST | `/{id}/lines/import` | `AssetCounts.Prepare` | multipart `file` → 200 `CountImportResult` |
| PUT | `/{id}/lines/{lineId}` | `AssetCounts.Prepare` | `UpdateCountLineRequest` → 200 |
| DELETE | `/{id}/lines/{lineId}?rowVersion=<base64>` | `AssetCounts.Prepare` | 204 |
| POST | `/{id}/review` | `AssetCounts.Review` | `{ rowVersion }` → 200 |
| POST | `/{id}/execute` | `AssetCounts.Execute` | `{ rowVersion }` → 200 |

Import rules: `.xlsx` only, ≤ 5 MB, ≤ 1,000 data rows, all-or-nothing, row errors keyed
`rows.{index}.{field}`. A completed count rejects the batch with `Assets.CountAlreadyCompleted`.
Review writes reviewer/time without changing the document status; completion requires
review first and returns `Assets.CountReviewRequired` otherwise.

---

## 4. Compatibility

### 4.1 Removed legacy surface

The legacy operation groups were removed in spec 065 (DEP-034):
`AssetCounts`, `AssetDepreciation`, `AssetDisposals`, `AssetImpairments`,
`AssetRecognitions`, `AssetRevaluations`, `AssetTransfers`, `OpeningBalances`.
This feature re-creates replacement groups with new contracts. It does not restore the
legacy request/response shapes. A client calling a removed route receives `404` (API) or
the SPA fallback (navigation), never stale page markup in place of JSON.

### 4.2 Additive changes

- New routes; no existing `/api/Assets`, `/api/AssetGroups`, `/api/AssetAttributes`, or
  `/api/AssetReceipts` route is removed or re-shaped.
- New enum string values appear only where the domain already has them.
- `GetProcessingStatusQuery` changes from an unpaged list to a paged failed-only list —
  this is a deliberate contract change recorded in DEP-034/DEP-036 scope. The old shape
  was never published to the browser because the legacy monitor routes were removed.

### 4.3 Generation

After implementation:

```bash
dotnet build src/Web/Web.csproj -p:OpenApiGenerateDocumentsOnBuild=true
cd src/Web/ClientApp
npm run generate-api
```

`web-api-client.ts` is committed. `npm start` / `npm run build` auto-run `generate-api`;
`v1.json` is gitignored and must exist before those commands on a fresh clone.

---

## 5. Route inventory (quick check)

| Group | Routes |
|---|---|
| `AssetOperations` | 7 |
| `AssetReceipts` | 7 existing + 6 lifecycle |
| `AssetRegistrations` | 5 + 6 lifecycle |
| `AssetTransfers` | 4 + 6 lifecycle |
| `AssetDisposals` | 3 + 6 lifecycle |
| `AssetRevaluations` | 4 + 6 lifecycle |
| `AssetImpairments` | 4 + 6 lifecycle |
| `AssetDepreciation` | 6 + 6 lifecycle |
| `AssetCounts` | 9 non-lifecycle + 6 lifecycle |

Every route has a named policy and an explicit `.WithName(...)`.
