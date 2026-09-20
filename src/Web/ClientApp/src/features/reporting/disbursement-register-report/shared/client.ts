// Disbursement Register Report — export via the canonical authenticated download.

import { buildExportUrl, downloadBlobExport } from '@/shared/utils/download';

export interface DisbursementRegisterExportParams {
  fiscalYearId: number;
  fiscalPeriodId?: number;
  fundId?: number;
  status?: string;
  approverId?: number;
}

export async function downloadDisbursementRegisterExport(
  params: DisbursementRegisterExportParams,
  format: 'xlsx' | 'pdf',
): Promise<void> {
  const url = buildExportUrl('/api/DisbursementRegisterReports/export', {
    format,
    FiscalYearId: params.fiscalYearId,
    FiscalPeriodId: params.fiscalPeriodId,
    FundId: params.fundId,
    Status: params.status,
    ApproverId: params.approverId,
  });
  await downloadBlobExport(url, `DisbursementRegister-${new Date().toISOString().slice(0, 10)}.${format}`);
}
