import type { DocumentStatus, OperationType, ProcessingState } from '../../shared/status';

export type { DocumentStatus, OperationType, ProcessingState };

export interface PaginatedList<T> {
  items: T[];
  totalCount: number;
  page: number;
  pageSize: number;
  totalPages: number;
  hasPreviousPage: boolean;
  hasNextPage: boolean;
}

// ── Shared operation surface ─────────────────────────────────────────────────

export interface AssetOperationListResponse {
  assetOperationId: number;
  operationNumber: string;
  operationType: OperationType;
  status: DocumentStatus;
  operationDate: string;
  fiscalPeriodId?: number;
  createdByUserId?: number;
  createdByName?: string;
  approvedByUserId?: number;
  approvedByName?: string;
  organizationalUnitId?: number;
  organizationalUnitName?: string;
  lineCount: number;
  hasReversal: boolean;
  lastModified?: string;
}

export interface ReviewQueueItemResponse {
  assetOperationId: number;
  operationNumber: string;
  operationType: OperationType;
  status: DocumentStatus;
  operationDate: string;
  createdByUserId?: number;
  createdByName?: string;
  submittedAt?: string;
  organizationalUnitId?: number;
  organizationalUnitName?: string;
  lineCount: number;
}

export interface AssetProcessingStageStatus {
  stage: string;
  effect: string;
  state: ProcessingState;
  outboxMessageId?: number;
  lastAttemptAt?: string;
  errorCode?: string;
  message?: string;
  traceId?: string;
  retryCount: number;
}

export interface AssetOperationProcessingStatus {
  assetOperationId: number;
  stages: AssetProcessingStageStatus[];
  state: ProcessingState;
}

export interface OperationByIdResponse {
  assetOperationId: number;
  operationNumber: string;
  operationType: OperationType;
  status: DocumentStatus;
  operationDate: string;
  fiscalPeriodId?: number;
  approvedAt?: string;
  executedAt?: string;
  processing: AssetOperationProcessingStatus;
}

export interface ProcessingStatusItem {
  assetOperationId: number;
  operationNumber: string;
  operationType: OperationType;
  status: DocumentStatus;
  executedAt?: string;
  processing: AssetOperationProcessingStatus;
}

export interface OperationHistoryItemResponse {
  id: number;
  approvalStep: number;
  action: string;
  decision?: string;
  approverUserId?: number;
  approverName?: string;
  decisionAt?: string;
  requiredRole?: string;
  reason?: string;
}

export interface JournalLinkResponse {
  id: number;
  assetOperationId: number;
  journalEntryId: number;
  entryNumber?: string;
  entryStatus?: string;
  linkPurpose: string;
  journalEntryType: string;
  journalEntryLineId?: number;
  journalEntryLineAccountCode?: string;
  assetRegistrationLineId?: number;
  assetCode?: string;
  allocationRole?: string;
  allocatedBaseAmount?: number;
  operationCountOnEntry: number;
}

export interface OperationJournalLinksResponse {
  assetOperationId: number;
  links: JournalLinkResponse[];
  totalAllocatedBaseAmount: number;
  isLinkedToSharedEntry: boolean;
}

export interface ReverseOperationResponse {
  assetOperationId: number;
}

// ── Asset history ────────────────────────────────────────────────────────────

export interface AssetHistoryEntryResponse {
  assetOperationId: number;
  operationNumber: string;
  operationType: OperationType;
  operationDate: string;
  status: DocumentStatus;
  isReversal: boolean;
  reversalOfOperationId?: number;
  reason?: string;
}

// ── Receipts ─────────────────────────────────────────────────────────────────

export interface AssetReceiptListResponse {
  assetOperationId: number;
  operationNumber: string;
  operationType: OperationType;
  status: DocumentStatus;
  operationDate: string;
  sourceType: string;
  sourcePurchaseOrderId?: number;
  locationId: number;
  locationName?: string;
  receivedByEmployeeId: number;
  receivedByEmployeeName?: string;
  handoverReference?: string;
  receivedAt?: string;
  lineCount: number;
  acceptedLineCount: number;
  rejectedLineCount: number;
  pendingInspectionLineCount: number;
}

export interface AssetReceiptLineResponse {
  id: number;
  lineNumber: number;
  sourceStockTransactionId?: number;
  sourcePurchaseOrderDetailId?: number;
  assetId?: number;
  assetCode?: string;
  description: string;
  serialNumber?: string;
  condition?: string;
  inspectionStatus: string;
  rejectionReason?: string;
  notes?: string;
  registeredByOperationId?: number;
  registeredByOperationNumber?: string;
}

export interface AssetReceiptDetailResponse {
  assetOperationId: number;
  operationNumber: string;
  operationType: OperationType;
  status: DocumentStatus;
  operationDate: string;
  sourceType: string;
  sourcePurchaseOrderId?: number;
  sourcePurchaseOrderNumber?: string;
  sourcePartyId?: number;
  sourcePartyName?: string;
  locationId: number;
  locationName?: string;
  receivedByEmployeeId: number;
  receivedByEmployeeName?: string;
  receivedAt?: string;
  handoverReference?: string;
  notes?: string;
  lines: AssetReceiptLineResponse[];
  rowVersion: string;
}

export interface PagedReceiptDetail {
  receipt: AssetReceiptDetailResponse;
  lines: AssetReceiptLineResponse[];
  totalLineCount: number;
  linePage: number;
  linePageSize: number;
}

export interface CreateReceiptRequest {
  operationDate: string;
  sourceType: string;
  locationId: number;
  receivedByEmployeeId: number;
  sourcePurchaseOrderId?: number;
  sourcePartyId?: number;
  handoverReference?: string;
  notes?: string;
}

export interface AddReceiptLineRequest {
  sourceStockTransactionId?: number;
  sourcePurchaseOrderDetailId?: number;
  description: string;
  serialNumber?: string;
  notes?: string;
}

// ── Registrations ────────────────────────────────────────────────────────────

export interface AssetRegistrationListResponse {
  assetOperationId: number;
  operationNumber: string;
  operationType: OperationType;
  status: DocumentStatus;
  operationDate: string;
  sourceType: string;
  counterAccountId: number;
  counterAccountName?: string;
  documentNumber?: string;
  lineCount: number;
  totalRecognizedCost: number;
  totalPurchaseCost: number;
  totalAdditionalCosts: number;
}

export interface AssetRegistrationLineResponse {
  id: number;
  lineNumber: number;
  assetId: number;
  assetCode?: string;
  sourceAssetReceiptLineId?: number;
  sourceCountLineId?: number;
  acquisitionType: string;
  acquisitionDate?: string;
  sourcePartyId?: number;
  documentNumber?: string;
  purchaseCost?: number;
  /** DEP-043: سعر الوحدة المجمَّد على السطر؛ التكلفة = سعر الوحدة × الكمية. */
  unitPrice?: number;
  /** DEP-043: الكمية المجمَّدة على السطر وقت الإضافة والتنفيذ. */
  quantity: number;
  additionalCosts: number;
  measurementAmount?: number;
  baseCurrencyId: number;
  recognizedCost?: number;
  accumulatedDepreciation: number;
  accumulatedImpairment: number;
  residualValueBaseAmount?: number;
  availableForUseDate?: string;
  notes?: string;
}

export interface AssetRegistrationDetailResponse {
  assetOperationId: number;
  operationNumber: string;
  operationType: OperationType;
  status: DocumentStatus;
  operationDate: string;
  sourceType: string;
  counterAccountId: number;
  counterAccountName?: string;
  documentNumber?: string;
  notes?: string;
  lineCount: number;
  totalRecognizedCost: number;
  lines: AssetRegistrationLineResponse[];
  rowVersion: string;
  processingState?: string;
  approvedAt?: string;
  executedAt?: string;
}

export interface PagedRegistrationDetail {
  registration: AssetRegistrationDetailResponse;
  lines: AssetRegistrationLineResponse[];
  totalLineCount: number;
  linePage: number;
  linePageSize: number;
}

export interface CreateRegistrationRequest {
  operationDate: string;
  sourceType: string;
  counterAccountId: number;
  documentNumber?: string;
  notes?: string;
}

export interface AddRegistrationLineRequest {
  assetId?: number;
  sourceAssetReceiptLineId?: number;
  sourceCountLineId?: number;
  assetGroupId?: number;
  acquisitionType: string;
  acquisitionDate?: string;
  sourcePartyId?: number;
  documentNumber?: string;
  purchaseCost?: number;
  /** DEP-043: سعر الوحدة لسطر الشراء المباشر؛ تُحتسب منه التكلفة بالكمية. */
  unitPrice?: number;
  /** DEP-043: الكمية المعلنة للسطر؛ 0 أو الغياب يعني استخدام كمية البطاقة. */
  quantity?: number;
  additionalCosts: number;
  measurementAmount?: number;
  accumulatedDepreciation: number;
  accumulatedImpairment: number;
  residualValueBaseAmount?: number;
  availableForUseDate?: string;
  notes?: string;
}

// ── Transfers ────────────────────────────────────────────────────────────────

export interface TransferListResponse {
  assetOperationId: number;
  operationNumber: string;
  status: DocumentStatus;
  operationDate: string;
  lineCount: number;
  reason?: string;
}

export interface TransferLineResponse {
  lineNumber: number;
  assetId: number;
  assetCode: string;
  fromLocationId?: number;
  fromLocationName?: string;
  toLocationId?: number;
  toLocationName?: string;
  fromEmployeeId?: number;
  fromEmployeeName?: string;
  toEmployeeId?: number;
  toEmployeeName?: string;
  fromDepartmentId?: number;
  fromDepartmentName?: string;
  toDepartmentId?: number;
  toDepartmentName?: string;
  occurredAt?: string;
  notes?: string;
}

export interface TransferDetailResponse {
  assetOperationId: number;
  operationNumber: string;
  status: DocumentStatus;
  operationDate: string;
  reason?: string;
  notes?: string;
  lineCount: number;
  rowVersion: string;
}

export interface PagedTransferDetail {
  transfer: TransferDetailResponse;
  lines: TransferLineResponse[];
  totalLineCount: number;
  linePage: number;
  linePageSize: number;
}

export interface TransferDestinationRequest {
  isSpecified: boolean;
  value?: number;
}

export interface TransferLineRequest {
  assetId: number;
  toLocation: TransferDestinationRequest;
  toEmployee: TransferDestinationRequest;
  toDepartment: TransferDestinationRequest;
  notes?: string;
}

export interface CreateTransferRequest {
  lines: TransferLineRequest[];
  operationDate?: string;
  reason?: string;
  notes?: string;
}

export interface UpdateTransferRequest extends CreateTransferRequest {
  rowVersion: string;
}

// ── Disposals ────────────────────────────────────────────────────────────────

export interface DisposalListResponse {
  assetOperationId: number;
  operationNumber: string;
  status: DocumentStatus;
  operationDate: string;
  decisionReference: string;
  lineCount: number;
  totalGainOrLoss: number;
  reason?: string;
}

export interface DisposalLineResponse {
  lineNumber: number;
  assetId: number;
  assetCode: string;
  disposalMethod: string;
  grossAmountAtDisposal: number;
  accumulatedDepreciationAtDisposal: number;
  accumulatedImpairmentAtDisposal: number;
  bookValueAtDisposal: number;
  recipientPartyId?: number;
  saleCurrencyId?: number;
  saleProceeds?: number;
  exchangeRateToBase?: number;
  saleProceedsBase: number;
  disposalCostBase: number;
  netProceedsBase: number;
  gainOrLoss: number;
  exclusionDocumentReference?: string;
  notes?: string;
}

export interface DisposalDetailResponse {
  assetOperationId: number;
  operationNumber: string;
  status: DocumentStatus;
  operationDate: string;
  decisionReference: string;
  reason?: string;
  notes?: string;
  lineCount: number;
  totalGainOrLoss: number;
  rowVersion: string;
}

export interface PagedDisposalDetail {
  disposal: DisposalDetailResponse;
  lines: DisposalLineResponse[];
  totalLineCount: number;
  linePage: number;
  linePageSize: number;
}

export interface DisposalLineRequest {
  assetId: number;
  disposalMethod: string;
  saleProceeds?: number;
  saleCurrencyId?: number;
  exchangeRateToBase?: number;
  disposalCostBase: number;
  recipientPartyId?: number;
  exclusionDocumentReference?: string;
  notes?: string;
}

export interface CreateDisposalRequest {
  decisionReference: string;
  lines: DisposalLineRequest[];
  operationDate?: string;
  reason?: string;
  notes?: string;
}

// ── Revaluations ─────────────────────────────────────────────────────────────

export interface RevaluationListResponse {
  assetOperationId: number;
  operationNumber: string;
  status: DocumentStatus;
  operationDate: string;
  assetGroupId: number;
  groupCode: string;
  groupName: string;
  measurementBasis: string;
  appraiserName: string;
  reportNumber: string;
  reportDate: string;
  lineCount: number;
  totalRevaluationAmount: number;
}

export interface RevaluationLineResponse {
  lineNumber: number;
  assetId: number;
  assetCode: string;
  oldGrossAmount: number;
  oldAccumulatedDepreciation: number;
  oldAccumulatedImpairment: number;
  oldBookValue: number;
  newGrossAmount: number;
  newAccumulatedDepreciation: number;
  newAccumulatedImpairment: number;
  newBookValue: number;
  revaluationAmount: number;
  reserveImpact: number;
  surplusDeficitImpact: number;
  notes?: string;
}

export interface RevaluationDetailResponse {
  assetOperationId: number;
  operationNumber: string;
  status: DocumentStatus;
  operationDate: string;
  assetGroupId: number;
  groupCode: string;
  groupName: string;
  measurementBasis: string;
  accumulatedAmountsTreatment: string;
  appraiserName: string;
  reportNumber: string;
  reportDate: string;
  lineCount: number;
  totalRevaluationAmount: number;
  totalReserveImpact: number;
  totalSurplusDeficitImpact: number;
  rowVersion: string;
}

export interface PagedRevaluationDetail {
  revaluation: RevaluationDetailResponse;
  lines: RevaluationLineResponse[];
  totalLineCount: number;
  linePage: number;
  linePageSize: number;
}

export interface CreateRevaluationRequest {
  assetGroupId: number;
  measurementBasis: string;
  accumulatedAmountsTreatment: string;
  appraiserName: string;
  reportNumber: string;
  reportDate: string;
  operationDate?: string;
}

export interface AddRevaluationLineRequest {
  assetId: number;
  newGrossAmount: number;
  newAccumulatedDepreciation: number;
  newAccumulatedImpairment: number;
  newBookValue: number;
  notes?: string;
}

// ── Impairments ──────────────────────────────────────────────────────────────

export interface ImpairmentListResponse {
  assetOperationId: number;
  operationNumber: string;
  status: DocumentStatus;
  operationDate: string;
  impairmentAction: string;
  assessmentBasis: string;
  assessorName: string;
  reportNumber: string;
  reportDate: string;
  lineCount: number;
  totalAmount: number;
}

export interface ImpairmentLineResponse {
  lineNumber: number;
  assetId: number;
  assetCode: string;
  carryingAmountBefore: number;
  accumulatedImpairmentBefore: number;
  recoverableAmount: number;
  amount: number;
  carryingAmountAfter: number;
  recoveryCeiling?: number;
  reserveImpact: number;
  surplusDeficitImpact: number;
  reason: string;
  notes?: string;
}

export interface ImpairmentDetailResponse {
  assetOperationId: number;
  operationNumber: string;
  status: DocumentStatus;
  operationDate: string;
  impairmentAction: string;
  assessmentBasis: string;
  assessorName: string;
  reportNumber: string;
  reportDate: string;
  lineCount: number;
  totalAmount: number;
  totalReserveImpact: number;
  totalSurplusDeficitImpact: number;
  rowVersion: string;
}

export interface PagedImpairmentDetail {
  impairment: ImpairmentDetailResponse;
  lines: ImpairmentLineResponse[];
  totalLineCount: number;
  linePage: number;
  linePageSize: number;
}

export interface CreateImpairmentRequest {
  impairmentAction: string;
  assessmentBasis: string;
  assessorName: string;
  reportNumber: string;
  reportDate: string;
  operationDate?: string;
}

export interface AddImpairmentLineRequest {
  assetId: number;
  amount: number;
  recoverableAmount: number;
  recoveryCeiling?: number;
  reason: string;
  notes?: string;
}

// ── Depreciation ─────────────────────────────────────────────────────────────

export interface DepreciationRunListResponse {
  assetOperationId: number;
  operationNumber: string;
  status: DocumentStatus;
  operationDate: string;
  fiscalPeriodId?: number;
  periodFrom: string;
  periodTo: string;
  missedPeriodsPolicy?: string;
  processedAssetCount: number;
  lineCount: number;
  totalAmount: number;
  rowVersion: string;
}

export interface DepreciationRunResponse {
  assetOperationId: number;
  operationNumber: string;
  status: DocumentStatus;
  operationDate: string;
  fiscalPeriodId?: number;
  periodFrom: string;
  periodTo: string;
  missedPeriodsPolicy?: string;
  processedAssetCount: number;
  lineCount: number;
  totalAmount: number;
  rowVersion: string;
}

export interface DepreciationLineResponse {
  lineNumber: number;
  assetId: number;
  assetCode: string;
  assetName: string;
  method: string;
  calculationFrom: string;
  calculationTo: string;
  carryingAmountBefore: number;
  accumulatedDepreciationBefore: number;
  residualValue: number;
  remainingLifeMonths?: number;
  depreciationRate?: number;
  unitsUsed?: number;
  remainingUnitsBefore?: number;
  prorationConvention: string;
  amount: number;
  notes?: string;
}

export interface DepreciationPreviewLine {
  assetId: number;
  assetCode: string;
  assetName: string;
  method: string;
  calculationFrom: string;
  calculationTo: string;
  carryingAmountBefore: number;
  accumulatedDepreciationBefore: number;
  residualValue: number;
  amount: number;
}

export interface PreviewDepreciationResult {
  lines: DepreciationPreviewLine[];
  skippedCount: number;
  totalCount: number;
}

export interface DepreciationUnitsRequest {
  assetId: number;
  unitsUsed: number;
  remainingUnitsBefore: number;
}

export interface RunDepreciationRequest {
  assetOperationId?: number;
  periodFrom: string;
  periodTo: string;
  missedPeriodsPolicy?: string;
  assetGroupId?: number;
  units?: DepreciationUnitsRequest[];
  batchSize?: number;
}

export interface PreviewDepreciationRequest {
  periodFrom: string;
  periodTo: string;
  missedPeriodsPolicy?: string;
  assetGroupId?: number;
  units?: DepreciationUnitsRequest[];
}

// ── Counts ───────────────────────────────────────────────────────────────────

export interface CountListResponse {
  assetOperationId: number;
  operationNumber: string;
  status: DocumentStatus;
  operationDate: string;
  countType: string;
  resolvedScopeLabel: string;
  snapshotAt: string;
  totalLines: number;
  foundCount: number;
  notFoundCount: number;
  unverifiableCount: number;
  notExaminedCount: number;
  reviewedAt?: string;
  completedAt?: string;
  rowVersion: string;
}

export interface CountDetailResponse {
  assetOperationId: number;
  operationNumber: string;
  operationDate: string;
  status: DocumentStatus;
  countType: string;
  resolvedScopeLabel: string;
  locationId?: number;
  locationName?: string;
  departmentId?: number;
  departmentName?: string;
  snapshotAt: string;
  startedAt?: string;
  reviewedById?: number;
  reviewedByName?: string;
  reviewedAt?: string;
  completedAt?: string;
  totalLines: number;
  foundCount: number;
  notFoundCount: number;
  unverifiableCount: number;
  notExaminedCount: number;
  rowVersion: string;
}

export interface CountLineResponse {
  id: number;
  lineNumber: number;
  assetId?: number;
  assetCode?: string;
  assetName?: string;
  unregisteredDescription?: string;
  observedSerialNumber?: string;
  systemLocationId?: number;
  systemLocationName?: string;
  physicalLocationId?: number;
  physicalLocationName?: string;
  systemEmployeeId?: number;
  systemEmployeeName?: string;
  physicalEmployeeId?: number;
  physicalEmployeeName?: string;
  systemDepartmentId?: number;
  systemDepartmentName?: string;
  physicalDepartmentId?: number;
  physicalDepartmentName?: string;
  systemCondition?: string;
  physicalCondition?: string;
  foundState: string;
  isMatch?: boolean;
  countedById?: number;
  countedAt?: string;
  discrepancyNotes?: string;
  assetRegistrationOperationId?: number;
  rowVersion: string;
}

export interface StartCountRequest {
  operationDate: string;
  countType: string;
  locationId?: number;
  departmentId?: number;
  notes?: string;
}

export interface RecordCountLineRequest {
  assetId?: number;
  unregisteredDescription?: string;
  observedSerialNumber?: string;
  physicalLocationId?: number;
  physicalEmployeeId?: number;
  physicalDepartmentId?: number;
  physicalCondition?: string;
  foundState: string;
  discrepancyNotes?: string;
}

export interface UpdateCountLineRequest extends Omit<RecordCountLineRequest, 'assetId'> {
  rowVersion: string;
}

export interface CountImportResult {
  processedRows: number;
  updatedLines: number;
  createdLines: number;
  rowVersion: string;
}

// ── Cost additions ───────────────────────────────────────────────────────────

/** DEP-043: رأس المستند هو المستند كله — أصل واحد، بلا جدول سطور. */
export interface CostAdditionListResponse {
  assetOperationId: number;
  operationNumber: string;
  status: DocumentStatus;
  operationDate: string;
  assetId: number;
  assetCode: string;
  assetName: string;
  amount: number;
  currencyId: number;
  currencyName: string;
  amountBase?: number;
  counterAccountId: number;
  counterAccountName: string;
  documentNumber?: string;
  documentDate?: string;
}

export interface CostAdditionDetailResponse {
  assetOperationId: number;
  operationNumber: string;
  status: DocumentStatus;
  operationDate: string;
  assetId: number;
  assetCode: string;
  assetName: string;
  assetGroupId: number;
  assetGroupName: string;
  amount: number;
  currencyId: number;
  currencyCode: string;
  currencyName: string;
  exchangeRate?: number;
  exchangeRateDate?: string;
  amountBase?: number;
  counterAccountId: number;
  counterAccountCode: string;
  counterAccountName: string;
  documentNumber?: string;
  documentDate?: string;
  notes?: string;
  rowVersion: string;
}

export interface CreateCostAdditionRequest {
  assetId: number;
  amount: number;
  currencyId: number;
  counterAccountId: number;
  documentNumber?: string;
  documentDate?: string;
  notes?: string;
  operationDate?: string;
}

export interface UpdateCostAdditionRequest {
  assetId: number;
  amount: number;
  currencyId: number;
  counterAccountId: number;
  operationDate: string;
  documentNumber?: string;
  documentDate?: string;
  notes?: string;
  rowVersion: string;
}
