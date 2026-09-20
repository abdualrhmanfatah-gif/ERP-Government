// Trial Balance Report — export via the canonical authenticated download.

import { buildExportUrl, downloadBlobExport } from '@/shared/utils/download';

export interface TrialBalanceExportParams {
  fiscalYearId: number;
  fiscalPeriodId?: number;
}

export async function downloadTrialBalanceExport(
  params: TrialBalanceExportParams,
  format: 'xlsx' | 'pdf',
): Promise<void> {
  const url = buildExportUrl('/api/TrialBalanceReports/export', {
    format,
    FiscalYearId: params.fiscalYearId,
    FiscalPeriodId: params.fiscalPeriodId,
  });
  await downloadBlobExport(url, `TrialBalance-${new Date().toISOString().slice(0, 10)}.${format}`);
}
