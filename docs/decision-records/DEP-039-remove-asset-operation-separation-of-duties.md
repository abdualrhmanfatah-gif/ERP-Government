# DEP-039: Remove Separation of Duties from Asset Operation Approval

**Date**: 2026-12-11
**Status**: Accepted
**Spec**: [`specs/065-asset-operations-redesign/`](../../specs/065-asset-operations-redesign/), [`specs/066-asset-operations-api-ui/`](../../specs/066-asset-operations-api-ui/)
**Supersedes**: `specs/065-asset-operations-redesign/spec.md` FR-113, the separation-of-duties clauses of `specs/066-asset-operations-api-ui/spec.md` FR-011 and FR-012, `data-model.md` §Submitted→Approved, and `contracts/use-cases.md` §1.2

## Context and decision

`ApproveOperationCommandHandler` enforced FR-113 as a rule independent of permissions:

```csharp
var notPreparer = AssetOperationAuthorization.EnsureNotPreparer(currentUserId, operation);
if (!notPreparer.Succeeded)
    return notPreparer;

var modifiedInCurrentCycle = await context.ApprovalHistory
    .AnyAsync(h => ... h.ApproverUserId == currentUserId
        && h.Action == ApprovalAction.Submit, ct);
if (modifiedInCurrentCycle)
    return Result.Failure(...);
```

The user who prepared and submitted an operation could not approve it. The result was an
`ErrorCategory.Authorization` failure, mapped to HTTP 403, whose detail the frontend hides
behind a generic 403 message in `query-error.ts`. This made the refusal look like a missing
permission even for `ADMIN`, which holds every permission code.

**Decision**: remove the separation-of-duties rule from approval. The named per-type
permission is the only authorization gate. A user holding, for example,
`AssetRegistrations.Approve` may approve a document they created or submitted, and may
execute it afterwards. This follows the same product decision as
[DEP-037](DEP-037-disbursement-same-user-dual-signature.md) for disbursement requests.

## Changes

- Deleted `AssetOperationAuthorization.EnsureNotPreparer` and the `ApprovalHistory`
  current-cycle check in `ApproveOperationCommandHandler`.
- `SubmitOperationCommand` still writes the `ApprovalHistory` submit row: it opens the
  review cycle (FR-013b) and keeps the audit trail complete.
- Replaced `ApprovalSeparationOfDutiesTests` with `ApprovalTests`, which asserts that the
  preparer, the current-cycle submitter, and the submitter who is not the preparer can
  approve. The unknown-user fail-closed case and the execute-after-approval case remain.
- `OperationLifecycleTests` now runs the full lifecycle with one user; the second approver
  is no longer created.
- Spec and contract wording updated, with FR-113 marked cancelled by this DEP.

## Consequences

- Separation of duties is no longer enforced for asset operation approval. Reviewers
  must rely on `ApprovalHistory`, `SecurityAuditLog`, and `AuditTrail` for the audit trail.
- All other lifecycle guards remain: status must be `Submitted`, `RowVersion` must match,
  `AssetOperationAuthorization.EnsureAsync` still fails closed on permission denial or
  permission-service error, and `DbUpdateConcurrencyException` still yields a conflict.
- No endpoint, permission code, seed, or schema change.
- The frontend still maps any 403 to `ليس لديك صلاحية للوصول إلى هذا المورد`; that generic
  wording is unchanged and applies to the remaining permission denials.

## Verification

- `dotnet build` clean.
- `dotnet test tests/Application.UnitTests` (approval unit tests) and
  `tests/Application.FunctionalTests` `OperationLifecycleTests`.
