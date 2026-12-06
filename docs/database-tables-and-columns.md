# جداول قاعدة البيانات وأعمدتها

هذه القائمة مستخرجة من نموذج EF Core الحالي في src/Infrastructure/Data/Migrations/ApplicationDbContextModelSnapshot.cs، وليست استعلامًا على قاعدة بيانات حية. تعرض أسماء الجداول وأعمدتها كما يعرّفها النموذج، ولا تعرض الأنواع أو القيود أو الفهارس.

للاسم العربي المقترح لكل اسم عمود إنجليزي، راجع [قاموس أسماء الأعمدة](database-column-dictionary.md). الاسم الإنجليزي هو الاسم التقني الفعلي، والعربي تسمية عرض وتوثيق.

الإجمالي: 115 جدولًا، 1743 عمودًا.

## الحسابات

| الجدول | الأعمدة |
|---|---|
| AccountGroups | Id, Code, Created, CreatedBy, Description, IsActive, LastModified, LastModifiedBy, Level, Name, NormalBalance, ParentId, RowVersion, Type |
| Accounts | Id, AccountGroupId, Code, Created, CreatedBy, CurrencyId, Description, IsActive, IsPostable, IsReconcilable, LastModified, LastModifiedBy, Level, Name, NormalBalance, ParentId, RowVersion |
| JournalEntries | Id, ApprovedLinesHash, CancelledAt, CancelledById, Created, CreatedBy, DocumentDate, EntryNumber, EntryStatus, EntryType, FiscalYearId, IsSystemGenerated, JournalId, LastModified, LastModifiedBy, Narration, PeriodId, PostedAt, PostedById, PostingDate, Ref, ReversalOfId, ReversalReason, RowVersion, SourceAttempt, SourceId, SourceOperation, SourceType |
| JournalEntryLines | Id, AccountId, CostCenterId, Created, CreatedBy, Credit, CurrencyId, Debit, Description, ExchangeRate, JournalEntryId, LastModified, LastModifiedBy, PaymentOrderId, RowVersion, Sequence |
| JournalEntryTemplateLines | Id, AccountId, CostCenterId, Created, CreatedBy, Credit, CurrencyId, Debit, Description, ExchangeRate, LastModified, LastModifiedBy, LineRole, RowVersion, Sequence, TemplateId |
| JournalEntryTemplates | Id, Created, CreatedBy, Description, IsActive, IsSystemTemplate, JournalId, LastModified, LastModifiedBy, RowVersion, SystemKey, TemplateName, TemplateType |
| Journals | Id, AccountId, AllowForeignCurrency, Code, Created, CreatedBy, IsActive, LastModified, LastModifiedBy, Name, RequireApprovalBeforePosting, RowVersion, SequenceId, SuspenseAccountId, Type |
| RecurringEntries | Id, Amount, CostCenterId, Created, CreatedBy, CurrencyId, DescriptionTemplate, EndDate, EntryNumber, Frequency, FundId, GeneratedJournalEntryId, IsActive, JournalId, LastExecutedAt, LastModified, LastModifiedBy, Name, NextExecutionDate, ProjectId, RowVersion, StartDate, Status, TemplateId |

## الأصول

| الجدول | الأعمدة |
|---|---|
| AssetAttributeDefinitions | Id, AttributeDataType, Code, Created, CreatedBy, Description, IsActive, LastModified, LastModifiedBy, Name, RowVersion, SortOrder, Unit |
| AssetAttributeValues | Id, AssetAttributeDefinitionId, AssetId, BooleanValue, Created, CreatedBy, DateValue, DecimalValue, IntegerValue, LastModified, LastModifiedBy, RowVersion, TextValue |
| AssetCountLines | Id, AssetId, AssetOperationId, AssetRegistrationOperationId, CountedAt, CountedById, DiscrepancyNotes, FoundState, IsMatch, LineNumber, ObservedSerialNumber, PhysicalCondition, PhysicalDepartmentId, PhysicalEmployeeId, PhysicalLocationId, RowVersion, SystemCondition, SystemDepartmentId, SystemEmployeeId, SystemLocationId, UnregisteredDescription |
| AssetCounts | AssetOperationId, CompletedAt, CountType, DepartmentId, LocationId, ResolvedScopeLabel, ReviewedAt, ReviewedById, SnapshotAt, StartedAt |
| AssetDepreciationLines | Id, AccumulatedDepreciationBefore, Amount, AssetId, AssetOperationId, CalculationFrom, CalculationTo, CarryingAmountBefore, DepreciationRate, LineNumber, Method, Notes, ProrationConvention, RemainingLifeMonths, RemainingUnitsBefore, ResidualValue, RowVersion, UnitsUsed |
| AssetDepreciationRuns | AssetOperationId, MissedPeriodsPolicy, PeriodFrom, PeriodTo |
| AssetDisposalLines | Id, AccumulatedDepreciationAtDisposal, AccumulatedImpairmentAtDisposal, AssetId, AssetOperationId, BookValueAtDisposal, DisposalCostBase, DisposalMethod, ExchangeRateToBase, ExclusionDocumentReference, GainOrLoss, GrossAmountAtDisposal, LineNumber, NetProceedsBase, Notes, RecipientPartyId, RowVersion, SaleCurrencyId, SaleProceeds, SaleProceedsBase |
| AssetDisposals | AssetOperationId, DecisionReference |
| AssetGroupAttributes | AssetGroupId, AssetAttributeDefinitionId, IsRequired, SortOrder |
| AssetGroups | Id, AccumulatedDepreciationAccountId, AccumulatedImpairmentAccountId, AssetAccountId, AssetCategory, Code, Created, CreatedBy, DefaultUsefulLifeYears, DepreciationExpenseAccountId, DepreciationMethod, DepreciationRate, Description, DisposalAccountId, IsActive, IsDepreciable, LastModified, LastModifiedBy, Name, ParentAssetGroupId, ResidualValuePercentage, RowVersion |
| AssetImpairmentLines | Id, AccumulatedImpairmentBefore, Amount, AssetId, AssetOperationId, CarryingAmountAfter, CarryingAmountBefore, LineNumber, Notes, Reason, RecoverableAmount, RecoveryCeiling, ReserveImpact, RowVersion, SurplusDeficitImpact |
| AssetImpairments | AssetOperationId, AssessmentBasis, AssessorName, ImpairmentAction, ReportDate, ReportNumber |
| AssetOperationJournalEntries | Id, AllocatedBaseAmount, AllocationRole, AssetOperationId, AssetRegistrationLineId, JournalEntryId, JournalEntryLineId, JournalEntryType, LinkPurpose |
| AssetOperations | Id, ApprovedAt, ApprovedById, Created, CreatedBy, ExecutedAt, ExecutedById, FiscalPeriodId, LastModified, LastModifiedBy, Notes, OperationDate, OperationNumber, OperationType, Reason, ReversalOfOperationId, RowVersion, SourceOperationId, Status |
| AssetReceiptLines | Id, AssetId, AssetOperationId, Condition, Description, InspectedAt, InspectedById, InspectionStatus, LineNumber, Notes, RejectionReason, RowVersion, SerialNumber, SourcePurchaseOrderDetailId, SourceStockTransactionId |
| AssetReceipts | AssetOperationId, HandoverReference, LocationId, ReceivedAt, ReceivedByEmployeeId, SourcePartyId, SourcePurchaseOrderId, SourceType |
| AssetRegistrationLines | Id, AccumulatedDepreciation, AccumulatedImpairment, AcquisitionDate, AcquisitionType, AdditionalCosts, AssetId, AssetOperationId, AvailableForUseDate, BaseCurrencyId, CurrencyId, DocumentNumber, ExchangeRate, ExchangeRateDate, LineNumber, MeasurementAmount, Notes, PurchaseCost, RecognizedCost, ResidualValueBaseAmount, RowVersion, SourceAssetReceiptLineId, SourceCountLineId, SourcePartyId |
| AssetRegistrations | AssetOperationId, AccountingMode, CounterAccountId, DocumentNumber, SourceType |
| AssetRevaluationLines | Id, AssetId, AssetOperationId, LineNumber, NewAccumulatedDepreciation, NewAccumulatedImpairment, NewBookValue, NewGrossAmount, Notes, OldAccumulatedDepreciation, OldAccumulatedImpairment, OldBookValue, OldGrossAmount, ReserveImpact, RevaluationAmount, RowVersion, SurplusDeficitImpact |
| AssetRevaluations | AssetOperationId, AccumulatedAmountsTreatment, AppraiserName, AssetGroupId, MeasurementBasis, ReportDate, ReportNumber |
| Assets | Id, AssetGroupId, AssetTag, AvailableForUseDate, Barcode, Code, Condition, Created, CreatedBy, DepartmentId, DepreciationStartDate, Description, EmployeeId, IsActive, ItemId, LastModified, LastModifiedBy, LocationId, Name, Notes, RowVersion, SerialNumber, Status, UsefulLifeYears |
| AssetTransferLines | Id, AssetId, AssetOperationId, FromDepartmentId, FromEmployeeId, FromLocationId, LineNumber, Notes, OccurredAt, RowVersion, ToDepartmentId, ToEmployeeId, ToLocationId |
| AssetTransfers | AssetOperationId |

## المهام الخلفية

| الجدول | الأعمدة |
|---|---|
| BackgroundJobDefinitions | Id, Created, CreatedBy, DisplayName, IsActive, LastModified, LastModifiedBy, MaxRetries, RowVersion, ScheduleType, ScheduleValue, TimeoutSeconds, TypeName |
| BackgroundJobExecutionLogs | Id, AttemptNumber, CompletedAt, Created, CreatedBy, ErrorMessage, JobInstanceId, LastModified, LastModifiedBy, RowVersion, StackTrace, StartedAt, Status |
| BackgroundJobInstances | Id, CompletedAt, Created, CreatedBy, ErrorMessage, IdempotencyKey, JobDefinitionId, LastModified, LastModifiedBy, RetryCount, RowVersion, ScheduledAt, StartedAt, Status, TriggeredBy |

## الخدمات المصرفية

| الجدول | الأعمدة |
|---|---|
| BankReconciliationLines | Id, Amount, BankStatementLineId, Created, CreatedBy, Description, JournalEntryLineId, LastModified, LastModifiedBy, LineType, ReconciliationId, RowVersion, Status |
| BankReconciliations | Id, AdjustedBalance, ApprovedById, BankAccountId, BookBalance, Created, CreatedBy, Difference, LastModified, LastModifiedBy, PreparedById, ReconciliationDate, RejectionReason, RowVersion, StatementBalance, StatementId, Status |
| BankStatementLines | Id, Balance, Created, CreatedBy, Credit, Debit, Description, IsReconciled, JournalEntryLineId, LastModified, LastModifiedBy, LineNumber, Reference, RowVersion, StatementId, TransactionDate |
| BankStatements | Id, BalanceEnd, BalanceEndComputed, BalanceStart, BankAccountId, Created, CreatedBy, ImportSource, JournalId, LastModified, LastModifiedBy, Name, RowVersion, StatementDate, Status |

## الموازنات

| الجدول | الأعمدة |
|---|---|
| BudgetClassifications | Id, ClassificationLevel, Code, Created, CreatedBy, IsActive, LastModified, LastModifiedBy, Name, ParentId, RowVersion |
| BudgetItemAllocations | Id, ApprovedAmount, BudgetId, BudgetItemId, Created, CreatedBy, LastModified, LastModifiedBy, ProposedAmount, Remarks, RowVersion |
| BudgetItemMonthlyPlans | Id, BudgetItemId, Created, CreatedBy, FiscalPeriodId, LastModified, LastModifiedBy, PlannedAmount, RowVersion |
| BudgetItems | Id, AccountId, AllowOverrun, BudgetClassificationId, BudgetId, ControlMethod, CostCenterId, Created, CreatedBy, IsActive, ItemCode, ItemName, LastModified, LastModifiedBy, ParentId, Remarks, RowVersion |
| Budgets | Id, AllowOverrun, ApprovedAt, ApprovedBy, BudgetName, BudgetNumber, BudgetTypeId, ClosedAt, ClosedBy, Created, CreatedBy, Description, EffectiveFrom, EffectiveTo, FiscalYearId, FundId, LastModified, LastModifiedBy, RowVersion, Status |
| BudgetTransactions | Id, Amount, ApprovedAt, ApprovedBy, BudgetId, BudgetItemAllocationId, Created, CreatedBy, Description, Direction, DocumentId, DocumentType, LastModified, LastModifiedBy, PostedAt, PostedBy, RowVersion, Status, TransactionDate, TransactionNumber, TransactionType |
| BudgetTypes | Id, AllowOverrun, Code, ControlMethod, Created, CreatedBy, Description, IsActive, LastModified, LastModifiedBy, Name, RowVersion |
| EncumbranceLines | Id, Amount, BudgetItemId, CancelledAmount, Description, EncumbranceId, LiquidatedAmount, RowVersion |
| Encumbrances | Id, Created, CreatedBy, Description, DocumentId, DocumentType, EncumbranceDate, EncumbranceNumber, EncumbranceType, LastModified, LastModifiedBy, PostedAt, PostedBy, PurchaseOrderId, ReversalOfId, ReversalReason, RowVersion, Status, TotalAmount, VendorPartyId |
| FinalAccountLines | Id, ActualAmount, Dimension, DimensionCode, DimensionId, DimensionName, EncumberedAmount, FinalAccountId, OriginalBudgetAmount, RevisedBudgetAmount, RowVersion, VarianceAmount |
| FinalAccounts | Id, Created, CreatedBy, FiscalYearId, FundId, GeneratedAt, GeneratedById, IssuedAt, IssuedById, LastModified, LastModifiedBy, ReviewedAt, ReviewedById, RowVersion, Status, YearClosingRunId |
| Funds | Id, Created, CreatedBy, CurrencyId, DefaultRevenueAccountId, Description, FundCategory, FundName, FundNumber, FundType, IsActive, LastModified, LastModifiedBy, LegalAuthority, RowVersion |
| YearClosingRuns | Id, CompletedAt, Created, CreatedBy, FiscalYearId, FundId, LapsedAppropriationTotal, LapsedEncumbranceTotal, LastModified, LastModifiedBy, ReversalReason, ReversalRunId, RowVersion, RunById, RunType, StartedAt, Status |

## اللجان

| الجدول | الأعمدة |
|---|---|
| CommitteeAssignments | Id, ActualSignaturesCount, AssignmentDate, AssignmentType, CommitteeId, Created, CreatedBy, DecisionDate, DecisionNumber, LastModified, LastModifiedBy, Notes, PurchaseOrderId, RequiredSignaturesCount, RowVersion, Status |
| CommitteeMembers | Id, CommitteeId, Created, CreatedBy, EffectiveFrom, EffectiveTo, EmployeeId, IsActive, LastModified, LastModifiedBy, MemberName, MemberRole, RowVersion |
| Committees | Id, CommitteeNumber, CommitteeType, Created, CreatedBy, FormationDecisionDate, FormationDecisionNumber, LastModified, LastModifiedBy, Name, Notes, RowVersion, Status, ValidFrom, ValidTo |

## مشترك

| الجدول | الأعمدة |
|---|---|
| OutboxMessages | Id, AggregateId, CorrelationId, CreatedAt, ErrorMessage, LastAttemptAt, LeaseExpiry, NextRetryAt, Payload, ProcessedAt, RetryCount, Status, TypeName |

## الإعدادات المالية

| الجدول | الأعمدة |
|---|---|
| Currencies | Id, Code, Created, CreatedBy, DecimalPlaces, IsActive, IsBase, LastModified, LastModifiedBy, Name, RoundingPrecision, RowVersion, Symbol |
| DocumentSequences | Id, Created, CreatedBy, CurrentNumber, DocumentType, FiscalYearId, IsActive, LastModified, LastModifiedBy, Name, ResetPolicy, RowVersion |
| ExchangeRates | Id, BaseCurrencyId, Created, CreatedBy, CurrencyId, IsActive, LastModified, LastModifiedBy, Rate, RateDate, RateType, RowVersion |
| FiscalPeriods | Id, Created, CreatedBy, EndDate, FiscalYearId, IsActive, IsLockedForPosting, LastModified, LastModifiedBy, Name, PeriodNumber, RowVersion, StartDate |
| FiscalYears | Id, ClosingJournalEntryId, Created, CreatedBy, EndDate, IsActive, IsClosed, LastModified, LastModifiedBy, Name, RowVersion, StartDate, Status, YearNumber |
| YearEndClosingEntries | Id, ApprovedById, ClosingDate, ClosingEntryNumber, Created, CreatedBy, Description, FiscalYearId, IsActive, IsReversal, JournalEntryId, LastModified, LastModifiedBy, ReversalOfId, RowVersion, Status |

## المخزون

| الجدول | الأعمدة |
|---|---|
| ItemCategories | Id, Breadcrumb, Code, Created, CreatedBy, Description, ExpenseAccountId, InventoryAccountId, IsActive, LastModified, LastModifiedBy, Level, Name, NameEn, ParentItemCategoryId, RowVersion, TaxAccountId, TaxClass |
| Items | Id, AvailableQuantity, AverageCost, Barcode, CategoryId, Code, Created, CreatedBy, Description, IsActive, IsStockManaged, ItemType, LastModified, LastModifiedBy, LeadTimeDays, MaximumStock, MinimumStock, Name, NameEn, OpeningStock, ReorderLevel, ReorderQuantity, ReservedQuantity, RowVersion, SupplierId, UnitId |
| ItemUnits | Id, ConversionFactor, Created, CreatedBy, IsBase, ItemId, LastModified, LastModifiedBy, RowVersion, UnitId |
| Locations | Id, Address, Barcode, Breadcrumb, Capacity, City, Code, Created, CreatedBy, IsActive, LastModified, LastModifiedBy, Level, Name, ParentLocationId, RowVersion |
| StockTakeDetails | Id, BinId, ConversionFactor, CountedQuantity, Created, CreatedBy, DifferenceAmount, ItemId, LastModified, LastModifiedBy, LotId, Notes, QuantityDifference, RowVersion, StockTakeId, SystemQuantity, UnitCost, UnitId |
| StockTakes | Id, CompletedAt, CountedById, Created, CreatedBy, LastModified, LastModifiedBy, LocationId, Notes, ReviewedById, RowVersion, StartedAt, Status, StockTakeDate, StockTakeNumber, StockTakeType, WarehouseId |
| StockTransactions | Id, AssetUnitsConsumedBase, BinId, ConversionFactor, Created, CreatedBy, IsReversed, ItemId, LastModified, LastModifiedBy, LocationId, LotId, Notes, Quantity, QuantityAfter, QuantityBefore, ReferenceId, ReferenceNumber, ReferenceType, ReversalDate, ReversalOfId, ReversalReason, RowVersion, TotalCost, TransactionDate, TransactionNumber, TransactionType, UnitCost, UnitId, WarehouseId |
| Units | Id, BaseUnitId, Code, ConversionToBase, Created, CreatedBy, IsActive, LastModified, LastModifiedBy, Name, NameAr, RowVersion, UnitType |
| Warehouses | Id, Address, City, Code, Created, CreatedBy, CurrentLoad, Email, IsActive, LastModified, LastModifiedBy, LocationId, ManagerId, Name, Phone, RowVersion, TotalCapacity |

## التنظيم

| الجدول | الأعمدة |
|---|---|
| CostCenters | Id, BudgetLimit, Code, Created, CreatedBy, IsActive, LastModified, LastModifiedBy, Name, OrganizationUnitId, RowVersion |
| Employees | Id, Created, CreatedBy, EmployeeNumber, EmploymentStatus, HireDate, IsActive, JobGrade, JobTitle, LastModified, LastModifiedBy, Name, OrganizationalUnitId, RowVersion, UserId |
| OrganizationalUnits | Id, Code, Created, CreatedBy, IsActive, LastModified, LastModifiedBy, Name, ParentId, ParentPath, RowVersion |
| Projects | Id, BudgetAmount, Code, CostCenterId, Created, CreatedBy, EndDate, FundId, IsActive, LastModified, LastModifiedBy, Name, RowVersion, StartDate, Status |

## الأطراف

| الجدول | الأعمدة |
|---|---|
| Parties | Id, Address, Created, CreatedBy, Email, IsActive, LastModified, LastModifiedBy, NameAr, NameEn, NationalId, Notes, PartyCode, PartyType, Phone, RowVersion, TaxNumber |

## المدفوعات

| الجدول | الأعمدة |
|---|---|
| BankAccounts | Id, AccountNumber, BankName, BranchCode, BranchName, Created, CreatedBy, CurrencyId, CurrentBalance, FundId, GlAccountId, Iban, IsActive, IsDefault, LastModified, LastModifiedBy, LastReconciliationDate, MaxDailyLimit, MaxTransactionLimit, Name, OpeningBalance, RequiresDualApproval, RowVersion, SwiftCode |
| DisbursementRequests | Id, AccrualJournalEntryId, BeneficiaryName, Created, CreatedBy, CurrencyId, FinancialYearId, LastModified, LastModifiedBy, Notes, PaymentDate, Purpose, RequestDate, RequestNumber, RequestedAmount, RequestedById, RequestedByName, RowVersion, Status |
| PaymentOrderDeductions | Id, AccountId, Amount, Created, CreatedBy, DeductionCode, DeductionPercent, DeductionType, Description, IsMandatory, IsTaxDeduction, LastModified, LastModifiedBy, LineNumber, PaymentOrderId, ReferenceNumber, RowVersion, TaxAuthorityId |
| PaymentOrders | Id, AccountId, AccrualJournalEntryId, AmountGross, BankAccountId, BeneficiaryAccountNumber, BeneficiaryBankName, BeneficiaryName, BudgetClassificationId, BudgetItemAllocationId, CostCenterId, Created, CreatedBy, CurrencyId, DeductionAmount, DisbursementRequestId, DueDate, EncumbranceId, EncumbranceLineId, ExchangeRate, FiscalYearId, FundId, JournalEntryId, LastModified, LastModifiedBy, Notes, PaidAt, PaymentMethod, PaymentOrderDate, PaymentOrderNumber, PaymentOrderType, PurchaseOrderId, RowVersion, Status, TreasurySentAt |
| Payments | Id, Amount, Created, CreatedBy, DisbursementRequestId, LastModified, LastModifiedBy, Notes, PaidAt, PaidById, PaidByName, PayeeName, PaymentMethod, PaymentNumber, PaymentOrderId, ReferenceNumber, RowVersion, Status |

## المشتريات

| الجدول | الأعمدة |
|---|---|
| GoodsReceiptNoteDetails | Id, AcceptedQuantity, BatchNumber, Created, CreatedBy, ExpiryDate, GRNId, ItemId, LastModified, LastModifiedBy, Notes, OrderedQuantity, PurchaseOrderDetailId, ReceivedQuantity, RejectedQuantity, RemainingQuantity, RowVersion, TotalCost, UnitCost, UnitId |
| GoodsReceiptNotes | Id, Created, CreatedBy, GRNDate, GRNNumber, LastModified, LastModifiedBy, LocationId, Notes, PurchaseOrderId, ReceivedBy, RowVersion, Status, SupplierPartyId, WarehouseId |
| PurchaseOrderDetails | Id, AssetUnitsConsumedBase, Created, CreatedBy, DiscountAmount, DiscountPercent, ExpectedDeliveryDate, ItemId, LastModified, LastModifiedBy, LineTotal, LineTotalWithTax, NetUnitPrice, Notes, OrderedQuantity, PurchaseOrderId, PurchaseRequestDetailId, QuotationDetailId, ReceivedQuantity, RemainingQuantity, RowVersion, Status, TaxAmount, TaxPercent, UnitId, UnitPrice |
| PurchaseOrders | Id, Created, CreatedBy, CurrencyCode, DeliveryLocationId, DeliveryTerms, DiscountAmount, ExchangeRate, ExpectedDeliveryDate, GrandTotal, LastModified, LastModifiedBy, Notes, OtherCharges, PODate, PONumber, PaymentTerms, PurchaseRequestId, QuotationId, RowVersion, ShippingCost, Status, SubTotal, SupplierPartyId, TaxAmount, WarehouseId |
| PurchaseRequestDetails | Id, ApprovedQuantity, Created, CreatedBy, ItemId, LastModified, LastModifiedBy, Notes, PurchaseRequestId, RequestedQuantity, RowVersion, TotalCostEstimate, UnitCostEstimate, UnitId |
| PurchaseRequests | Id, CostCenterId, Created, CreatedBy, DepartmentId, LastModified, LastModifiedBy, Notes, Priority, RequestDate, RequestNumber, RequesterId, RequesterName, RequiredDate, RowVersion, Status, TotalEstimatedCost |
| QuotationDetails | Id, Created, CreatedBy, DiscountAmount, DiscountPercent, ItemId, LastModified, LastModifiedBy, LineTotal, LineTotalWithTax, NetUnitPrice, Notes, PurchaseRequestDetailId, Quantity, QuotationId, RowVersion, TaxAmount, TaxPercent, UnitId, UnitPrice |
| Quotations | Id, Created, CreatedBy, CurrencyCode, DeliveryTerms, DiscountAmount, ExchangeRate, FinancialScore, GrandTotal, LastModified, LastModifiedBy, LeadTimeDays, Notes, OtherCharges, PaymentTerms, QuotationDate, QuotationNumber, RejectionReason, RowVersion, SelectionReason, ShippingCost, Status, SubTotal, SupplierPartyId, TaxAmount, TechnicalScore, ValidUntil, WarrantyPeriodMonths |
| SupplierInvoiceDetails | Id, Created, CreatedBy, DiscountAmount, GoodsReceiptNoteDetailId, ItemId, LastModified, LastModifiedBy, LineTotal, Notes, PurchaseOrderDetailId, Quantity, RowVersion, SupplierInvoiceId, TaxAmount, UnitPrice |
| SupplierInvoices | Id, Created, CreatedBy, CurrencyCode, DiscountAmount, DueDate, ExchangeRate, GrandTotal, InvoiceDate, InvoiceNumber, LastModified, LastModifiedBy, Notes, OtherCharges, PurchaseOrderId, RowVersion, ShippingCost, Status, SubTotal, SupplierInvoiceNumber, SupplierPartyId, TaxAmount |

## الإيرادات

| الجدول | الأعمدة |
|---|---|
| Checks | Id, Amount, BankName, BouncedAt, CheckDate, CheckNumber, ClearedAt, Created, CreatedBy, DepositSlip48Id, LastModified, LastModifiedBy, ReceiptVoucherId, ReplacementVoucherId, RowVersion, Status |
| CollectionOrders | Id, AuthorizedAmount, Created, CreatedBy, LastModified, LastModifiedBy, Notes, OrderDate, OrderNumber, RevenueClaimId, RowVersion, Status |
| DepositSlips47 | Id, ApprovedAt, ApprovedById, Created, CreatedBy, LastModified, LastModifiedBy, RowVersion, SlipDate, SlipNumber, TotalAmount |
| DepositSlips48 | Id, ApprovedAt, ApprovedById, Created, CreatedBy, LastModified, LastModifiedBy, RowVersion, SlipDate, SlipNumber, TotalAmount |
| ReceiptVoucherLines | Id, Amount, Created, CreatedBy, Description, LastModified, LastModifiedBy, ReceiptVoucherId, RevenueAccountId, RowVersion |
| ReceiptVouchers | Id, ApprovedAt, ApprovedById, CancellationReason, CollectionOrderId, Created, CreatedBy, DepositSlip47Id, LastModified, LastModifiedBy, Notes, PartyId, PaymentMethod, ReceivedFrom, RowVersion, Status, VoucherDate, VoucherNumber |
| RevenueClaims | Id, ClaimDate, ClaimNumber, Created, CreatedBy, LastModified, LastModifiedBy, Notes, PartyId, RowVersion, Status, TotalAmount |

## الأمن والمستخدمون

| الجدول | الأعمدة |
|---|---|
| ApprovalHistory | Id, Action, ApprovalStep, ApproverUserId, Created, CreatedBy, Decision, DecisionAt, DocumentId, DocumentType, EvaluationSnapshot, LastModified, LastModifiedBy, Reason, RequiredRole, RowVersion |
| ApprovalRules | Id, AmountThreshold, ApproverRole, ApproverRoleId, Created, CreatedBy, CurrencyId, DocumentType, FundId, IsActive, LastModified, LastModifiedBy, RowVersion, Sequence |
| Attachments | Id, AttachmentTypeCode, CreatedAt, DocumentId, DocumentType, EntityName, FileHash, FileName, IsRequired, MimeType, RowVersion, SizeBytes, StoragePath, UploadedById |
| AuditTrails | Id, Action, ChangeSummary, DeviceInfo, DocumentId, DocumentType, EventCategory, FailureReason, FieldChanges, IpAddress, NewValues, OldValues, SessionId, Success, Timestamp, UserId |
| DocumentAttachmentRequirements | Id, AttachmentTypeCode, Created, CreatedBy, DocumentType, IsActive, IsMandatory, LastModified, LastModifiedBy, RowVersion, TitleAr |
| DocumentStatusLogs | Id, ChangedAt, ChangedById, DocumentId, EntityName, FromStatus, Reason, ToStatus |
| Notifications | Id, Created, CreatedBy, DocumentId, DocumentType, IsRead, LastModified, LastModifiedBy, Message, NotificationType, Priority, ReadAt, Title, UserId |
| RolePermissions | RoleId, PermissionId, Created, CreatedBy, Id, LastModified, LastModifiedBy, RowVersion |
| SecurityAuditLogs | Id, Action, DeviceInfo, EntityId, EntityName, EventCategory, FailureReason, IpAddress, NewValues, OldValues, SessionId, Success, Timestamp, UserId |
| SecurityPermissions | Id, Action, Code, Created, CreatedBy, DataScope, Description, IsActive, IsSensitive, LastModified, LastModifiedBy, Module, Name, PermissionLevel, RowVersion |
| SecurityRoles | Id, Code, Created, CreatedBy, Description, ExclusiveWithRoleId, IsActive, IsAdmin, IsMutuallyExclusive, IsSystem, LastModified, LastModifiedBy, MaxSessionDuration, Name, RequiresMfa, RoleLevel, RowVersion |
| UserPermissions | Id, ApprovedById, Created, CreatedBy, EffectiveFrom, EffectiveTo, IsGranted, LastModified, LastModifiedBy, PermissionId, Reason, RowVersion, UserId |
| Users | Id, AccountType, Created, CreatedBy, DepartmentId, FailedLoginAttempts, IsActive, LastLoginAt, LastModified, LastModifiedBy, LockedUntil, Login, MfaEnabled, MfaMethod, MustChangePassword, PasswordChangedAt, PasswordHash, PasswordResetToken, PasswordResetTokenExpiry, RoleId, RowVersion |
| UserSessions | Id, AbsoluteExpiryAt, CreatedAt, DeviceFingerprint, ExpiresAt, IpAddress, IsRevoked, LastActivityAt, LogoutReason, RefreshTokenExpiresAt, RefreshTokenHash, RowVersion, SessionTokenHash, UserAgent, UserId |

## سير العمل

| الجدول | الأعمدة |
|---|---|
| WorkflowDefinitions | Id, Created, CreatedBy, Description, EntityName, IsActive, LastModified, LastModifiedBy, RowVersion, Status, Version |
| WorkflowHistory | Id, ActorUserId, Decision, EvaluationSnapshot, Reason, StepId, Timestamp, WorkflowInstanceId |
| WorkflowInstances | Id, CompletedAt, Created, CreatedBy, CurrentStepId, DefinitionId, EntityId, EntityName, LastModified, LastModifiedBy, RowVersion, StartedAt, Status |
| WorkflowSteps | Id, AssignedRoleId, ConditionExpression, DefinitionId, Description, EscalateToStepId, IsActive, Name, StepOrder, StepType, TimeoutHours, UseApprovalRules |

ملاحظة: جدول __EFMigrationsHistory ينشئه EF Core لإدارة الهجرات، ولا يظهر ككيان ضمن نموذج التطبيق.
