// Budget Execution Report — export via the canonical authenticated download.

import { buildExportUrl, downloadBlobExport } from '@/shared/utils/download';

export interface BudgetExecutionExportParams {
  fiscalYearId: number;
  fundId?: number;
  programId?: number;
  projectId?: number;
  budgetItemId?: number;
}

export async function downloadBudgetExecutionExport(
  params: BudgetExecutionExportParams,
  format: 'xlsx' | 'pdf',
): Promise<void> {
  const url = buildExportUrl('/api/BudgetExecutionReports/export', {
    format,
    FiscalYearId: params.fiscalYearId,
    FundId: params.fundId,
    ProgramId: params.programId,
    ProjectId: params.projectId,
    BudgetItemId: params.budgetItemId,
  });
  await downloadBlobExport(url, `BudgetExecution-${new Date().toISOString().slice(0, 10)}.${format}`);
}
