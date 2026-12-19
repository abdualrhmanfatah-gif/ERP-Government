/**
 * Permission policy strings.
 * Source: src/Application/Common/Security/PermissionCodes.cs
 */

export const PERMISSIONS = {
  Currencies: {
    View: 'Currencies.View',
    Create: 'Currencies.Create',
    Update: 'Currencies.Update',
    Activate: 'Currencies.Activate',
    Deactivate: 'Currencies.Deactivate',
  },
  ExchangeRates: {
    View: 'ExchangeRates.View',
    Create: 'ExchangeRates.Create',
    Update: 'ExchangeRates.Update',
    Activate: 'ExchangeRates.Activate',
    Deactivate: 'ExchangeRates.Deactivate',
  },
  FiscalYears: {
    View: 'FiscalYears.View',
    Create: 'FiscalYears.Create',
    Update: 'FiscalYears.Update',
    Open: 'FiscalYears.Open',
  },
  FiscalPeriods: {
    View: 'FiscalPeriods.View',
    Create: 'FiscalPeriods.Create',
    Update: 'FiscalPeriods.Update',
    Lock: 'FiscalPeriods.Lock',
    Unlock: 'FiscalPeriods.Unlock',
  },
  DocumentSequences: {
    View: 'DocumentSequences.View',
    Create: 'DocumentSequences.Create',
    Update: 'DocumentSequences.Update',
    Deactivate: 'DocumentSequences.Deactivate',
  },
  ClosingEntries: {
    View: 'ClosingEntries.View',
    Generate: 'ClosingEntries.Generate',
    Approve: 'ClosingEntries.Approve',
    Post: 'ClosingEntries.Post',
    Reverse: 'ClosingEntries.Reverse',
  },
  Accounting: {
    ChartOfAccounts: {
      Read: 'Accounting.ChartOfAccounts.Read',
      Create: 'Accounting.ChartOfAccounts.Create',
      Edit: 'Accounting.ChartOfAccounts.Edit',
    },
    Journals: {
      Read: 'Accounting.Journals.Read',
      Create: 'Accounting.Journals.Create',
      Edit: 'Accounting.Journals.Edit',
    },
    JournalEntries: {
      Read: 'Accounting.JournalEntries.Read',
      Create: 'Accounting.JournalEntries.Create',
      Submit: 'Accounting.JournalEntries.Submit',
      Approve: 'Accounting.JournalEntries.Approve',
      Post: 'Accounting.JournalEntries.Post',
      Reverse: 'Accounting.JournalEntries.Reverse',
      UpdateLines: 'Accounting.JournalEntries.UpdateLines',
      Cancel: 'Accounting.JournalEntries.Cancel',
    },
    Reports: {
      ViewBalanceSheet: 'Accounting.Reports.BalanceSheet',
      ViewIncomeStatement: 'Accounting.Reports.IncomeStatement',
      ViewGeneralLedger: 'Accounting.Reports.GeneralLedger',
      ViewCashFlow: 'Accounting.Reports.CashFlow',
      Export: 'Accounting.Reports.Export',
      Print: 'Accounting.Reports.Print',
    },
  },
  Suppliers: {
    View: 'Suppliers.View',
    Create: 'Suppliers.Create',
    Update: 'Suppliers.Update',
  },
  PurchaseRequests: {
    View: 'PurchaseRequests.View',
    Create: 'PurchaseRequests.Create',
    Submit: 'PurchaseRequests.Submit',
    Approve: 'PurchaseRequests.Approve',
    Reject: 'PurchaseRequests.Reject',
  },
  Quotations: {
    View: 'Quotations.View',
    Create: 'Quotations.Create',
  },
  PurchaseOrders: {
    View: 'PurchaseOrders.View',
    Create: 'PurchaseOrders.Create',
    Submit: 'PurchaseOrders.Submit',
    Approve: 'PurchaseOrders.Approve',
    Issue: 'PurchaseOrders.Issue',
    Cancel: 'PurchaseOrders.Cancel',
    Close: 'PurchaseOrders.Close',
    CreateAccrual: 'PurchaseOrders.CreateAccrual',
  },
  Vendors: {
    View: 'Suppliers.View',
    Create: 'Suppliers.Create',
    Update: 'Suppliers.Update',
    Activate: 'Suppliers.Activate',
    Deactivate: 'Suppliers.Deactivate',
  },
  Roles: {
    View: 'Roles.View',
    Create: 'Roles.Create',
    Edit: 'Roles.Edit',
  },
} as const;

export const BUDGET_PERMISSIONS = {
  BudgetTypes: {
    View: 'BudgetTypes.View',
    Create: 'BudgetTypes.Create',
    Update: 'BudgetTypes.Update',
  },
  Funds: {
    View: 'Funds.View',
    Create: 'Funds.Create',
    Update: 'Funds.Update',
    ToggleActive: 'Funds.ToggleActive',
  },
  BudgetClassifications: {
    View: 'BudgetClassifications.View',
    Create: 'BudgetClassifications.Create',
    Update: 'BudgetClassifications.Update',
  },
  Budgets: {
    View: 'Budgets.View',
    Create: 'Budgets.Create',
    Update: 'Budgets.Update',
    Submit: 'Budgets.Submit',
    Approve: 'Budgets.Approve',
    Activate: 'Budgets.Activate',
    Suspend: 'Budgets.Suspend',
    Close: 'Budgets.Close',
    Cancel: 'Budgets.Cancel',
  },
  BudgetItems: {
    View: 'BudgetItems.View',
    Create: 'BudgetItems.Create',
    Update: 'BudgetItems.Update',
    Delete: 'BudgetItems.Delete',
  },
  Appropriations: {
    View: 'Appropriations.View',
    Create: 'Appropriations.Create',
    Update: 'Appropriations.Update',
    Delete: 'Appropriations.Delete',
    Submit: 'Appropriations.Submit',
    Approve: 'Appropriations.Approve',
    Activate: 'Appropriations.Activate',
    Suspend: 'Appropriations.Suspend',
    Close: 'Appropriations.Close',
    Cancel: 'Appropriations.Cancel',
    Reverse: 'Appropriations.Reverse',
  },
  Encumbrances: {
    View: 'Encumbrances.View',
    Create: 'Encumbrances.Create',
    Submit: 'Encumbrances.Submit',
    Approve: 'Encumbrances.Approve',
    Activate: 'Encumbrances.Activate',
    Release: 'Encumbrances.Release',
    Close: 'Encumbrances.Close',
    Cancel: 'Encumbrances.Cancel',
    Reverse: 'Encumbrances.Reverse',
  },
  BudgetTransactions: {
    View: 'BudgetTransactions.View',
    Create: 'BudgetTransactions.Create',
    Update: 'BudgetTransactions.Update',
    Delete: 'BudgetTransactions.Delete',
    Submit: 'BudgetTransactions.Submit',
    Approve: 'BudgetTransactions.Approve',
    Post: 'BudgetTransactions.Post',
    Cancel: 'BudgetTransactions.Cancel',
    Reverse: 'BudgetTransactions.Reverse',
  },
} as const;

// ─── Procurement (PROC) ─────────────────────────────────────────────

export const PROCUREMENT_PERMISSIONS = {
  PurchaseRequests: {
    View: 'PurchaseRequests.View',
    Create: 'PurchaseRequests.Create',
    Update: 'PurchaseRequests.Update',
    Submit: 'PurchaseRequests.Submit',
    Approve: 'PurchaseRequests.Approve',
    Cancel: 'PurchaseRequests.Cancel',
  },
  GoodsReceipts: {
    View: 'GoodsReceiptNotes.View',
    Create: 'GoodsReceiptNotes.Create',
    Confirm: 'GoodsReceiptNotes.Approve',
    Reject: 'GoodsReceiptNotes.Reject',
  },
  SupplierInvoices: {
    View: 'SupplierInvoices.View',
    Create: 'SupplierInvoices.Create',
    Submit: 'SupplierInvoices.Submit',
    Match: 'SupplierInvoices.Match',
    Cancel: 'SupplierInvoices.Cancel',
  },
  PurchaseOrders: {
    View: 'PurchaseOrders.View',
    Create: 'PurchaseOrders.Create',
    Submit: 'PurchaseOrders.Submit',
    Approve: 'PurchaseOrders.Approve',
    Issue: 'PurchaseOrders.Issue',
    Cancel: 'PurchaseOrders.Cancel',
    Close: 'PurchaseOrders.Close',
    CreateAccrual: 'PurchaseOrders.CreateAccrual',
  },
} as const;
