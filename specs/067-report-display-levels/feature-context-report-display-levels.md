# Feature Context: Report Display Levels

## Document Metadata

- **Generated**: 2026-12-18
- **Input Type**: simple_description
- **Source**: User request and clarifications: account-based accounting reports only; three levels; screen, PDF, Excel, and print must match. User explicitly asked for study only, no implementation.
- **Status**: CLOSED

---

## Original Request

> اريد جميع التقارير تدعم المستويات مثل الميزانية العمومية
>
> دراسة الميزة فقط وعدم البدء بالتنفيذ.

### Clarifications Received

- Scope is **account-based accounting reports only**; non-account reports such as budget execution and transaction registers are excluded.
- The three levels correspond to account hierarchy depths **1, 2, and 3**; accounts deeper than level 3 are grouped at level 3.
- Determine hierarchy depth by traversing the account parent relationship (`ParentId`), not by account-code length or the current persisted `Level` value.
- The selected level must be consistent across the screen, PDF, Excel, and print.
- Include the General Ledger, Account Statement, and the standalone Cash Flow Statement if it is presented as a separate report.

## Problem Statement

The Balance Sheet currently offers إجمالي / تحليلي display choices, while other account-based accounting reports have no matching control. The user wants three selectable levels across account-based reports, with the same chosen level on screen, in PDF and Excel exports, and in print. The exact mapping of the three levels to account hierarchy depth is still open.

**Evidence**: User request and code inspection: `BalanceSheetReportPage` has a detail-level selector; sibling report pages and the reports-group specification show different report data models and detail interactions.
**Frequency**: Unknown; no usage telemetry or support data was reviewed.
**Impact**: Users may receive more account detail than needed or lack a requested roll-up view. This impact is inferred from the requested summary/detail choice.

## Core Intent Analysis

### WHO (Target Users)

Authorized users of account-based accounting reports. Specific job roles and permission boundaries are not specified by the request.

### WHAT (Desired Outcome)

Allow users to choose one of three reporting levels consistently across account-based reports: hierarchy depths 1, 2, and 3, determined from the `ParentId` tree, with deeper accounts grouped under level 3. The selected level must yield consistent totals and remain the same across the screen, print, PDF, and Excel.

### WHEN (Trigger Conditions)

When a user opens, reviews, prints, or exports an account-based accounting report and needs one of the three agreed levels of account detail.

### WHY (Problem Being Solved)

The Balance Sheet is the only inspected report with an explicit level control. Other reports use different structures and drill-down behaviors, so copying its visible selector across every report would not necessarily give the same useful meaning.

## Non-Goals (Explicit Exclusions)

| Non-Goal | Rationale |
|----------|-----------|
| Changing accounting formulas, posted-entry rules, or report amounts | The request concerns reporting levels; it does not ask to change financial rules. |
| Adding or changing report permissions | Existing report access is permission-based and is outside the stated need. |
| Creating new report types or changing transactional workflows | No new business reports or mutations were requested. |

## Codebase Research

### Similar Patterns Found

#### Balance Sheet detail selector

- **Location**: `src/Web/ClientApp/src/features/reporting/financial-statements/pages/BalanceSheetReportPage.tsx:118-125,195,331-361`
- **What it does**: Offers إجمالي / تحليلي; the summary view limits visible accounts by account-code length (`<= 6`), while analytical view shows all returned lines. It defaults to analytical.
- **Relevance**: This is the direct precedent named by the user.
- **Reusable**: The visible level choices and account hierarchy presentation are useful references. The fixed code-length rule may or may not be the intended shared definition of a level.

#### Balance Sheet export behavior

- **Location**: `src/Web/ClientApp/src/features/reporting/financial-statements/pages/BalanceSheetReportPage.tsx:236-246`; `src/Web/Endpoints/Reports/Reports.cs:100,116-120,210-229`
- **What it does**: The screen sends `isAnalytical` on export. The endpoint applies the same account-code-length cutoff when it builds the exported sections.
- **Relevance**: Any agreed level choice may need to stay consistent between screen, Excel, PDF, and browser print.
- **Reusable**: Existing screen/export flow can serve as a behavior reference; current implementation applies level handling specifically to the Balance Sheet.

### Existing Report Inventory

The current report navigation lists nine screens in `src/Web/ClientApp/src/layouts/navigation.ts:49-58`. The local working copy maps the Current Operations screen to the Income Statement query; the standalone Cash Flow query still exists in the application/spec but is not a separate navigation item in this inventory. The navigation also includes a separate Account Statement route.

| Account-based report | Current detail behavior | What remains unclear for levels |
|--------|-------------------------|--------------------------------|
| Balance Sheet | إجمالي / تحليلي selector. Account-code length cutoff in summary. | Replace two-mode behavior with depths 1, 2, and 3 derived from `ParentId`; group deeper accounts at level 3. |
| Income Statement | Revenue and expense sections grouped by account group; account lines are returned from posted journal-entry lines. | How should parent accounts summarize descendant balances at each level? |
| Current Operations | Current local page uses the Income Statement query and presents revenue/expense sections. | Treat it as the same report/query as Income Statement unless product navigation establishes a distinct report. |
| Cash Flow Statement | A separate Cash Flow query and DTO exist; the current navigation does not show it as a separate page. | Included if surfaced as a separate report; define account-level aggregation consistently with the three hierarchy depths. |
| General Ledger | Transaction-level entries, optional account and period filters, server pagination. | Included; define how hierarchy levels group/select accounts while retaining transaction traceability. |
| Trial Balance | Account rows with opening, movement, and closing amounts; account movement can be opened from a row. | Define parent aggregation while preserving debit/credit balance and totals. |
| Account Statement | Dedicated account-statement route for one account. | Included; at a selected level, determine how descendant accounts contribute while preserving transaction detail. |

Budget Execution, Revenue Collections, Disbursement Register, and Availability Snapshot are excluded by the clarified account-based scope. Revenue voucher details may contain account lines, but that does not make the voucher report itself in scope.

#### Account-based statement behavior

- **Location**: `src/Application/Accounting/Reports/BalanceSheet/GetBalanceSheetQueryHandler.cs:71-100,183-208`; `src/Application/Accounting/Reports/IncomeStatement/GetIncomeStatementQueryHandler.cs:20-50,64-89`
- **What it does**: The Balance Sheet rolls balances up through parent account IDs before building report sections. The Income Statement groups posted journal-entry lines by account group and includes account codes and names; the inspected handler does not show the same parent roll-up step.
- **Relevance**: A summary view must have a clear rule for descendant accounts and totals; merely hiding deeper lines may not produce a complete summary for every report.
- **Reusable**: These handlers identify the current source data and demonstrate that report calculation paths differ.

#### Other report patterns

- **Location**: `src/Web/ClientApp/src/features/reporting/financial-statements/pages/GeneralLedgerReportPage.tsx:73-80,129-150`; `src/Web/ClientApp/src/features/reporting/trial-balance-report/pages/TrialBalanceReportPage.tsx:51-67`; report pages under `features/reporting/{budget-execution,revenue-collections,disbursement-register}-report/`
- **What it does**: Ledger and transaction reports expose detail through account filters, row expansion/detail views, or pagination rather than a summary/analytical selector.
- **Relevance**: Those interactions are alternatives to account-depth display and may not map to the Balance Sheet selector.
- **Reusable**: Existing drill-down and filtering behavior can inform which reports have meaningful hierarchy levels.

#### Existing specifications

- **Location**: `specs/007-financial-reports/spec.md:38-100,157-164`; `specs/044-reports-group/spec.md:28-36,38-38,318-390,390-478`
- **What they do**: Define the financial reports and the RPT report group, including server-side pagination for the General Ledger, drill-down for budget/revenue/disbursement reports, and shared export parity requirements.
- **Relevance**: They show existing behavioral constraints and distinguish summary reports from detailed transaction reports; neither defines a common display-level contract.
- **Reusable**: Existing report scope, amount integrity, export parity, and drill-down requirements.

### Existing Infrastructure

- Balance Sheet screen and generic report export already have an `isAnalytical` parameter, but the current endpoint applies it only to Balance Sheet sections.
- The reporting group includes account reports, budget-item reports, and transaction registers. Their rows do not share one hierarchy.
- Existing report specifications require exported report data to match the screen and prohibit the frontend from recomputing financial amounts.
- No cross-report level definition or selector contract was found in the inspected pages and specs.

### Code References

- `src/Web/ClientApp/src/layouts/navigation.ts:49-58` - current reporting navigation inventory.
- `src/Web/ClientApp/src/features/reporting/financial-statements/pages/BalanceSheetReportPage.tsx:118-125,195,236-246,331-361` - only inspected page with level selection and display filtering.
- `src/Web/Endpoints/Reports/Reports.cs:100,116-120,210-229` - export parameter and Balance Sheet account-depth filter.
- `src/Application/Accounting/Reports/BalanceSheet/GetBalanceSheetQueryHandler.cs:71-100,183-208` - account-parent roll-up and section aggregation.
- `src/Application/Accounting/Reports/IncomeStatement/GetIncomeStatementQueryHandler.cs:20-50,64-89` - income/expense source lines and grouping.
- `src/Web/ClientApp/src/features/reporting/financial-statements/pages/GeneralLedgerReportPage.tsx:73-80,129-150` - ledger detail and pagination.
- `src/Web/ClientApp/src/features/reporting/trial-balance-report/pages/TrialBalanceReportPage.tsx:51-67` - account rows and account movement interaction.
- `specs/007-financial-reports/spec.md:157-164` - financial report calculation and pagination requirements.
- `specs/044-reports-group/spec.md:38-110,183-250,251-318,318-390,390-478` - report group scope and report-specific details.

## Use Scenarios

### Scenario 1: Review a concise account report

**Actor**: Authorized finance user.
**Trigger**: The user opens an account-based report for a selected period.
**Goal**: Review totals grouped at a higher account level without reading every leaf account.
**Expected Outcome**: The report shows a clearly labeled summary, with totals that remain consistent with the underlying detailed report.

### Scenario 2: Trace a reported amount

**Actor**: Accountant or auditor.
**Trigger**: A summary value requires investigation.
**Goal**: See the underlying account-level entries or account balances.
**Expected Outcome**: The user can switch to the agreed detailed level or use the report's existing drill-down.

### Scenario 3: Share the selected level

**Actor**: Authorized report user.
**Trigger**: The user exports or prints the selected report.
**Goal**: Share the same level of detail that was reviewed on screen.
**Expected Outcome**: The output reflects the selected level and preserves the report's totals.

## Gap Analysis

| # | Category | Gap Description | Impact |
|---|----------|-----------------|--------|
| 1 | Behavior | Three levels are account hierarchy depths 1, 2, and 3 derived from `ParentId`; deeper accounts group at level 3. Existing code length and persisted `Level` values do not consistently represent this agreed hierarchy. | Different reports could display different account groups under the same selected level if they use different hierarchy sources. |
| 2 | Behavior | The Balance Sheet uses a fixed account-code length cutoff, and persisted `Level` is assigned inconsistently between seed and account-creation paths. | Report level selection must derive depth from the agreed `ParentId` hierarchy rather than reuse these inconsistent representations. |
| 3 | Behavior | Reports differ in whether they roll descendant balances to parent accounts or return journal lines directly. | Hiding lower-level rows alone may omit amounts or break apparent reconciliation. |
| 4 | Integration | General Ledger and Account Statement are transaction/account scoped, unlike summary statements. | The level rule must preserve traceability while grouping deeper accounts under level 3. |
| 5 | Scope | Current Operations uses the Income Statement query in the local working copy, while a separate Cash Flow query exists without a navigation page. | Current Operations is treated as Income Statement; standalone Cash Flow is in scope if surfaced independently. |

## Questions Requiring Resolution

### Q1: Report scope

- **Category**: Scope
- **Owner**: User/Stakeholder
- **Blocking**: No
- **Gap**: No remaining scope gap for the reports identified in current code; a separate Cash Flow screen is conditional on being surfaced.
- **Question**: Which account-based report screens are included?
- **Resolution**: User clarified the scope is account-based accounting reports only, including Balance Sheet, Income Statement/Current Operations, Trial Balance, General Ledger, Account Statement, and Cash Flow if it is presented as a separate report. Budget execution, revenue collections, disbursement register, and other non-account reports are excluded. Current Operations uses the Income Statement query in the local working copy.

### Q2: Meaning of a level

- **Category**: Behavior
- **Owner**: User/Stakeholder
- **Blocking**: No
- **Gap**: The current Balance Sheet labels are إجمالي / تحليلي, with summary using an account-code length cutoff of six characters; this does not yet encode the agreed three-depth contract.
- **Question**: What do the three levels represent, and how are deeper accounts handled?
- **Why It Matters**: This determines which account rows appear at each selection and how descendant balances contribute to totals.
- **Resolution**: User confirmed levels are account hierarchy depths 1, 2, and 3; accounts deeper than level 3 are grouped at level 3. Determine depth by traversing `ParentId`; do not use code length or the current `Account.Level` value as the source of truth.

### Q3: Export and print parity

- **Category**: Behavior
- **Owner**: User/Stakeholder
- **Blocking**: No
- **Gap**: The Balance Sheet currently carries its selected mode into Excel/PDF export; other reports do not expose the same control.
- **Question**: Should the selected level apply identically to screen, browser print, PDF, and Excel?
- **Why It Matters**: This affects what the user receives when sharing or printing a report.
- **Resolution**: User confirmed yes: all outputs must match the selected screen level.

### Q4: In-scope report inventory

- **Category**: Scope
- **Owner**: User/Stakeholder
- **Blocking**: No
- **Gap**: The account-based category contains both summary statements and transaction-level reports, and the local Current Operations page currently uses the Income Statement query.
- **Question**: Should General Ledger and Account Statement be included, and should the standalone Cash Flow Statement be included if it is surfaced as a separate report?
- **Why It Matters**: These reports have different account scopes and traceability expectations from Balance Sheet, Income Statement, and Trial Balance.
- **Resolution**: User confirmed General Ledger and Account Statement are included. Cash Flow is included if presented as a separate report. Current Operations currently uses the Income Statement query, so it is considered the same report for this scope unless the product later makes it distinct.

## Parking Lot (Deferred Ideas)

| Idea | Source | Priority for Future |
|------|--------|---------------------|
| Remember a user's preferred level across sessions | Not requested | Low |
| Add hierarchy-specific subtotal navigation or interactive expansion | Adjacent to level selection; needs separate confirmation | Medium |

## Resolved Goals

1. Define three clear and consistent hierarchy levels for account-based reports within the finalized report scope: levels 1, 2, and 3, grouping deeper accounts at level 3.
2. Ensure each level retains authoritative totals and account detail remains traceable where needed.
3. Make on-screen, printed, PDF, and Excel output follow the selected level.

## Next Steps

1. Define examples for how parent and descendant accounts appear at each level, including transaction-based reports.
2. Proceed to feature specification and implementation planning only when implementation is requested.

