# Quickstart: إدخال الأصول الافتتاحية (063-opening-assets-import)

Validation guide — proves the feature end-to-end. Implementation bodies live in `tasks.md`/code, not here.

## Prerequisites

- Docker running; `dotnet build` clean; local DB migrated + seeded (FY 2026 open, period 1 unlocked).
- User with `AssetDepreciation.Import` (+ journal submit/approve/post) permissions.
- Regenerated API client after contract changes (see contracts/api.md).

## Scenario 1 — دفعة يدوية كاملة (المثال القياسي)

1. `POST /import/preview` with 3 items: A (100,000 / opening 40,000), B (50,000 / opening 0), C (30,000 / opening 30,000 = fully depreciated).
   Expect: totals `{ 180,000 / 70,000 / 110,000 }`, no row errors.
2. `POST /import` → Expect: `runNumber = DEP-######`, 3 Draft assets, 3 opening lines (`Amount = 0`, `Method = OpeningBalance`).
3. `POST /{id}/post` → journal `Submit → Approve → Post`.
   Expect: balanced `Opening` entry (debits 180,000 = credits 70,000 + 110,000); run `Posted`; assets `Active`; `LastDepreciationDate = OpeningDate`.
4. Open asset A detail → Expect: accumulated 40,000, current value 60,000.
5. Run next periodic depreciation including A → Expect first periodic amount computed from base 40,000 (e.g. 2,000); valuation becomes 42,000 / 58,000.
6. Asset C never appears in periodic runs (ineligible, still `Active`).

## Scenario 2 — ملف بأخطاء

1. `GET /import/template`, fill 5 rows with 2 errors (negative opening; `OpeningDate < DepreciationStartDate`).
2. `POST /import/file/preview` → Expect: both errors reported with row + field, in Arabic; nothing persisted.
3. Fix, re-preview clean, `POST /import` → saved once (no duplicates on retry).

## Scenario 3 — منع التكرار والتعارض

1. Re-import an asset that already has an opening balance → Expect rejection (stable error code).
2. Periodic run in the same fiscal period as the opening run → Expect both runs coexist (opening + periodic), each asset with ≤ 2 lines.

## Regression gates

- `dotnet build` clean (warnings are errors).
- `dotnet test tests/Application.UnitTests` — valuation math (first-line-only opening, `asOfDate`, draft exclusion).
- Functional tests (Docker) — full lifecycle incl. balanced entry, posting-gate rejections, idempotent retry.
- `npm run lint` in `ClientApp`; RTL + light/dark verified on the import screen.
