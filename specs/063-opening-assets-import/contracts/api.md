# API Contracts: الأصول الافتتاحية ومجمع الإهلاك المشتق (063-opening-assets-import)

**Route group**: `OpeningAssets` → `RoutePrefix = "/api/AssetDepreciation/Opening"` (لا تعارض مع `/{id:int}` في المجموعة الأم)

**Permission**: `AssetDepreciation.Import` على كل النقاط (Constitution VII؛ يتحقق منها `AuthorizationStartupValidator`)

**General**: كل عمليات التعديل تُرسل `RowVersion` (Constitution IX)؛ الأخطاء بعقد problem-details مع رمز مستقر ورسالة عربية وحقل مستهدف (`docs/error-handling.md`، المبدأ XIII)؛ كل التواريخ `DateOnly` بصيغة ISO.

## Endpoints

### `POST /preview` — معاينة دفعة يدوية (بلا حفظ)
Request: `{ fiscalYearId, fiscalPeriodId, openingDate, notes?, items: OpeningAssetItem[] }`
Response:
```json
{
  "inputHash": "sha256:...",
  "totals": { "assetsCount": 3, "totalOriginalValue": 300000, "totalOpeningAccumulatedDepreciation": 120000, "totalNetBookValue": 180000, "validRows": 2, "invalidRows": 1 },
  "rows": [ { "rowIndex": 0, "residualValue": 10000, "netBookValue": 60000, "isFullyDepreciated": false } ],
  "rowErrors": [ { "rowIndex": 2, "field": "openingAccumulatedDepreciation", "code": "Assets.InvalidOpeningBalance", "messageAr": "..." } ]
}
```
`inputHash` بصمة خادمية على الرأس والصفوف المطبَّعة؛ يجب إرسالها مع الحفظ/التحديث وإلا رُفض الطلب (`Assets.OpeningPreviewStale`).

### `POST /` — حفظ الدفعة (أصول مسودة + رأس دفعة + سطور افتتاح)
Request: `{ inputHash, fiscalYearId, fiscalPeriodId, openingDate, notes?, items: OpeningAssetItem[] }`
Guards: بصمة معاينة مطابقة وإلا `Assets.OpeningPreviewStale` (ويعيد الخادم التحقق الكامل دائماً)، تحققات الهوية والقيم، انتماء الفترة، بلا صفوف فارغة.
Response: `{ runId, runNumber, assetsCount, totals }` — عملية واحدة (لا حفظ جزئي).

### `PUT /{id}` — تعديل دفعة مسودة (FR-031)
Request: `{ rowVersion, inputHash, fiscalYearId, fiscalPeriodId, openingDate, notes?, items: OpeningAssetItem[] }`
- `OpeningAssetItem.assetId` يطابق الصفوف القائمة؛ الصفوف بلا `assetId` تُنشأ، والغائبة تُحذف مع قيم خصائصها (مسودة فقط).
Guards: `Status == Draft && journalEntryId == null` وإلا `Assets.OpeningBatchLocked`؛ بصمة مطابقة؛ نفس تحققات الإنشاء.
Response: `{ runId, runNumber, assetsCount, totals }`

### `DELETE /{id}?rowVersion=` — حذف دفعة مسودة (قبل إنشاء القيد)
Guards: `Draft` وبلا قيد. Response: `Result`. أخطاء: `Assets.OpeningBatchNotFound`, `Assets.OpeningBatchLocked`.

### `POST /{id}/create-entry` — إنشاء مسودة القيد الافتتاحي (بدء دورة المحاسبة)
Request: `{ rowVersion }`
Guards: `Draft` أو `Posting` (استرداد D17)؛ سطور > 0؛ الفترة/السنة صالحتان؛ الحسابات الثلاثة محلولة وقابلة للترحيل؛ وجود طرف غير صفري بعد التجميع.
Effect: `Status = Posting` + حدث `OpeningAssetsPosted` (outbox) → مسودة قيد افتتاحي عبر `CreateSystemJournalEntryCommand`؛ يمر بعدها بمسار الإرسال/الموافقة/الترحيل. إعادة الطلب idempotent، والقيد الملغى يعيد الدفعة إلى `Draft`.
Response: `{ runId, runNumber, status: "Posting" }` — الحالة النهائية تُتابع من تفاصيل الدفعة.
Errors: `Assets.OpeningBatchEmpty`, `Assets.OpeningBatchLocked`, `Assets.OpeningBatchZeroValue`, `Assets.OpeningEquityAccountNotConfigured`, `Assets.PostingGateFailed`.

### `GET /` — قائمة الدفعات
Query: `status?`, `fiscalYearId?`, `search?` (رقم الدفعة/كود الأصل/اسمه), `page=1`, `pageSize=20`
Response: `PaginatedList<OpeningBatchSummary>`:
```json
{ "runId": 7, "runNumber": "DEP-000123", "openingDate": "2026-01-01",
  "fiscalYearId": 1, "fiscalYearName": "2026", "fiscalPeriodId": 12, "fiscalPeriodName": "فترة افتتاحية",
  "assetsCount": 120, "totalOriginalValue": 0, "totalOpeningAccumulatedDepreciation": 0,
  "totalNetBookValue": 0, "status": "Draft", "journalEntryId": null }
```
الإجماليات تُحسب من السطور (D3/FR-026) بلا عمود مخزّن.

### `GET /{id}` — تفاصيل الدفعة
Response: رأس الدفعة + `journalEntryId?` + `journalStatus?` (Draft/Submitted/Approved/Posted) + الإجماليات + الأسطر:
```json
{ "runId": 7, "runNumber": "DEP-000123", "status": "Draft", "openingDate": "2026-01-01",
  "fiscalYearId": 1, "fiscalPeriodId": 12, "notes": null, "journalEntryId": null, "journalStatus": null, "rowVersion": "...",
  "totals": { "assetsCount": 1, "totalOriginalValue": 100000, "totalOpeningAccumulatedDepreciation": 40000, "totalNetBookValue": 60000 },
  "lines": [ { "assetId": 55, "assetCode": "AST-000001", "assetName": "...", "assetTag": "T-1", "barcode": null, "serialNumber": "S-1",
               "assetGroupName": "...", "originalValue": 100000, "openingAccumulatedDepreciation": 40000,
               "netBookValue": 60000, "isFullyDepreciated": false, "assetStatus": "Draft" } ] }
```

### `POST /import/file/preview` — معاينة ملف Excel/CSV (P2، بلا حفظ)
Request: `multipart/form-data` — `file` (`.xlsx` أو `.csv`، حجم أقصى محدود في التنفيذ) + رأس الدفعة
Response: نفس شكل `POST /preview` + `parsedItems: OpeningAssetItem[]` (الصفوف المحلّلة المطبَّعة لإعادة العرض والتصحيح والحفظ) + `templateVersion`.
Errors: ملف غير مطابق/عمود مفقود/قيمة غير رقمية ⇒ رسالة عربية تحدد العنصر.

### `GET /import/template` — تنزيل القالب (P2)
Response: ملف `.xlsx` بعناوين أعمدة عربية مطابقة لـ`OpeningAssetItem` (بلا `assetId`).

## Shared Shapes

```text
OpeningAssetItem = {
  assetId?, name, description?, assetGroupId, locationId?, employeeId?,
  assetTag?, barcode?, serialNumber?, currencyId, exchangeRateId?,
  originalValue, acquisitionCost?, purchaseDate, depreciationStartDate, usefulLifeYears?,
  acquisitionType, notes?, openingAccumulatedDepreciation, attributeValues?
}
RowError = { rowIndex, field, code, messageAr }
Totals   = { assetsCount, totalOriginalValue, totalOpeningAccumulatedDepreciation, totalNetBookValue }
PreviewTotals = Totals + { validRows, invalidRows }
```

## تغيير عقد قائمة الأصول (إضافي غير كاسر)

`GET /api/Assets` (`AssetResponse` في القائمة) يضيف الحقلين المشتقين المحسوبين باستدعاء مجمّع واحد لمعرّفات الصفحة:
```text
accumulatedDepreciation, netBookValue
```
تُترك حقول التفاصيل الحالية كما هي (`AssetDetailResponse` يشمل أصلاً `AccumulatedDepreciation`, `CurrentValue`, `IsFullyDepreciated`).

## Error Codes (جديدة في `ErrorCodes.Assets`)

```text
OpeningBatchNotFound, OpeningBatchLocked, OpeningBatchEmpty,
InvalidOpeningBalance, DuplicateOpeningBalance, DuplicateAssetIdentifier, OpeningAssetIdentifierRequired,
OpeningPeriodInvalid, OpeningEquityAccountNotConfigured, OpeningPreviewStale,
OpeningAssetLocked, OpeningBatchZeroValue, OpeningEntryReversalNotAllowed
```

## Internal Accounting Contract (غير معرَّض كـHTTP)

- `CreateSystemJournalEntryCommand` (Accounting): أمر داخلي موثوق للقيود المنظومية — بلا `[Authorize]`/مستخدم HTTP، `IsSystemGenerated = true`، يقبل سطوراً مجمّعة موسومة بـ`AssetDepreciationRunId` ويرفض الأطراف الصفرية أو قيداً بلا سطور. يُستدعى حصراً من `OpeningAssetsPostedHandler` (outbox) ولا يُربط بأي نقطة نهاية.
- `ReverseJournalEntryCommand` (قائم): يُضاف إليه حارس يرفض عكس أي قيد مرتبط بدفعة افتتاحية (`AssetDepreciationRunId` على سطوره) برمز `Assets.OpeningEntryReversalNotAllowed`.

## Client Regeneration

أي تغيير في العقود يستلزم: `dotnet build src/Web/Web.csproj -p:OpenApiGenerateDocumentsOnBuild=true` ثم `npm run generate-api` من `src/Web/ClientApp`؛ يُلتزم `src/web-api-client.ts` الناتج ولا يُحرَّر يدوياً.
