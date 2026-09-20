# API Contracts: إدخال الأصول الافتتاحية (063-opening-assets-import)

**Base**: `/api/asset-depreciation/opening` · **Permission**: `AssetDepreciation.Import` on every endpoint (Constitution VII; startup-validated).
All mutating operations round-trip `RowVersion` (Constitution IX). Failures follow the problem-details contract with stable codes + Arabic messages (Constitution XIII).

## Endpoints

### `POST /import/preview` — معاينة دفعة يدوية (لا حفظ)
Request: `{ items: OpeningAssetItem[] }`.
Response: `{ totals: { totalCost, totalOpening, totalNetBook }, rowErrors: RowError[] }`.
`RowError = { rowIndex, field, code, messageAr }`.

### `POST /import` — حفظ الدفعة (أصول مسودة + عملية افتتاح + سطور)
Request: `{ items: OpeningAssetItem[], openingDate, fiscalYearId, fiscalPeriodId?, notes? }`.
Response: `{ runId, runNumber, assetsCount, totals }`.
Guards: batch validator (FR-003/FR-004); scoped unique indexes; single transaction.

### `POST /import/file/preview` — معاينة ملف (multipart, لا حفظ)
Request: `IFormFile file` (.xlsx/.csv, requires `DisableAntiforgery` per Documents pattern).
Response: same shape as `/import/preview` + `templateVersion`.
Errors: malformed file / missing column / non-numeric value → specific Arabic message with affected element.

### `GET /import/template` — نموذج التنزيل
Response: `.xlsx` file matching `OpeningAssetItem` columns (Arabic headers).

### `GET /{id}` — تفاصيل دفعة الافتتاح
Response: `{ runId, runNumber, status, totals, journalEntryId?, lines: OpeningLine[] }`.
`OpeningLine = { assetId, assetCode, assetName, openingAccumulated, amount: 0 }`.

### `POST /{id}/post` — اعتماد الدفعة (حدث + قيد افتتاحي)
Guards: run `Draft`, period unlocked+active, year `Open`, totals > 0.
Effect: run `Posting` + `OpeningAssetsPosted` outbox event → Draft `Opening` entry (aggregated lines) → standard journal `Submit/Approve/Post`; on `Posted`: run `Posted`, assets `Active`, `LastDepreciationDate = OpeningDate`.

## Shared shapes

`OpeningAssetItem = { name, assetGroupId, locationId?, employeeId?, currencyId, exchangeRateId?, assetTag?, barcode?, serialNumber?, originalValue, acquisitionCost?, purchaseDate, depreciationStartDate, usefulLifeYears?, openingAccumulatedDepreciation, openingDate, notes? }`.

## Client regeneration

New endpoints change the HTTP contract → regenerate OpenAPI (`-p:OpenApiGenerateDocumentsOnBuild=true`) then `npm run generate-api`; never hand-edit `web-api-client.ts` (AGENTS.md).
