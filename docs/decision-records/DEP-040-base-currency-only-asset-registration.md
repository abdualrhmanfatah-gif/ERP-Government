# DEP-040: Asset Registration Is Always in the Base Currency

**Date**: 2026-12-11
**Status**: Accepted
**Spec**: [`specs/065-asset-operations-redesign/`](../../specs/065-asset-operations-redesign/), [`specs/066-asset-operations-api-ui/`](../../specs/066-asset-operations-api-ui/)
**Supersedes**: for `OperationType = Registration` only — `specs/065-asset-operations-redesign/spec.md` FR-043, FR-047, FR-104 and the document-currency assumption (§Assumptions), `spec.md` FR-043 wording in `contracts/use-cases.md`, `plan.md` §Assumptions (document-currency amounts converted at a fixed rate), `specs/066-asset-operations-api-ui/contracts/ui.md` §3.6 Registration line editor, `contracts/operations-api.md` §3.3 request shape, `data-model.md` §AddRegistrationLineRequest, and `DEP-034` Decision 3 as it applies to registration lines.

## Context and decision

Spec 065 modelled each `AssetRegistrationLine` with a document currency
(`CurrencyId`), a frozen `ExchangeRate`/`ExchangeRateDate` and a base-currency
`RecognizedCost` (FR-047). `ExecuteRegistrationCommand.ResolveRateAsync` resolved
the rate at execution through `IExchangeRateResolver` when the line currency was
foreign. The UI exposed a currency selector, an exchange-rate input, a rate date,
and two line-grid columns (`العملة`, `سعر الصرف`).

The product decision is that asset registration is entered **always in the active
base currency**. Registration is the recognition event of an asset card; other
operation families (notably disposal) keep their own independent currency/rate
paths, so no cross-module financial behaviour is removed.

**Decision**: the server resolves the active base currency itself and no caller may
supply a currency or a rate for a registration line. `AddRegistrationLineRequest`
and `AddRegistrationLineCommand` no longer carry `CurrencyId`, `ExchangeRate` or
`ExchangeRateDate`; `AssetRegistrationLineResponse` no longer exposes `CurrencyId`,
`CurrencyCode`, `ExchangeRate` or `ExchangeRateDate`. The line-grid columns and all
entry/detail fields for currency and rate are removed from the UI.

## Changes

- `AddRegistrationLineCommandHandler` sets `CurrencyId = baseCurrencyId` (resolved
  from `Currencies.Where(c => c.IsBase && c.IsActive)`, already present),
  `ExchangeRate = null`, `ExchangeRateDate = null`. It no longer calls
  `RegistrationRules.OpeningCurrency` (unreachable once every line is base).
  Validator rules for `CurrencyId`/`ExchangeRate` removed.
- `ExecuteRegistrationCommand.ResolveRateAsync` is unchanged: for a base-currency
  line it still resolves `ExchangeRate = 1m` and `ExchangeRateDate = null`, and
  `RecognizedCost` is still frozen server-side. The `IExchangeRateResolver`
  branch remains in place for any legacy foreign-currency row; no conversion
  math was inlined and no financial guard was weakened.
- `RegistrationRules.OpeningCurrency` itself is kept (still called by
  `ExecuteRegistrationCommand` at execution for stored rows).
- `AssetRegistrationResponseMapping.ToResponse` no longer needs the currency-code
  lookup; `GetRegistrationByIdQuery` makes one round trip for asset codes only.
- `src/Web/wwwroot/openapi/v1.json` regenerated and `src/Web/ClientApp/src/web-api-client.ts`
  regenerated through `npm run generate-api` (28 deletions, no hand edits).
- Frontend: `RegistrationDetailPage` loses the currency select, exchange-rate
  input, rate-date field, two grid columns and three `LineDetailDialog` fields;
  its inline entry row now has 9 cells matching the 9 columns. Amounts display
  with `baseCurrencyCode` (the `useCurrenciesList` query is kept for the label).
  `operations/shared/types.ts` mirrors the new DTOs.
- Tests: all `AddRegistrationLineCommand` constructions (7 files) drop the three
  removed arguments; `RegistrationFixture.AddLineAsync` drops its `currencyId`/
  `exchangeRate` parameters. `Foreign_currency_line_freezes_its_rate_and_posts_base_amounts`
  becomes `Registration_line_is_forced_to_base_currency`, asserting
  `CurrencyId == base`, `ExchangeRate == 1`, `ExchangeRateDate == null` and
  `RecognizedCost == 100m` with a balanced entry.

## Consequences

- Registration lines can never carry a foreign currency or a user-supplied rate;
  `Assets.ExchangeRateRequired`, `Assets.ExchangeRateMissing` and
  `Assets.RegistrationOpeningCurrencyInvalid` are unreachable for new lines.
- The DB schema is **unchanged**: `AssetRegistrationLines` keeps `CurrencyId`,
  `BaseCurrencyId`, `ExchangeRate`, `ExchangeRateDate` (single-baseline
  `InitialCreate` untouched). They now always hold base / null / 1 / null after
  execution. No migration, no `reset-ef-database.ps1`, no seed change.
- `ToListResponse` list totals remain a plain sum; with one currency this is now
  unambiguously a base-currency sum.
- FR-047's "freeze the rate and its date" intent is satisfied trivially for
  registration (rate 1, no date), while `RecognizedCost` stays frozen in base.
- Disposal, receipts, journal entries and their currency rules are untouched.

## Verification

- `dotnet build` (solution) clean; `dotnet test tests/Application.UnitTests`.
- API client codegen chain: `dotnet build src/Web/Web.csproj -p:OpenApiGenerateDocumentsOnBuild=true`
  then `npm run generate-api`.
- `npm run lint`, `npm run build`, `npm run design:typography`.
