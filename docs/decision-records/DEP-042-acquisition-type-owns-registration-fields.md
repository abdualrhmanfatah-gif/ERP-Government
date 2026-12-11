# DEP-042: Acquisition Type Owns the Registration Line Fields

**Date**: 2026-12-11
**Status**: Accepted
**Spec**: [`specs/065-asset-operations-redesign/`](../../specs/065-asset-operations-redesign/), [`specs/066-asset-operations-api-ui/`](../../specs/066-asset-operations-api-ui/)
**Clarifies**: `FR-041` and the registration line editor. Follows [DEP-041](DEP-041-asset-registration-valuation-amount-terminology.md) (مبلغ التقييم) and [DEP-040](DEP-040-base-currency-only-asset-registration.md) (base currency only).

## Context and decision

The UI exposed a «مسار القيمة» selector (`costMode`: مسار التكلفة / مسار التقييم) and let the
user enter every purchase field, while `AddRegistrationLineCommandHandler` already derived
`PurchaseCost` from the receipt line's historical cost facts (`DeriveHistoricalCostAsync`)
when the caller supplied no amount. FR-041 left the accounting basis undefined; DEP-041
defined «مبلغ التقييم» as the first-recognition amount of a non-purchase acquisition.

**Decision**: `AcquisitionType` selects the fields, not a user path selector.

- `Purchase`: cost path. `PurchaseCost`, `AdditionalCosts`, `AcquisitionDate`,
  `SourcePartyId`, `DocumentNumber` are **derived by the server** from the receipt
  operation and its purchase order (`AssetReceipt`, `AssetReceiptLine`, `AssetOperation`).
  Caller values for these fields are ignored. The UI shows the derived facts read-only.
- `Purchase` with `Direct` / `OpeningBalance` / `Count`: no receipt operation exists.
  The registration header supplies the document facts (`OperationDate`, `DocumentNumber`,
  `OperationNumber`); `SourcePartyId` is null. **One documented exception field** remains:
  `PurchaseCost` is entered by the user, because the header carries no amount.
- non-`Purchase` (`Grant`, `Transfer`, `Donation`, `Inherited`, `SelfConstructed`): valuation
  path. The user enters «مبلغ التقييم» (`MeasurementAmount`). The UI shows only the fields
  relevant to that acquisition type (party, date, document labels differ per type).
- «مسار القيمة» and the `costMode` selector are removed from the UI. The server keeps the
  XOR guard and adds `RegistrationRules.AcquisitionPath` so link time and execution agree.

`AddRegistrationLineRequest`, `AddRegistrationLineCommand`, DTOs, DB schema, endpoints and
`web-api-client.ts` are unchanged. Purchase fields stay in the request and are sent in the
background; the server derives them. No codegen, no migration, no permission change.

## Changes

- `RegistrationRules.AcquisitionPath`: rejects `MeasurementAmount` with `Purchase`, rejects
  cost fields with non-`Purchase`, requires `MeasurementAmount` for non-`Purchase`.
  Called by `AddRegistrationLineCommandHandler` after derivation and by
  `ExecuteRegistrationCommandHandler` for stored rows (FR-108, stated once).
- `AddRegistrationLineCommandHandler`: derives purchase facts from receipt/purchase order,
  else from the registration header for the non-receipt exception; keeps the single amount
  field. `RegistrationRules.CostPath` and `AccumulatorBounds` still use the derived values.
- `RegistrationDetailPage`: `costMode`, `onCostModeChange`, the path selector and its note
  removed. Inline entry row shows derived purchase facts read-only, one amount input for the
  no-receipt exception, and «مبلغ التقييم» for non-purchase types. Advanced fields are
  customised per acquisition type. `useReceiptDetail` supplies the read-only receipt facts.
- Tests: `RegistrationRules.AcquisitionPath` cases, receipt cost winning over the caller's
  value, header-derived document facts, and the derived-cost unit test renamed.

## Consequences

- `MeasurementAmount` is impossible for `Purchase`; cost fields are impossible for other
  acquisition types. Both edges answer with `Assets.RegistrationCostPathConflict`.
- Receipt-derived purchase lines no longer accept a user-supplied purchase cost; the
  historical cost of the receipt/purchase order is the only source (FR-042).
- The non-receipt purchase amount is the only manual exception, documented here and in the
  UI note. FR-049's direct-registration document reference is still enforced.
- `ExecuteRegistrationCommand` still computes `documentAmount` and freezes `RecognizedCost`;
  no financial guard was weakened. Revaluation, disposal and their currency rules untouched.

## Verification

- `dotnet build`, `dotnet test tests/Application.UnitTests`.
- `npm run lint`, `npm run build`, `npm run design:typography`.
