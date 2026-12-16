namespace ERP_Government.Application.Common.Errors;

public static class ErrorCodes
{
    public static class Request
    {
        public const string ValidationFailed = "Request.ValidationFailed";
        public const string NotFound = "Request.NotFound";
        public const string Forbidden = "Request.Forbidden";
        public const string Unauthorized = "Request.Unauthorized";
        public const string ConcurrencyConflict = "Request.ConcurrencyConflict";
        public const string RateLimitExceeded = "Request.RateLimitExceeded";
        public const string InternalError = "Request.InternalError";
        public const string ServiceUnavailable = "Request.ServiceUnavailable";
    }

    public static class Common
    {
        /// <summary>
        /// A background delivery attempt exhausted its retries. The raw exception
        /// text is never returned to a user-facing surface; it stays in the
        /// structured log, reachable by <c>TraceId</c> (FR-014i, DEP-034).
        /// </summary>
        public const string OutboxDeliveryFailed = "Common.OutboxDeliveryFailed";
    }

    public static class Budgets
    {
        public const string InsufficientAvailability = "Budgets.InsufficientAvailability";
        public const string OverrunBlocked = "Budgets.OverrunBlocked";
        public const string FiscalYearClosed = "Budgets.FiscalYearClosed";
        public const string FiscalPeriodClosed = "Budgets.FiscalPeriodClosed";
        public const string BudgetNotFound = "Budgets.BudgetNotFound";
        public const string ClassificationNotFound = "Budgets.ClassificationNotFound";
        public const string FundNotFound = "Budgets.FundNotFound";
        public const string BudgetTypeNotFound = "Budgets.BudgetTypeNotFound";
        public const string AllocationNotFound = "Budgets.AllocationNotFound";
        public const string TransactionNotFound = "Budgets.TransactionNotFound";
        public const string EncumbranceNotFound = "Budgets.EncumbranceNotFound";
        public const string AvailabilityNotFound = "Budgets.AvailabilityNotFound";
    }

    public static class Parties
    {
        public const string DuplicateCode = "Parties.DuplicateCode";
        public const string NotFound = "Parties.NotFound";
        public const string DeactivationBlocked = "Parties.DeactivationBlocked";
    }

    public static class Payments
    {
        public const string InsufficientBalance = "Payments.InsufficientBalance";
        public const string InvalidAccount = "Payments.InvalidAccount";
        public const string PaymentNotFound = "Payments.PaymentNotFound";
        public const string ApprovalRequired = "Payments.ApprovalRequired";
        public const string DisbursementRequestNotFound = "Payments.DisbursementRequestNotFound";
        public const string PaymentOrderNotFound = "Payments.PaymentOrderNotFound";
        public const string PaymentOrderTotalsNotFound = "Payments.PaymentOrderTotalsNotFound";
        public const string BankAccountNotFound = "Payments.BankAccountNotFound";
    }

    public static class Accounting
    {
        public const string EntryNotBalanced = "Accounting.EntryNotBalanced";
        public const string PeriodClosed = "Accounting.PeriodClosed";
        public const string AccountNotPostable = "Accounting.AccountNotPostable";
        public const string DuplicateEntryNumber = "Accounting.DuplicateEntryNumber";
        public const string AccountGroupNotFound = "Accounting.AccountGroupNotFound";
        public const string AccountNotFound = "Accounting.AccountNotFound";
        public const string JournalNotFound = "Accounting.JournalNotFound";
        public const string JournalEntryNotFound = "Accounting.JournalEntryNotFound";
        public const string RecurringEntryNotFound = "Accounting.RecurringEntryNotFound";
    }

    public static class Inventory
    {
        public const string ItemNotFound = "Inventory.ItemNotFound";
        public const string DuplicateItemCode = "Inventory.DuplicateItemCode";
        public const string InsufficientStock = "Inventory.InsufficientStock";
        public const string WarehouseNotFound = "Inventory.WarehouseNotFound";
        public const string UnitNotFound = "Inventory.UnitNotFound";
        public const string ItemCategoryNotFound = "Inventory.ItemCategoryNotFound";
        public const string LocationNotFound = "Inventory.LocationNotFound";
        public const string LocationInactive = "Inventory.LocationInactive";
        public const string DuplicateLocationCode = "Inventory.DuplicateLocationCode";
        public const string LocationParentNotFound = "Inventory.LocationParentNotFound";
        public const string LocationSelfParent = "Inventory.LocationSelfParent";
        public const string LocationCycleDetected = "Inventory.LocationCycleDetected";
        public const string LocationParentInactive = "Inventory.LocationParentInactive";
        public const string LocationStateUnchanged = "Inventory.LocationStateUnchanged";
        public const string LocationDeactivationBlocked = "Inventory.LocationDeactivationBlocked";
    }

    public static class Procurement
    {
        public const string RfqNotFound = "Procurement.RfqNotFound";
        public const string QuotationNotFound = "Procurement.QuotationNotFound";
        public const string InvalidQuotationStatus = "Procurement.InvalidQuotationStatus";
    }

    public static class Revenue
    {
        public const string ReceiptNotFound = "Revenue.ReceiptNotFound";
        public const string InvalidReceiptStatus = "Revenue.InvalidReceiptStatus";
    }

    public static class Banking
    {
        public const string TransactionNotFound = "Banking.TransactionNotFound";
        public const string ReconciliationFailed = "Banking.ReconciliationFailed";
        public const string StatementNotFound = "Banking.StatementNotFound";
        public const string BankReconciliationNotFound = "Banking.BankReconciliationNotFound";
    }

    public static class Security
    {
        public const string UserNotFound = "Security.UserNotFound";
        public const string RoleNotFound = "Security.RoleNotFound";
        public const string InsufficientPermissions = "Security.InsufficientPermissions";
        public const string PermissionNotFound = "Security.PermissionNotFound";
    }

    public static class Organization
    {
        public const string DepartmentNotFound = "Organization.DepartmentNotFound";
        public const string PositionNotFound = "Organization.PositionNotFound";
        public const string ProjectNotFound = "Organization.ProjectNotFound";
        public const string OrgUnitNotFound = "Organization.OrgUnitNotFound";
        public const string EmployeeNotFound = "Organization.EmployeeNotFound";
        public const string CostCenterNotFound = "Organization.CostCenterNotFound";
    }

    public static class Workflow
    {
        public const string DefinitionNotFound = "Workflow.DefinitionNotFound";
        public const string InstanceNotFound = "Workflow.InstanceNotFound";
        public const string InstanceNotInProgress = "Workflow.InstanceNotInProgress";
        public const string StepNotFound = "Workflow.StepNotFound";
        public const string ActiveInstancesExist = "Workflow.ActiveInstancesExist";
        public const string NoApprovalRules = "Workflow.NoApprovalRules";
        public const string UserMissingRequiredRole = "Workflow.UserMissingRequiredRole";
        public const string IdentityRequired = "Workflow.IdentityRequired";
        public const string NoActiveSteps = "Workflow.NoActiveSteps";
        public const string ActiveInstanceExists = "Workflow.ActiveInstanceExists";
        public const string StepNotApproval = "Workflow.StepNotApproval";
    }

    public static class SecurityApprovalRules
    {
        public const string NotFound = "Security.ApprovalRuleNotFound";
        public const string RoleNotFound = "Security.ApprovalRoleNotFound";
        public const string DuplicateRule = "Security.DuplicateApprovalRule";
    }

    public static class Committees
    {
        public const string CommitteeNotFound = "Committees.CommitteeNotFound";
        public const string MemberNotFound = "Committees.MemberNotFound";
        public const string AssignmentNotFound = "Committees.AssignmentNotFound";
    }

    public static class Assets
    {

        // ??? The unified asset operation model (research D13) ???????????????
        // Declared from contracts/use-cases.md. The legacy codes further down are
        // referenced only by the use cases and endpoints that T015/T026/T027 delete,
        // and are removed with them in a consumer-contract change.

        // Operation lifecycle, reversal, and posting (FR-013, FR-014, FR-022a)
        // Graph and content integrity of one operation (FR-019, FR-022, FR-099);
        // contracts/use-cases.md declares no codes for these three rules, so they are
        // named here rather than folded into an unrelated failure.
        public const string CannotReverseReversal = "Assets.CannotReverseReversal";
        public const string CorrectionReasonRequired = "Assets.CorrectionReasonRequired";
        public const string ExchangeRateMissing = "Assets.ExchangeRateMissing";
        public const string ExchangeRateRequired = "Assets.ExchangeRateRequired";
        public const string OperationAlreadyReversed = "Assets.OperationAlreadyReversed";
        public const string OperationCancelled = "Assets.OperationCancelled";
        public const string OperationContentLocked = "Assets.OperationContentLocked";
        public const string OperationCycleDetected = "Assets.OperationCycleDetected";
        public const string OperationDuplicateAsset = "Assets.OperationDuplicateAsset";
        public const string OperationHasNoLines = "Assets.OperationHasNoLines";
        public const string OperationImmutable = "Assets.OperationImmutable";
        public const string OperationNotBlocked = "Assets.OperationNotBlocked";
        public const string OperationNotCancellable = "Assets.OperationNotCancellable";
        public const string OperationNotSubmittable = "Assets.OperationNotSubmittable";
        public const string OperationPostingInProgress = "Assets.OperationPostingInProgress";
        public const string OperationSelfReference = "Assets.OperationSelfReference";
        public const string OutboxMessageAmbiguous = "Assets.OutboxMessageAmbiguous";
        public const string OutboxMessageNotFound = "Assets.OutboxMessageNotFound";
        public const string PeriodLocked = "Assets.PeriodLocked";
        public const string ReversalNotAllowed = "Assets.ReversalNotAllowed";
        public const string SourceNoLongerValid = "Assets.SourceNoLongerValid";

        // Receipt (US1)
        public const string InspectionRejectionReasonRequired = "Assets.InspectionRejectionReasonRequired";
        public const string ReceiptEmployeeRequired = "Assets.ReceiptEmployeeRequired";
        public const string ReceiptLineAlreadyAccepted = "Assets.ReceiptLineAlreadyAccepted";
        public const string ReceiptLineNotInspected = "Assets.ReceiptLineNotInspected";
        public const string ReceiptLineSourceConflicted = "Assets.ReceiptLineSourceConflicted";
        public const string ReceiptLineSourceRequired = "Assets.ReceiptLineSourceRequired";
        public const string ReceiptLocationRequired = "Assets.ReceiptLocationRequired";
        public const string ReceiptPurchaseOrderRequired = "Assets.ReceiptPurchaseOrderRequired";
        public const string ReceiptQuantityExceeded = "Assets.ReceiptQuantityExceeded";
        public const string ReceiptSourceInvalid = "Assets.ReceiptSourceInvalid";
        public const string ReceiptSourceItemMismatch = "Assets.ReceiptSourceItemMismatch";
        public const string ReceiptSourceNotAssetDirected = "Assets.ReceiptSourceNotAssetDirected";
        public const string ReceiptSourceReversed = "Assets.ReceiptSourceReversed";

        // Registration (US2)
        public const string RecognitionAlreadyExists = "Assets.RecognitionAlreadyExists";
        public const string RegistrationAssetMismatch = "Assets.RegistrationAssetMismatch";
        public const string RegistrationCostPathConflict = "Assets.RegistrationCostPathConflict";
        public const string RegistrationAccumulatorExceedsCost = "Assets.RegistrationAccumulatorExceedsCost";
        public const string RegistrationCounterAccountRequired = "Assets.RegistrationCounterAccountRequired";
        public const string RegistrationNegativeAmount = "Assets.RegistrationNegativeAmount";
        public const string RegistrationDocumentRequired = "Assets.RegistrationDocumentRequired";
        public const string RegistrationOpeningBalancesNotAllowed = "Assets.RegistrationOpeningBalancesNotAllowed";
        public const string RegistrationOpeningCurrencyInvalid = "Assets.RegistrationOpeningCurrencyInvalid";
        public const string RegistrationNotFound = "Assets.RegistrationNotFound";
        public const string RegistrationSourceConflicted = "Assets.RegistrationSourceConflicted";
        public const string RegistrationSourceMismatch = "Assets.RegistrationSourceMismatch";
        public const string RegistrationQuantityInvalid = "Assets.RegistrationQuantityInvalid";

        /// <summary>The header's source or accounting mode is locked once the first line exists (Q14).</summary>
        public const string RegistrationHeaderLocked = "Assets.RegistrationHeaderLocked";

        // Transfer (US3)
        public const string TransferNoDimensionChanged = "Assets.TransferNoDimensionChanged";
        public const string TransferNotAnAdministrativeCustodyChange = "Assets.TransferNotAnAdministrativeCustodyChange";
        public const string TransferSourceStateMismatch = "Assets.TransferSourceStateMismatch";

        // Disposal (US4)
        public const string DisposalCostDeductedTwice = "Assets.DisposalCostDeductedTwice";
        public const string DisposalDecisionReferenceRequired = "Assets.DisposalDecisionReferenceRequired";
        public const string DisposalDepreciationNotAccrued = "Assets.DisposalDepreciationNotAccrued";
        public const string DisposalExchangeRateRequired = "Assets.DisposalExchangeRateRequired";
        public const string DisposalMustBeWholeAsset = "Assets.DisposalMustBeWholeAsset";
        public const string DisposalSaleCurrencyRequired = "Assets.DisposalSaleCurrencyRequired";

        // Revaluation (US5)
        public const string RevaluationAmountMismatch = "Assets.RevaluationAmountMismatch";
        public const string RevaluationAssetGroupMismatch = "Assets.RevaluationAssetGroupMismatch";
        public const string RevaluationBookValueMismatch = "Assets.RevaluationBookValueMismatch";
        public const string RevaluationPolicyNotConfigured = "Assets.RevaluationPolicyNotConfigured";
        public const string RevaluationReportRequired = "Assets.RevaluationReportRequired";

        // Cost addition (DEP-043)
        public const string CostAdditionNotFound = "Assets.CostAdditionNotFound";
        public const string CostAdditionAssetRequired = "Assets.CostAdditionAssetRequired";
        public const string CostAdditionAssetNotActive = "Assets.CostAdditionAssetNotActive";
        public const string CostAdditionAmountInvalid = "Assets.CostAdditionAmountInvalid";
        public const string CostAdditionCurrencyRequired = "Assets.CostAdditionCurrencyRequired";
        public const string CostAdditionCounterAccountRequired = "Assets.CostAdditionCounterAccountRequired";
        public const string CostAdditionExchangeRateRequired = "Assets.CostAdditionExchangeRateRequired";

        // Impairment (US6)
        public const string ImpairmentCarryingAmountNegative = "Assets.ImpairmentCarryingAmountNegative";
        public const string ImpairmentReasonRequired = "Assets.ImpairmentReasonRequired";
        public const string ImpairmentRecoveryCeilingRequired = "Assets.ImpairmentRecoveryCeilingRequired";
        public const string ImpairmentRecoveryExceedsCeiling = "Assets.ImpairmentRecoveryExceedsCeiling";

        // Depreciation (US7)
        public const string DepreciationAlreadyPosted = "Assets.DepreciationAlreadyPosted";
        public const string DepreciationExceedsBalance = "Assets.DepreciationExceedsBalance";
        public const string DepreciationMethodInputMissing = "Assets.DepreciationMethodInputMissing";
        public const string DepreciationOverlappingPeriod = "Assets.DepreciationOverlappingPeriod";
        public const string DepreciationPeriodInvalid = "Assets.DepreciationPeriodInvalid";

        // Count (US8)
        public const string CountAlreadyCompleted = "Assets.CountAlreadyCompleted";
        public const string CountAlreadyReviewed = "Assets.CountAlreadyReviewed";
        public const string CountAssetAlreadyCounted = "Assets.CountAssetAlreadyCounted";
        public const string CountHasUncountedLines = "Assets.CountHasUncountedLines";
        public const string CountLineAlreadyRegistered = "Assets.CountLineAlreadyRegistered";
        public const string CountLineNotFound = "Assets.CountLineNotFound";
        public const string CountNotFound = "Assets.CountNotFound";
        public const string CountReviewRequired = "Assets.CountReviewRequired";
        public const string CountScopeRequired = "Assets.CountScopeRequired";
        public const string CountSettlementMustReferenceCount = "Assets.CountSettlementMustReferenceCount";
        public const string CountSourceInvalid = "Assets.CountSourceInvalid";
        public const string CountSourceNotCompleted = "Assets.CountSourceNotCompleted";
        public const string CountSourceNotReviewed = "Assets.CountSourceNotReviewed";
        public const string CountUnregisteredItemNeedsDescription = "Assets.CountUnregisteredItemNeedsDescription";
        public const string CountUnregisteredItemNeedsLocation = "Assets.CountUnregisteredItemNeedsLocation";
        public const string CountImportFileRequired = "Assets.CountImportFileRequired";
        public const string CountImportFileTooLarge = "Assets.CountImportFileTooLarge";
        public const string CountImportTooManyRows = "Assets.CountImportTooManyRows";
        public const string CountImportTemplateInvalid = "Assets.CountImportTemplateInvalid";

        // Journal-link allocations (FR-092)
        public const string AllocationExceedsAvailableAmount = "Assets.AllocationExceedsAvailableAmount";
        public const string AllocationFieldsRequired = "Assets.AllocationFieldsRequired";
        public const string AllocationRoleMismatch = "Assets.AllocationRoleMismatch";
        public const string AllocationShareNotReversible = "Assets.AllocationShareNotReversible";

        // Item eligibility (FR-035a)
        public const string ItemIsStockManaged = "Assets.ItemIsStockManaged";
        public const string AssetGroupNotFound = "Assets.AssetGroupNotFound";
        public const string DuplicateAssetGroupCode = "Assets.DuplicateAssetGroupCode";

    /// <summary>Asset card uniqueness — data-model §2.1 filtered-unique columns.</summary>
    public const string DuplicateAssetTag = "Assets.DuplicateAssetTag";

    public const string DuplicateBarcode = "Assets.DuplicateBarcode";
        public const string DeactivationBlocked = "Assets.DeactivationBlocked";
        public const string AlreadyActive = "Assets.AlreadyActive";
        public const string AlreadyInactive = "Assets.AlreadyInactive";
        public const string InactiveGroup = "Assets.InactiveGroup";
        public const string CycleDetected = "Assets.CycleDetected";
        public const string MaxDepthExceeded = "Assets.MaxDepthExceeded";
        public const string SelfParent = "Assets.SelfParent";
        public const string AssetNotFound = "Assets.AssetNotFound";
        public const string InvalidStatusTransition = "Assets.InvalidStatusTransition";
        public const string FieldLockedAfterActivation = "Assets.FieldLockedAfterActivation";
        public const string QuantityLocked = "Assets.QuantityLocked";
        public const string CannotDeactivate = "Assets.CannotDeactivate";
        public const string DuplicateAttributeCode = "Assets.DuplicateAttributeCode";
        public const string AttributeDefinitionNotFound = "Assets.AttributeDefinitionNotFound";
        public const string BindingNotFound = "Assets.BindingNotFound";
        public const string InvalidAttributeValue = "Assets.InvalidAttributeValue";

    }

    public static class FinancialSettings
    {
        public const string CurrencyNotFound = "FinancialSettings.CurrencyNotFound";
        public const string ExchangeRateNotFound = "FinancialSettings.ExchangeRateNotFound";
        public const string SequenceNotFound = "FinancialSettings.SequenceNotFound";
        public const string FiscalYearNotFound = "FinancialSettings.FiscalYearNotFound";
        public const string FiscalYearPeriodNotFound = "FinancialSettings.FiscalYearPeriodNotFound";
        public const string FiscalPeriodNotFound = "FinancialSettings.FiscalPeriodNotFound";
        public const string ClosingEntryNotFound = "FinancialSettings.ClosingEntryNotFound";
        public const string DocumentSequenceNotFound = "FinancialSettings.DocumentSequenceNotFound";
    }
}
