# Contracts — Use Cases (Phase 1)

**Branch**: `065-asset-operations-redesign` | **Date**: 2026-09-25 | **Spec**: [spec.md](../spec.md) | **Data model**: [../data-model.md](../data-model.md)

## Why this file is not `api.md`

The specification fixes the scope as **backend data model and business rules**. It states explicitly that endpoints, their contracts, and the user interface are described in later specifications. This file therefore documents the **application-layer use-case contract** — commands, queries, permissions, invariants, and failure codes — which *is* in scope, and stops at the boundary that the later endpoint specification will own.

**Deferred to the later endpoint/UI specification:** HTTP routes, request/response DTO shapes, OpenAPI regeneration, React Query hooks, screens, Arabic RTL presentation, and the processing-monitor display that FR-014b and SC-016 record.

---

## 1. Contract conventions

### 1.1 Result shape

Every use case returns `Result` or `Result<T>` (`src/Application/Common/Models/Result.cs:5,51`). Business-rule failures are **returned, never thrown**:

```csharp
Result.Failure(ErrorCodes.Assets.SomeCause, ErrorCategory.BusinessRule, "<Arabic message>")
```

| Category | HTTP (for the later endpoint spec) | Use |
| --- | --- | --- |
| `Validation` | 400 | input shape; FluentValidation throws first |
| `Authorization` | 401 anon / 403 authed | missing permission, or separation-of-duties violation |
| `NotFound` | 404 | unknown asset, group, source, or referenced document |
| `Conflict` | 409 | stale `RowVersion`, concurrent winner already decided |
| `BusinessRule` | 400 | every domain rejection |
| `Internal` | 500 | unexpected fault only |

The stable code is a consumer contract (`docs/error-handling.md:50`), so every code listed below is additive-or-explicitly-replaced, never silently renamed.

### 1.2 Authorization

One server-side check (DEP-039 removed separation of duties):

1. **Permission** — every command carries `[Authorize(Policy = PermissionCodes.X)]`, enforced by `AuthorizationBehaviour.cs:37`. Codes are `{Module}.{Action}` strings; one policy is auto-registered per code by the reflection loop in `src/Web/DependencyInjection.cs:45-55`. `AuthorizationStartupValidator` fails startup if any `/api` endpoint references an unregistered policy (`AuthorizationStartupValidator.cs:60-65,94-100`).

A user holding the approve permission may approve a document they created or submitted; the same user may also execute it afterwards.

**Permission code shape.** `{OperationType}.{Action}`, action ∈ {`View`, `Prepare`, `Submit`, `Approve`, `ReturnForCorrection`, `Execute`, `Cancel`, `Reverse`}:

| Operation type | Prefix | Notes |
| --- | --- | --- |
| Receipt | `AssetReceipts.` | plus `AssetReceipts.Inspect` for recording an inspection result |
| Registration | `AssetRegistrations.` | |
| Transfer | `AssetTransfers.` | |
| Disposal | `AssetDisposals.` | |
| Revaluation | `AssetRevaluations.` | |
| Impairment | `AssetImpairments.` | |
| Depreciation | `AssetDepreciation.` | existing prefix retained |
| Count | `AssetCounts.` | plus `AssetCounts.Review` |
| Journal re-drive | `AssetOperations.ReDriveProcessing` | the manual re-drive of FR-014c, permission-gated |

Role grants live only in `RolePermissionSeedData` and are data, not enforcement (FR-111).

### 1.3 Idempotency and concurrency

| Concern | Mechanism |
| --- | --- |
| Stale edits | `RowVersion` round-tripped into every mutating command; mismatch → `Request.ConcurrencyConflict` / `Conflict` |
| Quantity overshoot | the count of accepted lines citing a source plus the new line is compared against the source's issuable quantity inside the same transaction (FR-030) |
| Allocation overshoot | the sum of existing effective allocations plus the new allocation is compared against the journal line's available base amount inside the same transaction (FR-094) |
| Duplicate registration from a count line | one effective registration per source line, re-checked at execution (FR-039c, FR-039d) |
| Duplicate reversal | one reversal per original, enforced by a filtered unique index on `ReversalOfOperationId` (FR-022a) |
| Duplicate ledger effect | the `(SourceType, SourceId, SourceAttempt, SourceOperation)` unique index on journal entries (D2) |
| Return versus approval | both transitions re-read the operation under its `RowVersion`; only one wins (FR-013a) |
| Cancel versus posting | both re-read the operation under its `RowVersion`; the cancel path refuses when a posting message exists, and the execution path refuses when the operation is `Cancelled`, so exactly one wins and no entry is written for a cancelled operation (FR-013c, FR-013d) |

### 1.4 Posting flow (shared by every financially-effecting operation)

```
execute(use case)
  ├─ guards (permission, SoD, period open, source valid, lines present)
  ├─ apply the domain effect to the operation and its lines          → Status = Approved
  ├─ raise a domain event on the operation                          → same transaction as the write
  │     (DispatchDomainEventsInterceptor writes OutboxMessage rows inside SaveChanges)
  └─ outbox processor (OutboxProcessorService) claims, dispatches, marks Processed

ledger handler (MediatR notification handler)
  ├─ call CreateSystemJournalEntryCommand with
  │     SourceType="AssetOperation", SourceId=operationId,
  │     SourceAttempt=n, SourceOperation="Create" | "Reverse"
  │     (it enforces: balanced lines, period exists+unlocked, year Open,
  │      date inside period, exactly one base currency, idempotent recovery)
  ├─ re-read the operation under its RowVersion: if it is Cancelled, abort without an entry
  ├─ ONE transaction: save entry + lines → actual id → save confirmation outbox → commit (FR-014g)
  │     (verified gap: CreateSystemJournalEntryCommand today saves twice and
  │      raises no event, so this confirmation would never arrive — research D20)
  ├─ insert one AssetOperationJournalEntries row (LinkPurpose=ProducedEntry)   → FR-092
  └─ on JournalEntryPosted → flip the operation to Completed                   → FR-014a
     (only when every required effect of that operation is confirmed — FR-014h;
      if publication failed after the entry committed, the operation stays
      Approved and re-processing confirms the existing entry via the source
      tuple instead of creating a second one)
```

The operation therefore **stays `Approved`** while the effect is pending or failing, and the processing indicator is derived from the outbox — never a column and never a new document status (FR-014a, FR-014b, FR-014c).

**Resolve both processing stages.** Resolve the single request by `(operation.Id, posting TypeName)`. Enumerate required financial effects and find committed journals by the validated source tuple `(AssetOperation, operation.Id, SourceAttempt, SourceOperation)`, stable across retries. Resolve each confirmation by `(journal.Id, JournalEntryPosted TypeName)`, then verify its payload journal id and source tuple. Do this even when the operation's journal-link row has not yet been saved.

Require exactly one message per expected stage/effect. No request before execution is idle; a missing required message after execution/commit is an integrity error, and multiple matches are ambiguous. Missing or ambiguous matches never imply success or permit resetting an arbitrary row.

Derive the indicator from the request and all required confirmations. A Failed confirmation remains visible in operation details and the processing monitor even with a Processed request. Show stage/effect, its actual `LastAttemptAt`, safe error/code and trace id. Re-drive accepts an operation and validated stage/effect selector, resolves the message on the server, and resets only that Failed message. When a confirmation fails, reuse the existing journal and confirmation; never reset the successful request or create a second journal (FR-014b, FR-014d, FR-014e, FR-014h).

---

## 2. Shared operation-lifecycle use cases

| Use case | Permission | Preconditions | Result / failure codes |
| --- | --- | --- | --- |
| `SubmitOperation` | `{Type}.Submit` | status `Draft`; has lines if the type needs them | → `Submitted`; `Request.ConcurrencyConflict`; `Assets.OperationHasNoLines` |
| `ApproveOperation` | `{Type}.Approve` | status `Submitted`; approver is neither creator nor current-cycle modifier | → `Approved`; `Request.Forbidden` on SoD violation; `Assets.OperationNotSubmittable` |
| `ReturnOperationForCorrection` | `{Type}.ReturnForCorrection` | status `Submitted`; reason mandatory | → `Draft`; writes `ApprovalHistory` (`Action=Return`, decider, time, reason, rule snapshot) + `AuditTrail`; `Assets.CorrectionReasonRequired`; `Request.Forbidden` when unauthorised |
| `CancelOperation` | `{Type}.Cancel` | status `Draft` or `Submitted`; reason mandatory | → `Cancelled`; no ledger effect; `Assets.OperationNotCancellable` |
| `CancelOperation` (from `Approved`) | `{Type}.Cancel` | status `Approved`; reason mandatory; **and** no posting message exists for this operation (compound key lookup) **and** `ExecutedById`/`ExecutedAt` are null | → `Cancelled` when the guard passes; `Assets.OperationPostingInProgress` when a message exists, is queued, in flight, retrying, or terminally failed; `Assets.OperationNotCancellable` otherwise (FR-013c) |
| `ExecuteOperation` | `{Type}.Execute` | status `Approved` and **not** `Cancelled`; lines processed; required effect raised | stays `Approved` until confirmation, then → `Completed`; if a concurrent cancel already committed, aborts with no entry and `Assets.OperationCancelled` (FR-013d); `Assets.PeriodLocked`; `Assets.SourceNoLongerValid` |
| `ReverseOperation` | `{Type}.Reverse` | original `Completed`; no blocking later operation; period open | creates a new operation with `ReversalOfOperationId` set; `Assets.OperationAlreadyReversed`; `Assets.ReversalNotAllowed`; `Assets.CannotReverseReversal` |
| `ReDriveOperationProcessing` | `AssetOperations.ReDriveProcessing` | authorise the operation; resolve a server-validated stage/effect to exactly one Failed message through the request or journal-confirmation keys above | reset only the resolved message through existing outbox reset logic, clearing its lease; a Processed request plus Failed confirmation re-drives the confirmation only; missing/ambiguous/not-Failed → `Assets.OutboxMessageNotFound` / `Assets.OutboxMessageAmbiguous` / `Assets.OperationNotBlocked` (FR-014e) |

**No table in this module records the lifecycle**: it is `AssetOperations.Status` plus `ApprovalHistory` plus `AuditTrail`. `Cancelled` has no outgoing transition, so `Cancelled → Completed` is not representable (FR-013d).

---

## 3. Receipt

| Use case | Permission | Key invariants | Failure codes |
| --- | --- | --- | --- |
| `CreateReceipt` | `AssetReceipts.Prepare` | `LocationId` and `ReceivedByEmployeeId` mandatory; `SourcePurchaseOrderId` mandatory when `SourceType=DirectAcquisition` (FR-024) | `Assets.ReceiptLocationRequired`, `Assets.ReceiptEmployeeRequired`, `Assets.ReceiptPurchaseOrderRequired` |
| `AddReceiptLine` | `AssetReceipts.Prepare` | exactly one of `SourceStockTransactionId` / `SourcePurchaseOrderDetailId` (FR-026); the stock transaction is valid, not reversed, and asset-directed (FR-027); the PO detail belongs to the header's order (FR-028); non-stock-managed item ⇒ direct acquisition only (FR-035a) | `Assets.ReceiptLineSourceRequired`, `Assets.ReceiptLineSourceConflicted`, `Assets.ReceiptSourceInvalid`, `Assets.ReceiptSourceReversed`, `Assets.ReceiptSourceNotAssetDirected`, `Assets.ReceiptSourceItemMismatch`, `Assets.ItemIsStockManaged` |
| `RecordInspection` | `AssetReceipts.Inspect` | result ∈ {accepted, rejected}; a rejection needs a reason | `Assets.InspectionRejectionReasonRequired` |
| `ExecuteReceipt` | `AssetReceipts.Execute` | per source, accepted-line count ≤ issuable quantity after UoM normalisation, evaluated under concurrency (FR-030); each accepted line binds exactly one asset (FR-032); the item is frozen onto the card (FR-031); a purchase order is accepted once — stock side at goods receipt, asset side at direct acquisition (FR-033) | `Assets.ReceiptQuantityExceeded`, `Assets.ReceiptLineNotInspected`, `Assets.ReceiptLineAlreadyAccepted` |

**Building path (FR-034).** A non-stock-managed purchase-order line flows `PurchaseOrderDetail → AssetReceiptLine (DirectAcquisition) → Assets`. No `GoodsReceiptNote` and no `StockTransaction` is created, and the goods-receipt confirm path rejects the same item so the two routes cannot both fire.

---

## 4. Registration

| Use case | Permission | Key invariants | Failure codes |
| --- | --- | --- | --- |
| `CreateRegistration` | `AssetRegistrations.Prepare` | ordinary registration requires both opening accumulators to be zero; only opening registration permits nonzero opening balances (FR-046); `SourceType` agrees with the line's internal source; `CounterAccountId` required for `CreateEntry`; a direct registration needs a document reference (FR-049) | `Assets.RegistrationOpeningBalancesNotAllowed`, `Assets.RegistrationSourceMismatch`, `Assets.RegistrationCounterAccountRequired`, `Assets.RegistrationDocumentRequired` |
| `AddRegistrationLine` | `AssetRegistrations.Prepare` | one internal source, never both; line asset = source asset (FR-039a); `AcquisitionType` selects the path (DEP-042): `Purchase` derives cost fields from the receipt/purchase order (or the header plus one exception amount field), other types take `MeasurementAmount` (مبلغ التقييم) from the user; cost path xor valuation path (FR-041, DEP-041); `RegistrationRules.AcquisitionPath` rechecked at execution; opening uses the base currency and may carry historical accumulators including a fully depreciated asset (FR-043) | `Assets.RegistrationSourceConflicted`, `Assets.RegistrationAssetMismatch`, `Assets.RegistrationCostPathConflict`, `Assets.RegistrationOpeningCurrencyInvalid` |
| `ExecuteRegistration` | `AssetRegistrations.Execute` | revalidate the FR-046 opening-balance restriction; no second effective recognition for the asset (FR-040); a count source is `Completed` **and** reviewed, re-checked at execution, and an invalid/reversed/cancelled source is rejected (FR-039d); one effective registration per unregistered-found count line under concurrency (FR-039c); `RecognizedCost` frozen in base currency at completion (FR-047); linking an existing entry creates no second recognition (FR-050) | `Assets.RegistrationOpeningBalancesNotAllowed`, `Assets.RecognitionAlreadyExists`, `Assets.CountSourceNotCompleted`, `Assets.CountSourceNotReviewed`, `Assets.CountSourceInvalid`, `Assets.CountLineAlreadyRegistered`, `Assets.ExchangeRateRequired`, `Assets.ExchangeRateMissing` |

**Carrying value** is never stored; the read projection in `../data-model.md` §18 is the only implementation.

---

## 5. Transfer

| Use case | Permission | Key invariants | Failure codes |
| --- | --- | --- | --- |
| `CreateTransfer` / `UpdateTransfer` | `AssetTransfers.Prepare` | at least one custody dimension changes (FR-053) | `Assets.TransferNoDimensionChanged` |
| `ExecuteTransfer` | `AssetTransfers.Execute` | the *from* values match the card's current state (FR-054); an explicit empty destination clears that assignment while an omitted destination leaves it unchanged; no amount or currency anywhere (FR-055) | `Assets.TransferSourceStateMismatch`, `Assets.TransferNotAnAdministrativeCustodyChange` |

The transfer header carries only the operation key; reason and notes live on `AssetOperations` (FR-051).

---

## 6. Disposal

| Use case | Permission | Key invariants | Failure codes |
| --- | --- | --- | --- |
| `CreateDisposal` | `AssetDisposals.Prepare` | `DecisionReference` mandatory; whole-asset disposal only (FR-057) | `Assets.DisposalDecisionReferenceRequired`, `Assets.DisposalMustBeWholeAsset` |
| `ExecuteDisposal` | `AssetDisposals.Execute` | snapshot taken after accruing depreciation to the disposal date (FR-058); `GainOrLoss = SaleProceedsBase − DisposalCostBase − BookValueAtDisposal` with the cost deducted **once** (FR-059, FR-060a); `SaleProceedsBase` is an explicit `0` when there are no proceeds while `NetProceedsBase` may be negative (FR-060, FR-060b); proceeds recorded ≠ cash collected (FR-062) | `Assets.DisposalDepreciationNotAccrued`, `Assets.DisposalCostDeductedTwice`, `Assets.DisposalSaleCurrencyRequired`, `Assets.DisposalExchangeRateRequired` |

The double-deduction rule is additionally enforced by the check constraint `CK_AssetDisposalLines_GainOrLoss` (`../data-model.md` §7.2), so a handler bug cannot produce a wrong result silently.

---

## 7. Revaluation

| Use case | Permission | Key invariants | Failure codes |
| --- | --- | --- | --- |
| `CreateRevaluation` | `AssetRevaluations.Prepare` | appraiser, report number, and report date mandatory; measurement basis and accumulator treatment from configured policy | `Assets.RevaluationReportRequired`, `Assets.RevaluationPolicyNotConfigured` |
| `AddRevaluationLine` | `AssetRevaluations.Prepare` | the asset belongs to the header's group (FR-065) | `Assets.RevaluationAssetGroupMismatch` |
| `ExecuteRevaluation` | `AssetRevaluations.Execute` | book-value identity holds before and after; `RevaluationAmount = New − Old`; reserve and surplus split per policy; historical depreciation is never recomputed (FR-067…FR-069) | `Assets.RevaluationBookValueMismatch`, `Assets.RevaluationAmountMismatch` |

## 8. Impairment

| Use case | Permission | Key invariants | Failure codes |
| --- | --- | --- | --- |
| `CreateImpairment` | `AssetImpairments.Prepare` | action = {recognise, recover}; nonblank line reason mandatory (FR-076); assessor and report mandatory; a `Recover` line requires `RecoveryCeiling` (FR-075) | `Assets.ImpairmentRecoveryCeilingRequired`, `Assets.ImpairmentReasonRequired` |
| `ExecuteImpairment` | `AssetImpairments.Execute` | nonblank reason on every line (FR-076); carrying amount never negative; a **recovery line must carry a `RecoveryCeiling`**, and the ceiling caps the carrying value **after** the recovery, not the recovery amount: `CarryingAmountAfter <= RecoveryCeiling`, equality accepted (FR-075, FR-075a, research D22); a recovery is a new event, not a cancellation; the effect propagates to future depreciation without rewriting executed history (FR-075) | `Assets.ImpairmentReasonRequired`, `Assets.ImpairmentCarryingAmountNegative`, `Assets.ImpairmentRecoveryExceedsCeiling`, `Assets.ImpairmentRecoveryCeilingRequired` |

## 9. Depreciation

| Use case | Permission | Key invariants | Failure codes |
| --- | --- | --- | --- |
| `RunDepreciation` | `AssetDepreciation.Run` | period window mandatory; per-asset calculation window within it; only the selected method's inputs are used; no depreciation before ready-for-use or after the policy stop; non-overlapping effective periods; amount capped by the depreciable balance; skipped assets do not fail the run (FR-078…FR-083) | `Assets.DepreciationPeriodInvalid`, `Assets.DepreciationOverlappingPeriod`, `Assets.DepreciationExceedsBalance`, `Assets.DepreciationMethodInputMissing` |
| `PostDepreciation` | `AssetDepreciation.Post` | the run is `Approved`; the entry is created through the system-entry command; period open | `Assets.PeriodLocked`, `Assets.DepreciationAlreadyPosted` |

## 10. Count

Ordering is fixed: `StartCount` → `RecordCountLine`* → **`ReviewCount` → `CompleteCount`**. Review precedes completion; both run while the operation is `Approved`, and only `CompleteCount` changes the status. `ReviewCount` is a use case, not a document state — no new status member (FR-084a).

| Use case | Permission | Key invariants | Failure codes |
| --- | --- | --- | --- |
| `StartCount` | `AssetCounts.Prepare` | scope frozen: `ResolvedScopeLabel` + `SnapshotAt` written once (FR-084) | `Assets.CountScopeRequired` |
| `RecordCountLine` | `AssetCounts.Prepare` | a registered asset may not repeat in one count; an unregistered found item needs a description and a physical location and gets no invented system data (FR-086, FR-087); `RowVersion` protects concurrent counters (FR-089); **rejected once the count is `Completed`** (FR-039e) | `Assets.CountAssetAlreadyCounted`, `Assets.CountUnregisteredItemNeedsDescription`, `Assets.CountUnregisteredItemNeedsLocation`, `Assets.CountAlreadyCompleted` |
| `ReviewCount` | `AssetCounts.Review` | writes `ReviewedById` + `ReviewedAt`; leaves `Status = Approved`; **must precede** `CompleteCount` (FR-039f, FR-084a); rejected after completion (FR-039e) | `Assets.CountAlreadyReviewed`, `Assets.CountAlreadyCompleted` |
| `CompleteCount` | `AssetCounts.Execute` | **requires** `ReviewedById` and `ReviewedAt` to be set — otherwise rejected and the count stays `Approved` (FR-039f, FR-084a); all lines accounted for; records the observation only, changing no value and no custody (FR-090); sets `CompletedAt ≥ ReviewedAt`; after this the header and every line are immutable (FR-039e) | `Assets.CountReviewRequired`, `Assets.CountHasUncountedLines` |
| Settlement | — | performed by independent `Transfer`/`Registration`/`Disposal` operations referencing the count; one count may yield several | `Assets.CountSettlementMustReferenceCount` |

Count-sourced registration stays doubly gated: a `Registration` line may cite a count line only when the count is `Completed` **and** a review is recorded, re-checked both at link time and at execution (FR-039d, SC-020).

---

## 11. Journal allocation use cases

| Use case | Permission | Key invariants | Failure codes |
| --- | --- | --- | --- |
| `LinkProducedEntry` | internal, from the posting handler | link row with all four allocation fields null (FR-092); accepted by the single `OR`-joined check constraint `CK_AssetOperationJournalEntries_LinkShape` (research D19) | — |
| `AllocateExistingEntryLine` | `AssetRegistrations.Approve` (authorised user) | the row must satisfy the allocation shape of the same single constraint: `JournalEntryLineId` and `AssetRegistrationLineId` and `AllocationRole` all present, `AllocatedBaseAmount` present and `> 0` (FR-093, research D19); takes `JournalEntryLineId: long` and `AssetRegistrationLineId: int` — the one `long` in the module, because `JournalEntryLine.Id` is `long` (FR-018a); journal line, registration line, role, and a positive base amount are all mandatory (FR-093); account and debit/credit direction match the role (FR-095); the running total of effective allocations never exceeds the line's available base amount, under concurrency (FR-094); amounts are compared on a fixed base-currency basis, never across currencies (FR-096) | `Assets.AllocationFieldsRequired`, `Assets.AllocationRoleMismatch`, `Assets.AllocationExceedsAvailableAmount` |
| `ReverseAllocatedOperation` | `{Type}.Reverse` | only this operation's share of a shared entry is reversed; the entry is never reversed whole (FR-097) | `Assets.AllocationShareNotReversible` |

---

## 12. Query contracts

| Query | Purpose | Notable shape |
| --- | --- | --- |
| `GetOperations` | operations list | filter by type, status, date range, period; paged |
| `GetOperationById` | header + specialised header + paged lines + journal links + processing indicator | computed from request and every required confirmation, including unlinked committed journals; expose stage/effect and actual `LastAttemptAt`; a failed confirmation overrides request success (FR-014b, FR-014d) |
| `GetOperationLines` | paged lines for one operation | page size is a display concern, not a data cap (FR-116) |
| `GetAssetById` / `GetAssets` | register | carrying value from the valuation projection; attribute values joined |
| `GetAssetHistory` | all operations touching an asset, as of any date, including reversals (FR-110) | date-parameterised |
| `GetGroupAttributeDefinitions` | required attributes for a group | drives input validation |
| `GetProcessingStatus` | operations with pending/failed processing | use the validated request and confirmation keys; expose outstanding stage/effect, stable `ErrorCode`, safe Arabic `Message`, and `TraceId` = that message id; never return raw `ex.Message`; do not omit a failed confirmation because its request is Processed (FR-014c, FR-014d, FR-014i) |

**Service-level objectives** (fixed in plan.md, measured in implementation — FR-119, SC-019, D17): estate 250,000 assets; largest count/registration document 250,000 lines uncapped; page 100 rows; input batch 1,000 rows or 5 MB; p95 asset card incl. carrying value < 500 ms; p95 one page of lines < 1 s; p95 asset history as of a date < 2 s; full-estate depreciation run < 4 h; background throughput ≥ 2,000 lines/min; entry creation → posting confirmed < 30 s; re-drive request → visible state < 60 s; 50 concurrent users.

All paged queries follow the existing response shape used by the current assets queries, and all are permission-gated by `{Type}.View`.

---

## 13. What the later endpoint/UI specification must consume

Recorded here so it is not lost, and deliberately **not** designed here:

1. HTTP routes and DTOs for the 8 operation types and their 8 lifecycle actions, plus the processing-monitor read and re-drive endpoints.
2. The processing indicator's three presentations — awaiting posting, retrying, needs intervention — with an understandable Arabic message and the last-attempt time read from `OutboxMessage.LastAttemptAt` (FR-014b, SC-016).
3. Regeneration of `src/Web/wwwroot/openapi/v1.json` and `src/Web/ClientApp/src/web-api-client.ts` through the documented two-step chain.
4. The Arabic-first RTL screens, currently 81 files under `src/Web/ClientApp/src/features/assets/`, including the `asset-transactions/improvements/` subtree that has no backend implementation today.
5. The acceptance-test rewrite of `AssetLifecycle.feature` (11 scenarios) and its 3 page objects, which are written against the legacy model.

**Out of scope here, but implied by the contracts above** (recorded so the later spec does not re-open them): re-drive must not accept a bare message id from the caller (§2, FR-014e); a cancelled operation's posting outcome must be surfaced to the user rather than failing silently (FR-013d); count completion must surface `Assets.CountReviewRequired` as an actionable Arabic message (FR-084a).
