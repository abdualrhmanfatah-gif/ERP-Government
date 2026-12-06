# DEP-037: Disbursement Requests Allow Same-User Dual Signature

**Date**: 2026-12-05
**Status**: Accepted
**Spec**: [`specs/045-payments-group/`](../../specs/045-payments-group/)
**Supersedes**: `specs/045-payments-group/spec.md` BR-2 (distinct users) and the "different user" clause of PAY02-AC-08 / data-model transition rules

## Context and decision

`ApproveDisbursementRequestCommandHandler` implements a two-step approval for
disbursement requests. At step 2 it rejected the request when the executing user
matched the step-1 approver:

```csharp
if (firstApproval != null && firstApproval.ApproverUserId == executingUserId)
    return Result.Failure(["Second signature must be by a different user."]);
```

Spec 045 (BR-2) and its acceptance criteria required two distinct users, but the
functional suite was already internally inconsistent: `T052` expected the same user
to finalize step 2, while `T054` expected it to fail.

**Decision**: remove the distinct-user restriction. The handler now keeps the
two-step flow and the amount-matching invariant, but permits the same user to
complete both steps. The approval history still records one row per step, so the
audit trail remains complete.

## Alternatives rejected

- **Configuration flag (default on, disabled in Development).** Preserves the
  production control, but adds options plumbing, migration-free settings, and two
  behavioral paths to test for a change the product owner requested outright.
- **Permission-gated override with a recorded reason.** Keeps four-eyes for normal
  users while allowing an explicit bypass, but is more work than requested and
  would still need a new permission code plus seed changes.
- **Keep the rule and require a second user.** Rejected by the product owner;
  also inconsistent with `T052` and with the single-approver operational model.

## Consequences

- A single authorized user can complete both approval steps and finalize a
  disbursement request. Separation of duties is no longer enforced for this
  document; reviewers must rely on the recorded approval history.
- The amount-matching check remains: signatures on different amounts still fail
  with `"Signatures on different amounts cannot finalize. Reauthorization required."`
- Role qualification remains outside this handler (the current handler records the
  approver's role only for the audit snapshot).
- `specs/045-payments-group/spec.md` BR-2 and the affected acceptance criteria are
  historical; this DEP is the authoritative rule going forward.

## Verification

- `tests/Application.FunctionalTests/Payments/DisbursementLifecycleTests.cs`
  `T054_SameUserDoubleApproval_ShouldFinalize` asserts that the second approval by
  the same user succeeds and moves the request to `Approved`.
- The handler no longer contains the `Second signature must be by a different user.`
  failure path.
