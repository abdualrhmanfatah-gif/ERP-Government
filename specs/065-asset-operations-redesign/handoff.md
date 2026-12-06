# Handoff — Assets operations redesign → the endpoint / UI specification

**From**: `065-asset-operations-redesign` (Phase 1 + implementation + Polish) | **DEP**: [DEP-034](../../../docs/decision-records/DEP-034-asset-operations-redesign.md)

Everything below is **deliberately unfinished**: endpoints, HTTP contracts and the
frontend belong to a later specification. This note is what that specification
starts from.

## 1. The eight endpoint groups to re-add

Removed in T015 because they referenced the deleted legacy use cases. Their
replacements (the use cases in
[`contracts/use-cases.md`](contracts/use-cases.md)) have no HTTP surface yet.
Files to recreate under `src/Web/Endpoints/Assets/`:

1. `AssetTransfers.cs` — `Create/Update/ExecuteTransfer`, + the shared lifecycle
   operations on transfer operations.
2. `AssetDisposals.cs` — `Create/ExecuteDisposal`, lifecycle operations.
3. `AssetRevaluations.cs` — revaluation+recovery documents, lifecycle.
4. `AssetImpairments.cs` — impairment documents, lifecycle.
5. `AssetDepreciation.cs` — `RunDepreciation`, `PostDepreciation`, lifecycle.
6. `AssetCounts.cs` — `StartCount`, `Record/Update/DeleteCountLine`,
   `ReviewCount`, `CompleteCount`, `GetCountById`, `GetCountLines` (paged).
7. `AssetRegistrations.cs` — `Create/AddLine/ExecuteRegistration` replacing
   both the old recognition and opening-balance groups (counts the two removed
   into one; the eight listed files were the eight in T015).
8. The shared-per-type lifecycle group — `Submit/Approve/ReturnForCorrection/
   Execute/Reverse/Cancel` + `GetProcessingStatus` + `ReDriveOperationProcessing`
   — may live in a single `AssetOperations` group rather than per type.

Permissions are already declared (`PermissionCodes.Asset*`, 58 codes) and every
group must call `.RequireAuthorization(PermissionCodes.Asset*…)`. Existing
groups to keep as-is: `Assets.cs`, `AssetGroups.cs`, `AssetAttributes.cs`,
`AssetReceipts.cs`.

## 2. The three processing-indicator presentations

The status of an operation and its processing status are deliberately separate
(`AssetOperations.Status` seature stays `Approved` while its entry posts or
fails; FR-014a/i, FR-117, SC-021/SC-023):

1. **Operation detail** — an independent processing indicator beside the
   document status: «بانتظار الترحيل» / «إعادة المحاولة» / «تعذّر الترحيل —
   يحتاج تدخلًا», with the safe Arabic message and the last-attempt time
   (`OutboxMessage.LastAttemptAt`, DEP-034 Decision 6). Never the raw exception
   text (FR-014i); raw text stays in developer logs only.
2. **The authorized processing-follow-up screen** — `GetProcessingStatus` data
   for operators: outstanding stage/effect, stable `ErrorCode`, safe `Message`,
   `TraceId` = message id, and the manual re-drive button
   (`ReDriveOperationProcessing`) after retries are exhausted. No direct data
   repair is offered.
3. **The safe failure text itself** — everywhere an indicator renders a failed
   stage it must carry the (safe message, defined error code, trace id) triple
   from the same query — list pages, detail pages, and the follow-up screen
   show it consistently.

`GetProcessingStatus` already exposes everything these presentations need;
`ReDriveOperationProcessing` already exists and re-runs the request alone, so
the UI work is presentation only.

## 3. Web acceptance coverage

The former asset lifecycle feature and its step definitions were removed during
test cleanup. Several steps ended in placeholder assertions, and the flows depended
on UI/API surfaces outside this specification. There is no active asset
browser-acceptance feature until the endpoint/UI specification supplies those
contracts.

When that specification lands, add browser scenarios against the implemented
routes and controls. Cover asset groups and cards where their current UI
contracts apply, then add operation flows for receipts, registration, lifecycle,
transfers, disposal, depreciation, revaluation/impairment, counts, and reversal.
Keep business-rule and database assertions in the current application unit and
functional fixtures; browser steps must assert visible outcomes and must not
pass through placeholders.

## 4. Other loose ends the next spec should inherit

- **Docker-less pass**: the six new fixtures under
  `tests/Application.FunctionalTests/Assets/{Registrations,Counts,JournalLinks,Operations}/`
  compile with the suite and are marked not-executed-in-this-pass; run them in
  the first Docker-enabled pass after the `T165` re-baseline.
- **Frontend freeze**: `ClientApp` currently does not compile against the
  generated client at the removed endpoints; the next spec regenerates and
  rebuilds the affected feature folders in the same change.
- **Processing states have no new status** — do not add a `Submitted→
  Processing` state or a processing table; the outbox record owns the state
  (DEP-034 Decision 4/6).
