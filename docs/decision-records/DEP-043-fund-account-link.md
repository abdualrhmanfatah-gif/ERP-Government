# DEP-043: Link Funds to Required Chart of Accounts Entries

**Date**: 2026-12-16
**Status**: Accepted
**Deciders**: Product owner

## Context

Funds currently have an optional `DefaultRevenueAccountId` without an explicit account relationship, and a required `LegalAuthority` field. Fund creation and editing do not select an account. The account chart is seeded before funds.

## Decision

- Remove `LegalAuthority` from the Fund entity, API, and user interface.
- Replace `DefaultRevenueAccountId` with required `FundAccountId`, a restrictive foreign key to `Accounts`.
- Seed the remaining `F001` General Operating Fund against account code `1811` (head office cash fund).
- Remove `F002` Capital Development Fund from fund seed data because no matching chart account was identified.

## Consequences

- Creating and updating funds require a chart account selection.
- Existing Fund rows must have a valid account assignment before the non-null constraint is applied. Existing `DefaultRevenueAccountId` values are not assumed to be valid Fund account assignments.
- The funds API contract and generated client change.
- Earlier budgeting specifications that preserve the previous Fund schema are superseded by this decision.
