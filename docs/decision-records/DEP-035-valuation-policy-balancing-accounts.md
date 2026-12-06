# DEP-035: Valuation Policy Headers Are Documentary; the Group Wiring Books the Balancing Leg

**Date**: 2026-10-23
**Status**: Accepted
**Implements**: spec 065 FR-064, FR-068, FR-074; resolves remediation finding R24
**Spec**: [`specs/065-asset-operations-redesign/`](../../specs/065-asset-operations-redesign/)
**Remediation owner**: Maintainer implementing the 065 asset operations redesign

## Context and decision

Review finding R24 (P1): the revaluation/impairment headers record
`MeasurementBasis` and `AccumulatedAmountsTreatment`, and each line records a
`ReserveImpact`/`SurplusDeficitImpact` split, but the produced journal entry
"ignores" those fields — the residual of every valuation movement balances on
the group's disposal account, so an upward revaluation that the read model
shows on the reserve is booked against the disposal account; changing the
accumulated-amounts treatment changes nothing in the entry.

Finding R24's own smallest fix asks to **settle the policy→account binding in
an existing decision/contract and then use it consistently in both the
calculation and the entry, with a test that the displayed impact matches the
ledger.**

**Decision**:

1. **FR-006 is the complete account wiring of the valuation policy.** The
   group carries exactly five accounts: asset, accumulated depreciation,
   depreciation expense, disposal, accumulated impairment (FR-006). The spec
   fixes that list, and adding a revaluation-reserve/surplus-deficit account
   to it is a contract change, not a code fix.

2. **Until such accounts exist, the balancing leg books on the group's
   disposal account** (`AssetValuationPostingLines`: each nonzero delta takes
   its own leg on its group account, and the residual — the signed book-value
   change — balances there). The `ReserveImpact`/`SurplusDeficitImpact`
   columns *are* the read model's expression of that policy: an upward
   difference is the reserve's effect, a downward one (and an impairment
   loss) the surplus/deficit's effect, and they sum to the signed book change
   in every case.

3. **The equivalence is now enforced by test**: for every produced valuation
   entry, the signed amount placed on the balancing disposal account equals
   the negation of the lines' `ReserveImpact + SurplusDeficitImpact`, and each
   split sums to the line's own book change
   (`ValuationPolicyLedgerEquivalenceTests`, upward/downward revaluation,
   recognised loss, recovery).

4. **`MeasurementBasis` and `AccumulatedAmountsTreatment` are documentary
   metadata** at this cut: they identify the basis the appraiser used and how
   the head can restate the snapshot, but the entry's legs follow the offered
   before/after deltas themselves, which AR-rule identities (FR-067, FR-074)
   verify at both edges. They do not add a second monetary rule; when a
   policy whose arithmetic differs from the offered deltas is needed (e.g. a
   treatment that forces the accumulators into the gross), that is a
   decision-recorded contract change first.

## Consequences

- The ledger and the read model cannot disagree without a test failing
  (FR-068's "بحسب السياسة المعتمدة" is carried by FR-006's account set plus
  the enforced equivalence).
- Adding reserve/surplus-deficit accounts to the group is a contract change
  on top of FR-006, recorded before any code change.
- Nothing in the disposal/disposer naming changes; the disposal account acts
  as the module's valuation balancing account by this decision, and naming
  alone would not be a fix (R24 explicitly rejects that).
