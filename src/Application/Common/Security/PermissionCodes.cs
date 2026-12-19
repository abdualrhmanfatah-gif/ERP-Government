using System.Reflection;

namespace ERP_Government.Application.Common.Security;

/// <summary>
/// Centralized permission codes for authorization policies.
/// Format: {Module}.{Action}
/// </summary>
public static class PermissionCodes
{
    /// <summary>
    /// Every declared permission code, discovered from the public string constants on this type.
    /// Used to register one authorization policy per permission.
    /// </summary>
    public static IReadOnlyList<string> All { get; } = typeof(PermissionCodes)
        .GetFields(BindingFlags.Public | BindingFlags.Static)
        .Where(f => f.IsLiteral && f.FieldType == typeof(string))
        .Select(f => (string)f.GetRawConstantValue()!)
        .Distinct(StringComparer.Ordinal)
        .OrderBy(code => code, StringComparer.Ordinal)
        .ToArray();

    // ─── FinancialSettings ────────────────────────────────────────────
    public const string CurrenciesView = "Currencies.View";
    public const string CurrenciesCreate = "Currencies.Create";
    public const string CurrenciesUpdate = "Currencies.Update";
    public const string CurrenciesActivate = "Currencies.Activate";
    public const string CurrenciesDeactivate = "Currencies.Deactivate";

    public const string ExchangeRatesView = "ExchangeRates.View";
    public const string ExchangeRatesCreate = "ExchangeRates.Create";
    public const string ExchangeRatesUpdate = "ExchangeRates.Update";
    public const string ExchangeRatesActivate = "ExchangeRates.Activate";
    public const string ExchangeRatesDeactivate = "ExchangeRates.Deactivate";

    public const string FiscalYearsView = "FiscalYears.View";
    public const string FiscalYearsCreate = "FiscalYears.Create";
    public const string FiscalYearsUpdate = "FiscalYears.Update";
    public const string FiscalYearsOpen = "FiscalYears.Open";

    public const string FiscalPeriodsView = "FiscalPeriods.View";
    public const string FiscalPeriodsCreate = "FiscalPeriods.Create";
    public const string FiscalPeriodsUpdate = "FiscalPeriods.Update";
    public const string FiscalPeriodsLock = "FiscalPeriods.Lock";
    public const string FiscalPeriodsUnlock = "FiscalPeriods.Unlock";

    public const string ClosingEntriesView = "ClosingEntries.View";
    public const string ClosingEntriesGenerate = "ClosingEntries.Generate";
    public const string ClosingEntriesApprove = "ClosingEntries.Approve";
    public const string ClosingEntriesPost = "ClosingEntries.Post";
    public const string ClosingEntriesReverse = "ClosingEntries.Reverse";

    public const string DocumentSequencesView = "DocumentSequences.View";
    public const string DocumentSequencesCreate = "DocumentSequences.Create";
    public const string DocumentSequencesUpdate = "DocumentSequences.Update";
    public const string DocumentSequencesDeactivate = "DocumentSequences.Deactivate";

    // ─── Accounting ───────────────────────────────────────────────────
    public const string ChartOfAccountsRead = "Accounting.ChartOfAccounts.Read";
    public const string ChartOfAccountsCreate = "Accounting.ChartOfAccounts.Create";
    public const string ChartOfAccountsEdit = "Accounting.ChartOfAccounts.Edit";

    public const string JournalsRead = "Accounting.Journals.Read";
    public const string JournalsCreate = "Accounting.Journals.Create";
    public const string JournalsEdit = "Accounting.Journals.Edit";

    public const string JournalEntriesRead = "Accounting.JournalEntries.Read";
    public const string JournalEntriesCreate = "Accounting.JournalEntries.Create";
    public const string JournalEntriesSubmit = "Accounting.JournalEntries.Submit";
    public const string JournalEntriesApprove = "Accounting.JournalEntries.Approve";
    public const string JournalEntriesPost = "Accounting.JournalEntries.Post";
    public const string JournalEntriesReverse = "Accounting.JournalEntries.Reverse";
    public const string JournalEntriesUpdateLines = "Accounting.JournalEntries.UpdateLines";
    public const string JournalEntriesCancel = "Accounting.JournalEntries.Cancel";

    public const string TemplatesRead = "Accounting.Templates.Read";
    public const string TemplatesCreate = "Accounting.Templates.Create";
    public const string TemplatesUpdate = "Accounting.Templates.Update";

    public const string RecurringEntriesRead = "Accounting.RecurringEntries.Read";
    public const string RecurringEntriesCreate = "Accounting.RecurringEntries.Create";
    public const string RecurringEntriesPause = "Accounting.RecurringEntries.Pause";
    public const string RecurringEntriesResume = "Accounting.RecurringEntries.Resume";
    public const string RecurringEntriesCancel = "Accounting.RecurringEntries.Cancel";



    // ─── Budgeting ────────────────────────────────────────────────────
    public const string FundsView = "Funds.View";
    public const string FundsCreate = "Funds.Create";
    public const string FundsUpdate = "Funds.Update";
    public const string FundsActivate = "Funds.Activate";
    public const string FundsDeactivate = "Funds.Deactivate";
    public const string FundsToggleActive = "Funds.ToggleActive";

    public const string BudgetsView = "Budgets.View";
    public const string BudgetsCreate = "Budgets.Create";
    public const string BudgetsUpdate = "Budgets.Update";
    public const string BudgetsSubmit = "Budgets.Submit";
    public const string BudgetsApprove = "Budgets.Approve";
    public const string BudgetsActivate = "Budgets.Activate";
    public const string BudgetsSuspend = "Budgets.Suspend";
    public const string BudgetsClose = "Budgets.Close";
    public const string BudgetsCancel = "Budgets.Cancel";

    public const string BudgetItemsView = "BudgetItems.View";
    public const string BudgetItemsCreate = "BudgetItems.Create";
    public const string BudgetItemsUpdate = "BudgetItems.Update";
    public const string BudgetItemsDelete = "BudgetItems.Delete";
    public const string BudgetItemsMove = "BudgetItems.Move";

    public const string BudgetItemAllocationsView = "BudgetItemAllocations.View";
    public const string BudgetItemAllocationsCreate = "BudgetItemAllocations.Create";
    public const string BudgetItemAllocationsUpdate = "BudgetItemAllocations.Update";
    public const string BudgetItemAllocationsDelete = "BudgetItemAllocations.Delete";

    public const string BudgetClassificationsView = "BudgetClassifications.View";
    public const string BudgetClassificationsCreate = "BudgetClassifications.Create";
    public const string BudgetClassificationsUpdate = "BudgetClassifications.Update";
    public const string BudgetClassificationsToggleActive = "BudgetClassifications.ToggleActive";

    public const string BudgetTypesView = "BudgetTypes.View";
    public const string BudgetTypesCreate = "BudgetTypes.Create";
    public const string BudgetTypesUpdate = "BudgetTypes.Update";
    public const string BudgetTypesToggleActive = "BudgetTypes.ToggleActive";

    public const string BudgetTransactionsView = "BudgetTransactions.View";
    public const string BudgetTransactionsCreate = "BudgetTransactions.Create";
    public const string BudgetTransactionsUpdate = "BudgetTransactions.Update";
    public const string BudgetTransactionsDelete = "BudgetTransactions.Delete";
    public const string BudgetTransactionsSubmit = "BudgetTransactions.Submit";
    public const string BudgetTransactionsApprove = "BudgetTransactions.Approve";
    public const string BudgetTransactionsPost = "BudgetTransactions.Post";
    public const string BudgetTransactionsCancel = "BudgetTransactions.Cancel";

    public const string EncumbrancesView = "Encumbrances.View";
    public const string EncumbrancesCreate = "Encumbrances.Create";
    public const string EncumbrancesSubmit = "Encumbrances.Submit";
    public const string EncumbrancesApprove = "Encumbrances.Approve";
    public const string EncumbrancesActivate = "Encumbrances.Activate";
    public const string EncumbrancesRelease = "Encumbrances.Release";
    public const string EncumbrancesSuspend = "Encumbrances.Suspend";
    public const string EncumbrancesClose = "Encumbrances.Close";
    public const string EncumbrancesCancel = "Encumbrances.Cancel";
    public const string EncumbrancesReverse = "Encumbrances.Reverse";
    public const string EncumbrancesUpdate = "Encumbrances.Update";
    public const string EncumbrancesDelete = "Encumbrances.Delete";

    // ─── Parties ──────────────────────────────────────────────────
    public const string PartiesView = "Parties.View";
    public const string PartiesCreate = "Parties.Create";
    public const string PartiesUpdate = "Parties.Update";

    public const string PurchaseRequestsView = "PurchaseRequests.View";
    public const string PurchaseRequestsCreate = "PurchaseRequests.Create";
    public const string PurchaseRequestsSubmit = "PurchaseRequests.Submit";
    public const string PurchaseRequestsApprove = "PurchaseRequests.Approve";
    public const string PurchaseRequestsReject = "PurchaseRequests.Reject";
    public const string PurchaseRequestsCancel = "PurchaseRequests.Cancel";

    public const string QuotationsView = "Quotations.View";
    public const string QuotationsCreate = "Quotations.Create";
    public const string QuotationsEvaluate = "Quotations.Evaluate";
    public const string QuotationsSelect = "Quotations.Select";
    public const string QuotationsAward = "Quotations.Award";
    public const string QuotationsReject = "Quotations.Reject";

    public const string PurchaseOrdersView = "PurchaseOrders.View";
    public const string PurchaseOrdersCreate = "PurchaseOrders.Create";
    public const string PurchaseOrdersSubmit = "PurchaseOrders.Submit";
    public const string PurchaseOrdersApprove = "PurchaseOrders.Approve";
    public const string PurchaseOrdersIssue = "PurchaseOrders.Issue";
    public const string PurchaseOrdersCancel = "PurchaseOrders.Cancel";
    public const string PurchaseOrdersClose = "PurchaseOrders.Close";
    public const string PurchaseOrdersCreateAccrual = "PurchaseOrders.CreateAccrual";

    public const string SupplierInvoicesView = "SupplierInvoices.View";
    public const string SupplierInvoicesCreate = "SupplierInvoices.Create";
    public const string SupplierInvoicesSubmit = "SupplierInvoices.Submit";
    public const string SupplierInvoicesMatch = "SupplierInvoices.Match";
    public const string SupplierInvoicesAcceptWithNotes = "SupplierInvoices.AcceptWithNotes";
    public const string SupplierInvoicesCancel = "SupplierInvoices.Cancel";

    // ─── Payments ─────────────────────────────────────────────────────
    public const string BankAccountsView = "BankAccounts.View";
    public const string BankAccountsCreate = "BankAccounts.Create";
    public const string BankAccountsUpdate = "BankAccounts.Update";
    public const string BankAccountsActivate = "BankAccounts.Activate";
    public const string BankAccountsDeactivate = "BankAccounts.Deactivate";

    public const string PaymentOrdersView = "PaymentOrders.View";
    public const string PaymentOrdersCreate = "PaymentOrders.Create";
    public const string PaymentOrdersUpdate = "PaymentOrders.Update";
    public const string PaymentOrdersSubmit = "PaymentOrders.Submit";
    public const string PaymentOrdersApprove = "PaymentOrders.Approve";
    public const string PaymentOrdersReject = "PaymentOrders.Reject";
    public const string PaymentOrdersCancel = "PaymentOrders.Cancel";
    public const string PaymentOrdersSendToTreasury = "PaymentOrders.SendToTreasury";
    public const string PaymentOrdersVoid = "PaymentOrders.Void";

    public const string PaymentsView = "Payments.View";
    public const string PaymentsCreate = "Payments.Create";
    public const string PaymentsApprove = "Payments.Approve";

    // ─── Disbursements ────────────────────────────────────────────────
    public const string DisbursementRequestsView = "DisbursementRequests.View";
    public const string DisbursementRequestsCreate = "DisbursementRequests.Create";
    public const string DisbursementRequestsSubmit = "DisbursementRequests.Submit";
    public const string DisbursementRequestsApprove = "DisbursementRequests.Approve";
    public const string DisbursementRequestsReject = "DisbursementRequests.Reject";
    public const string DisbursementRequestsCancel = "DisbursementRequests.Cancel";
    public const string DisbursementRequestsUpdate = "DisbursementRequests.Update";
    public const string DisbursementRequestsCreateAccrual = "DisbursementRequests.CreateAccrual";

    // ─── Committees ───────────────────────────────────────────────────
    public const string CommitteesView = "Committees.View";
    public const string CommitteesCreate = "Committees.Create";
    public const string CommitteesUpdate = "Committees.Update";
    public const string CommitteesActivate = "Committees.Activate";
    public const string CommitteesDeactivate = "Committees.Deactivate";
    public const string CommitteesDissolve = "Committees.Dissolve";

    public const string CommitteeMembersView = "CommitteeMembers.View";
    public const string CommitteeMembersAdd = "CommitteeMembers.Add";
    public const string CommitteeMembersRemove = "CommitteeMembers.Remove";

    public const string CommitteeAssignmentsView = "CommitteeAssignments.View";
    public const string CommitteeAssignmentsCreate = "CommitteeAssignments.Create";
    public const string CommitteeAssignmentsComplete = "CommitteeAssignments.Complete";

    // ─── RevenueClaims & CollectionOrders ───────────────────────────
    public const string RevenueClaimsView = "RevenueClaims.View";
    public const string RevenueClaimsCreate = "RevenueClaims.Create";
    public const string RevenueClaimsApprove = "RevenueClaims.Approve";
    public const string RevenueClaimsWriteOff = "RevenueClaims.WriteOff";

    public const string CollectionOrdersView = "CollectionOrders.View";
    public const string CollectionOrdersCreate = "CollectionOrders.Create";
    public const string CollectionOrdersApprove = "CollectionOrders.Approve";

    // ─── ReceiptVouchers ─────────────────────────────────────────────
    public const string ReceiptVouchersView = "ReceiptVouchers.View";
    public const string ReceiptVouchersCreate = "ReceiptVouchers.Create";
    public const string ReceiptVouchersUpdate = "ReceiptVouchers.Update";
    public const string ReceiptVouchersSubmit = "ReceiptVouchers.Submit";
    public const string ReceiptVouchersApprove = "ReceiptVouchers.Approve";
    public const string ReceiptVouchersCancel = "ReceiptVouchers.Cancel";

    // ─── DepositSlips ────────────────────────────────────────────────
    public const string DepositSlipsView = "DepositSlips.View";
    public const string DepositSlipsCreate = "DepositSlips.Create";
    public const string DepositSlipsUpdate = "DepositSlips.Update";
    public const string DepositSlipsApprove = "DepositSlips.Approve";

    // ─── Checks ──────────────────────────────────────────────────────
    public const string ChecksView = "Checks.View";
    public const string ChecksClear = "Checks.Clear";
    public const string ChecksBounce = "Checks.Bounce";
    public const string ChecksReplace = "Checks.Replace";

    // ─── Assets ───────────────────────────────────────────────────────
    public const string AssetsView = "Assets.View";
    public const string AssetsCreate = "Assets.Create";
    public const string AssetsUpdate = "Assets.Update";

    public const string AssetGroupsView = "AssetGroups.View";
    public const string AssetGroupsCreate = "AssetGroups.Create";
    public const string AssetGroupsUpdate = "AssetGroups.Update";
    public const string AssetGroupsDeactivate = "AssetGroups.Deactivate";
    public const string AssetGroupsActivate = "AssetGroups.Activate";

    // ─── Asset operations: the uniform lifecycle permission set (FR-111, FR-112) ──
    // Each operation type gets the same eight codes, {Type}.{View, Prepare, Submit,
    // Approve, ReturnForCorrection, Execute, Cancel, Reverse}, so the shared
    // lifecycle use cases in Assets/Operations/Commands/ can be gated uniformly.
    // The existing {Type}.View constants further down already carry these exact
    // strings, so only the missing members are declared here; the legacy
    // Create/Approve/Post/Execute codes are retired with their use cases in
    // T015 and T026.

    public const string AssetReceiptsView = "AssetReceipts.View";
    public const string AssetReceiptsPrepare = "AssetReceipts.Prepare";
    public const string AssetReceiptsSubmit = "AssetReceipts.Submit";
    public const string AssetReceiptsApprove = "AssetReceipts.Approve";
    public const string AssetReceiptsReturnForCorrection = "AssetReceipts.ReturnForCorrection";
    public const string AssetReceiptsExecute = "AssetReceipts.Execute";
    public const string AssetReceiptsCancel = "AssetReceipts.Cancel";
    public const string AssetReceiptsReverse = "AssetReceipts.Reverse";

    /// <summary>Recording an inspection result is separate from preparing a receipt (FR-030, FR-032).</summary>
    public const string AssetReceiptsInspect = "AssetReceipts.Inspect";

    public const string AssetRegistrationsView = "AssetRegistrations.View";
    public const string AssetRegistrationsPrepare = "AssetRegistrations.Prepare";
    public const string AssetRegistrationsSubmit = "AssetRegistrations.Submit";
    public const string AssetRegistrationsApprove = "AssetRegistrations.Approve";
    public const string AssetRegistrationsReturnForCorrection = "AssetRegistrations.ReturnForCorrection";
    public const string AssetRegistrationsExecute = "AssetRegistrations.Execute";
    public const string AssetRegistrationsCancel = "AssetRegistrations.Cancel";
    public const string AssetRegistrationsReverse = "AssetRegistrations.Reverse";

    public const string AssetTransfersPrepare = "AssetTransfers.Prepare";
    public const string AssetTransfersSubmit = "AssetTransfers.Submit";
    public const string AssetTransfersApprove = "AssetTransfers.Approve";
    public const string AssetTransfersReturnForCorrection = "AssetTransfers.ReturnForCorrection";
    public const string AssetTransfersCancel = "AssetTransfers.Cancel";
    public const string AssetTransfersReverse = "AssetTransfers.Reverse";

    public const string AssetDisposalsPrepare = "AssetDisposals.Prepare";
    public const string AssetDisposalsSubmit = "AssetDisposals.Submit";
    public const string AssetDisposalsReturnForCorrection = "AssetDisposals.ReturnForCorrection";
    public const string AssetDisposalsExecute = "AssetDisposals.Execute";
    public const string AssetDisposalsCancel = "AssetDisposals.Cancel";
    public const string AssetDisposalsReverse = "AssetDisposals.Reverse";

    public const string AssetRevaluationsPrepare = "AssetRevaluations.Prepare";
    public const string AssetRevaluationsSubmit = "AssetRevaluations.Submit";
    public const string AssetRevaluationsReturnForCorrection = "AssetRevaluations.ReturnForCorrection";
    public const string AssetRevaluationsExecute = "AssetRevaluations.Execute";
    public const string AssetRevaluationsCancel = "AssetRevaluations.Cancel";
    public const string AssetRevaluationsReverse = "AssetRevaluations.Reverse";

    public const string AssetImpairmentsPrepare = "AssetImpairments.Prepare";
    public const string AssetImpairmentsSubmit = "AssetImpairments.Submit";
    public const string AssetImpairmentsReturnForCorrection = "AssetImpairments.ReturnForCorrection";
    public const string AssetImpairmentsExecute = "AssetImpairments.Execute";
    public const string AssetImpairmentsCancel = "AssetImpairments.Cancel";
    public const string AssetImpairmentsReverse = "AssetImpairments.Reverse";

    public const string AssetDepreciationPrepare = "AssetDepreciation.Prepare";
    public const string AssetDepreciationSubmit = "AssetDepreciation.Submit";
    public const string AssetDepreciationApprove = "AssetDepreciation.Approve";
    public const string AssetDepreciationReturnForCorrection = "AssetDepreciation.ReturnForCorrection";
    public const string AssetDepreciationExecute = "AssetDepreciation.Execute";
    public const string AssetDepreciationCancel = "AssetDepreciation.Cancel";
    public const string AssetDepreciationReverse = "AssetDepreciation.Reverse";

    public const string AssetCountsPrepare = "AssetCounts.Prepare";
    public const string AssetCountsSubmit = "AssetCounts.Submit";
    public const string AssetCountsApprove = "AssetCounts.Approve";
    public const string AssetCountsReturnForCorrection = "AssetCounts.ReturnForCorrection";
    public const string AssetCountsCancel = "AssetCounts.Cancel";
    public const string AssetCountsReverse = "AssetCounts.Reverse";

    public const string AssetCostAdditionsView = "AssetCostAdditions.View";
    public const string AssetCostAdditionsPrepare = "AssetCostAdditions.Prepare";
    public const string AssetCostAdditionsSubmit = "AssetCostAdditions.Submit";
    public const string AssetCostAdditionsApprove = "AssetCostAdditions.Approve";
    public const string AssetCostAdditionsReturnForCorrection = "AssetCostAdditions.ReturnForCorrection";
    public const string AssetCostAdditionsExecute = "AssetCostAdditions.Execute";
    public const string AssetCostAdditionsCancel = "AssetCostAdditions.Cancel";
    public const string AssetCostAdditionsReverse = "AssetCostAdditions.Reverse";

    /// <summary>
    /// Shared read permission for cross-type operation screens: the shared list, review queue,
    /// generic detail, journal links, and history (DEP-036). Type-specific routes keep their
    /// exact <c>{Type}.{Action}</c> policy and handlers still filter/deny per type.
    /// </summary>
    public const string AssetOperationsView = "AssetOperations.View";

    /// <summary>Manual re-drive of a stalled operation's outbox message (FR-014e), gated separately from execution.</summary>
    public const string AssetOperationsReDriveProcessing = "AssetOperations.ReDriveProcessing";

    // ─── Legacy operation-scoped codes ──────────────────────────────────
    // Referenced only by the legacy use cases and endpoint groups that T015 and
    // T026 delete.

    public const string AssetTransfersView = "AssetTransfers.View";
    public const string AssetTransfersCreate = "AssetTransfers.Create";
    public const string AssetTransfersExecute = "AssetTransfers.Execute";

    public const string AssetDisposalsView = "AssetDisposals.View";
    public const string AssetDisposalsCreate = "AssetDisposals.Create";
    public const string AssetDisposalsApprove = "AssetDisposals.Approve";
    public const string AssetDisposalsPost = "AssetDisposals.Post";

    public const string AssetRevaluationsView = "AssetRevaluations.View";
    public const string AssetRevaluationsCreate = "AssetRevaluations.Create";
    public const string AssetRevaluationsApprove = "AssetRevaluations.Approve";
    public const string AssetRevaluationsPost = "AssetRevaluations.Post";

    public const string AssetImpairmentsView = "AssetImpairments.View";
    public const string AssetImpairmentsCreate = "AssetImpairments.Create";
    public const string AssetImpairmentsApprove = "AssetImpairments.Approve";
    public const string AssetImpairmentsPost = "AssetImpairments.Post";

    public const string AssetDepreciationView = "AssetDepreciation.View";
    public const string AssetDepreciationRun = "AssetDepreciation.Run";
    public const string AssetDepreciationPost = "AssetDepreciation.Post";

    public const string AssetOpeningBalancesView = "AssetOpeningBalances.View";
    public const string AssetOpeningBalancesCreate = "AssetOpeningBalances.Create";
    public const string AssetOpeningBalancesUpdate = "AssetOpeningBalances.Update";
    public const string AssetOpeningBalancesApprove = "AssetOpeningBalances.Approve";
    public const string AssetOpeningBalancesImport = "AssetOpeningBalances.Import";

    public const string AssetCountsView = "AssetCounts.View";
    public const string AssetCountsCreate = "AssetCounts.Create";
    public const string AssetCountsExecute = "AssetCounts.Execute";
    public const string AssetCountsReview = "AssetCounts.Review";

    public const string AssetRecognitionsView = "AssetRecognitions.View";
    public const string AssetRecognitionsCreate = "AssetRecognitions.Create";
    public const string AssetRecognitionsApprove = "AssetRecognitions.Approve";


    // ─── Inventory ────────────────────────────────────────────────────
    public const string ItemsView = "Items.View";
    public const string ItemsCreate = "Items.Create";
    public const string ItemsUpdate = "Items.Update";

    public const string ItemCategoriesView = "ItemCategories.View";
    public const string ItemCategoriesCreate = "ItemCategories.Create";
    public const string ItemCategoriesUpdate = "ItemCategories.Update";

    public const string UnitsView = "Units.View";
    public const string UnitsCreate = "Units.Create";
    public const string UnitsUpdate = "Units.Update";

    public const string WarehousesView = "Warehouses.View";
    public const string WarehousesCreate = "Warehouses.Create";
    public const string WarehousesUpdate = "Warehouses.Update";

    public const string LocationsView = "Locations.View";
    public const string LocationsCreate = "Locations.Create";
    public const string LocationsUpdate = "Locations.Update";

    public const string GoodsReceiptNotesView = "GoodsReceiptNotes.View";
    public const string GoodsReceiptNotesCreate = "GoodsReceiptNotes.Create";
    public const string GoodsReceiptNotesApprove = "GoodsReceiptNotes.Approve";
    public const string GoodsReceiptNotesReject = "GoodsReceiptNotes.Reject";

    public const string StockTakesView = "StockTakes.View";
    public const string StockTakesCreate = "StockTakes.Create";
    public const string StockTakesStart = "StockTakes.Start";
    public const string StockTakesComplete = "StockTakes.Complete";
    public const string StockTakesApprove = "StockTakes.Approve";

    public const string StockTransactionsView = "StockTransactions.View";

    public const string StockIssuesView = "StockIssues.View";
    public const string StockIssuesCreate = "StockIssues.Create";
    public const string StockIssuesPost = "StockIssues.Post";
    public const string StockIssuesReverse = "StockIssues.Reverse";

    // ─── Banking ──────────────────────────────────────────────────────
    public const string BankStatementsView = "BankStatements.View";
    public const string BankStatementsCreate = "BankStatements.Create";
    public const string BankStatementsImport = "BankStatements.Import";

    public const string BankReconciliationView = "BankReconciliation.View";
    public const string BankReconciliationCreate = "BankReconciliation.Create";
    public const string BankReconciliationApprove = "BankReconciliation.Approve";

    // ─── Approval Rules ───────────────────────────────────────────────
    public const string ApprovalRulesView = "ApprovalRules.View";
    public const string ApprovalRulesManage = "ApprovalRules.Manage";

    // ─── Workflow ─────────────────────────────────────────────────────
    public const string WorkflowDefinitionsView = "WorkflowDefinitions.View";
    public const string WorkflowDefinitionsManage = "WorkflowDefinitions.Manage";
    public const string WorkflowInstancesView = "WorkflowInstances.View";
    public const string WorkflowInstancesExecute = "WorkflowInstances.Execute";
    public const string WorkflowHistoryView = "WorkflowHistory.View";

    // ─── Security ─────────────────────────────────────────────────────
    public const string RolesView = "Roles.View";
    public const string RolesCreate = "Roles.Create";
    public const string RolesUpdate = "Roles.Update";
    public const string RolesDelete = "Roles.Delete";

    public const string PermissionsView = "Permissions.View";

    // ─── Users ───────────────────────────────────────────────────────
    public const string UsersView = "Users.View";
    public const string UsersCreate = "Users.Create";
    public const string UsersUpdate = "Users.Update";
    public const string UsersDeactivate = "Users.Deactivate";
    public const string UsersManageSessions = "Users.ManageSessions";
    public const string UsersResetLogin = "Users.ResetLogin";
    public const string UsersManageRoles = "Users.ManageRoles";

    // ─── Documents ────────────────────────────────────────────────────
    public const string DocumentsView = "Documents.View";
    public const string DocumentsUpload = "Documents.Upload";
    public const string DocumentsDelete = "Documents.Delete";
    public const string DocumentsDownload = "Documents.Download";

    // ─── System ───────────────────────────────────────────────────────
    public const string SystemAdmin = "System.Admin";

    // ─── Organization ─────────────────────────────────────────────────
    public const string OrgUnitsView = "OrgUnits.View";
    public const string OrgUnitsCreate = "OrgUnits.Create";
    public const string OrgUnitsUpdate = "OrgUnits.Update";
    public const string OrgUnitsDelete = "OrgUnits.Delete";

    public const string EmployeesView = "Employees.View";
    public const string EmployeesCreate = "Employees.Create";
    public const string EmployeesUpdate = "Employees.Update";
    public const string EmployeesDelete = "Employees.Delete";

    public const string CostCentersView = "CostCenters.View";
    public const string CostCentersCreate = "CostCenters.Create";
    public const string CostCentersUpdate = "CostCenters.Update";
    public const string CostCentersDelete = "CostCenters.Delete";

    public const string ProjectsView = "Projects.View";
    public const string ProjectsCreate = "Projects.Create";
    public const string ProjectsUpdate = "Projects.Update";
    public const string ProjectsDelete = "Projects.Delete";

    // ─── Accounting Reports ────────────────────────────────────────────
    public const string ViewBalanceSheet = "Accounting.Reports.BalanceSheet";
    public const string ViewIncomeStatement = "Accounting.Reports.IncomeStatement";
    public const string ViewGeneralLedger = "Accounting.Reports.GeneralLedger";
    public const string ViewCashFlow = "Accounting.Reports.CashFlow";
    public const string ViewTrialBalance = "Accounting.Reports.TrialBalance";
    public const string ExportReports = "Accounting.Reports.Export";
    public const string PrintReports = "Accounting.Reports.Print";

    // ─── BackgroundJobs ──────────────────────────────────────────────
    public const string BackgroundJobsView = "BackgroundJobs.View";
    public const string BackgroundJobsManage = "BackgroundJobs.Manage";

    // ─── Notifications ──────────────────────────────────────────────
    public const string NotificationsView = "Notifications.View";
    public const string NotificationsMarkRead = "Notifications.MarkRead";
    public const string NotificationsDelete = "Notifications.Delete";
    public const string NotificationsCreate = "Notifications.Create";

    // ─── FinancialControl ────────────────────────────────────────────
    public const string FinancialControlLapseYear = "FinancialControl.LapseYear";
    public const string FinancialControlApproveFinalAccount = "FinancialControl.ApproveFinalAccount";

    // ─── Dashboard ───────────────────────────────────────────────────
    public const string DashboardView = "Dashboard.View";

    // ─── Reporting ──────────────────────────────────────────────────
    public const string ReportingViewBudgetExecution = "Reporting.ViewBudgetExecution";
    public const string ReportingViewRevenueCollections = "Reporting.ViewRevenueCollections";
    public const string ReportingViewDisbursementRegister = "Reporting.ViewDisbursementRegister";
    public const string ReportingViewTrialBalanceReport = "Reporting.ViewTrialBalanceReport";
    public const string ReportingExportReports = "Reporting.ExportReports";
}
