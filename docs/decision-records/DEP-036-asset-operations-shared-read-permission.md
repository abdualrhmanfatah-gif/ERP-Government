# DEP-036: Cross-Type Asset-Operation Reads Use One Shared Read Permission

**Date**: 2026-12-04
**Status**: Accepted
**Implements**: Constitution VII (authorization), IX (contract integrity), XII (controlled security-model change)
**Spec**: [`specs/066-asset-operations-api-ui/`](../../specs/066-asset-operations-api-ui/)
**Remediation owner**: Maintainer implementing the 066 asset operations API/UI feature

## Context and decision

The eight per-type read permissions (`AssetReceipts.View`, `AssetRegistrations.View`,
`AssetTransfers.View`, `AssetDisposals.View`, `AssetRevaluations.View`,
`AssetImpairments.View`, `AssetDepreciation.View`, `AssetCounts.View`) authorize a row
only when the caller's permission matches that row's `AssetOperation.OperationType`.

Three new screens are intentionally cross-type:

1. the shared operation list (`GET /api/AssetOperations`);
2. the shared review queue (`GET /api/AssetOperations/review-queue`);
3. the generic detail shell (`GET /api/AssetOperations/{id}`, journal links, history).

A single named policy is required on every `/api` endpoint by
`AuthorizationStartupValidator`. The existing policy registry maps one code to one policy;
it has no any-of/composite policy. Reusing a per-type code for a mixed screen would either
deny legitimate reviewers or grant a caller access to another type's rows.

**Decision**:

1. **Add `AssetOperations.View` as a shared read permission.** It is declared in
   `PermissionCodes`, registered as a normal named policy, and added explicitly to
   `RolePermissionSeedData.GetAllPermissionCodes()` as `Make("AssetOperations.View")` so
   the existing AUDITOR/VIEWER `.View` grant and the ASST_MGR `AssetOperations.*` filter
   continue to work.
2. **Keep exact per-type policies on every type-specific route.** List, detail,
   prepare, line, lifecycle, execute, and reversal routes stay under their type group and
   keep `{Type}.{Action}`. No type-specific route uses `AssetOperations.View`.
3. **Filter cross-type results server-side by the caller's real per-type rights.** The
   shared list includes a row only when the caller holds that row's `{Type}.View`; the
   review queue includes it only when the caller holds `{Type}.Approve`. The check uses
   `IIdentityService.AuthorizeAsync(userId, code)` per type and fails closed on error.
4. **Enforce per-type access again in generic detail handlers.** `GetOperationById`,
   `GetOperationJournalLinks`, and the new operation-history query load the row, resolve
   its type, and require that type's `View` permission. A caller with only
   `AssetOperations.View` can reach the shell but not a type they cannot read.
5. **Do not modify `AuthorizationStartupValidator` or add composite-policy
   infrastructure.** The shared code is an ordinary permission policy; per-row filtering
   supplies the type dimension.

## Alternatives rejected

- **Composite any-of policy per screen.** Required changing the policy registry,
  `AuthorizationStartupValidator`, and the permission-code reflection contract; more
  moving parts and a broader security-model change for the same outcome.
- **One type-specific policy on the mixed screen.** Would make the screen unusable for
  reviewers of other types or would leak rows across types.
- **Handler-only authorization with an authenticated-but-unpermissioned endpoint.**
  Violates Principle VII and fails `AuthorizationStartupValidator`.
- **Role-name checks in the frontend only.** The server remains the sole authority; hiding
  a navigation entry is convenience, not authorization.

## Consequences

- Existing roles receive the shared permission through the existing `.View` / `AssetOperations.*`
  seed rules; no new role or role-assignment UI is introduced.
- A user who can read only one type sees only that type in the shared list and cannot open
  another type's generic detail, even though they hold the shared read permission.
- The permission appears in the security audit trail like every other named policy.
- Any future cross-type screen must use `AssetOperations.View` plus server-side per-type
  filtering; it must not widen a type policy to cover the screen.

## Verification

- Functional tests assert that a caller with one type's `View` sees only that type in the
  shared list, that a reviewer with one type's `Approve` sees only that type in the queue,
  and that generic detail denies a type the caller cannot read.
- Endpoint tests assert every new `/api` route resolves a named policy containing
  `PermissionRequirement` and `DenyAnonymousAuthorizationRequirement`.
- Seed tests assert `AssetOperations.View` is present idempotently and granted to
  AUDITOR/VIEWER through the existing `.View` rule.
