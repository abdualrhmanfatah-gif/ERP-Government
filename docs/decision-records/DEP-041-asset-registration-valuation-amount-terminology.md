# DEP-041: Define and Rename the Registration «مبلغ التقييم»

**Date**: 2026-12-11
**Status**: Accepted
**Spec**: [`specs/065-asset-operations-redesign/`](../../specs/065-asset-operations-redesign/), [`specs/066-asset-operations-api-ui/`](../../specs/066-asset-operations-api-ui/)
**Clarifies**: `specs/065-asset-operations-redesign/spec.md` FR-041, `data-model.md` §AssetRegistrationLines, `contracts/use-cases.md` §AddRegistrationLine, `specs/066-asset-operations-api-ui/contracts/ui.md` §3.6, `contracts/operations-api.md` §3.3, `data-model.md` §4.2, `docs/database-schema.md`. Follows [DEP-040](DEP-040-base-currency-only-asset-registration.md) (base currency only); no concept is removed, only made explicit.

## Context and decision

`MeasurementAmount` existed without a definition in the current design. FR-041 called it
«مسار القياس البديل (مبلغ القياس)» and the UI labelled the selector «مسار القيمة /
مسار التكلفة / مسار القياس» and the column «مبلغ القياس». That wording collides with the
*revaluation* `AssetRevaluationMeasurementBasis` (القيمة العادلة، تكلفة الاستبدال، …),
which is a different operation family, and suggests a measurement basis rather than an
amount at first recognition.

The only semantic definition in the repository is in the ancestor spec 064:
`specs/064-asset-recognition-separation/data-model.md:68` — «مبلغ القياس لغير الشراء وفق
المستند المعتمد» — and `spec.md:239-248`, where grant/transfer/inherited/self-constructed
acquisitions take `measurementAmount` from the document, valuation, or construction cost,
while only `Purchase` uses `purchaseCost` and no purchase date is invented.

**Decision**: the concept is **the initial-recognition amount of an asset acquired without a
purchase price** (منحة، تحويل وارد، ميراث/رصيد افتتاحي، إنشاء ذاتي), evidenced by an
approved document, valuation, or construction cost. It is an alternative *input path* to the
same single gross `RecognizedCost` — not a revaluation, not fair-value remeasurement, not a
deemed-cost policy. The approved Arabic label is **«مبلغ التقييم»**, with path labels
**«مسار التكلفة»** and **«مسار التقييم»** under the group **«مسار القيمة»**.

Programmatic identifiers (`MeasurementAmount` / `measurementAmount`, `costMode` values
`cost` / `measurement`, `RegistrationRules.CostPath`, error codes, DB column) are **not**
renamed: this is a concept-and-labelling decision, not a contract or schema change. No
`web-api-client.ts` regeneration, no migration, no new endpoint.

## Changes

- FR-041 rewritten to define the concept and forbid conflating it with a revaluation
  measurement basis; `data-model.md` row and validation rule, `contracts/use-cases.md`,
  `066` `contracts/ui.md` / `contracts/operations-api.md` / `data-model.md`, and
  `docs/database-schema.md` updated with the same wording.
- `RegistrationDetailPage`: `مبلغ القياس` → `مبلغ التقييم` in the line-grid column, the
  inline row input's `aria-label`, and `LineDetailDialog`; `مسار القياس` → `مسار التقييم`;
  validation message → «أدخل مبلغ تقييم صحيحاً أكبر من صفر».
- Backend Arabic messages that reach the UI (`RegistrationRules.CostPath`, the non-negative
  basis message, and the receipt-source fallback in `AddRegistrationLineCommand`) use
  «مسار التقييم» / «مبلغ التقييم» so server errors do not resurrect the old wording.
- Code comments (domain entity, `RegistrationRules`, command docs) now state the concept
  explicitly while keeping the English identifier names.

## Consequences

- «مبلغ التقييم» remains XOR with the cost path (FR-041); both converge on
  `documentAmount → RecognizedCost` at execution (`ExecuteRegistrationCommand.cs:193,200`).
- The measurement path still has no accumulator gross bound (`RegistrationRules.cs:196-200`),
  and `ToListResponse` still sums only cost-path amounts — unchanged behaviour.
- Revaluation/impairment `MeasurementBasis` labels (القيمة العادلة etc.) are untouched; the
  two concepts are now explicitly separated in the specs.
- No codegen chain run, no DB change, no permission or endpoint change.

## Verification

- `dotnet build`, `dotnet test tests/Application.UnitTests`.
- `npm run lint`, `npm run build`, `npm run design:typography`.
