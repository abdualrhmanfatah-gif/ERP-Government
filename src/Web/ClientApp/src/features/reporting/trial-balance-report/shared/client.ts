// Trial Balance Report — export via the canonical authenticated download.

import { buildExportUrl, downloadBlobExport } from '@/shared/utils/download';

export interface TrialBalanceExportParams {
  fiscalYearId: number;
  fiscalPeriodId?: number;
  displayLevel: number;
}

export async function downloadTrialBalanceExport(
  params: TrialBalanceExportParams,
  format: 'xlsx' | 'pdf',
): Promise<void> {
  const url = buildExportUrl('/api/TrialBalanceReports/export', {
    format,
    FiscalYearId: params.fiscalYearId,
    FiscalPeriodId: params.fiscalPeriodId,
    DisplayLevel: params.displayLevel,
  });
  await downloadBlobExport(url, `TrialBalance-${new Date().toISOString().slice(0, 10)}.${format}`);
}

export interface LedgerMovementExportParams {
  accountId: number;
  fiscalYearId: number;
  displayLevel: number;
}

export async function downloadLedgerMovementExport(
  params: LedgerMovementExportParams,
  format: 'xlsx' | 'pdf',
): Promise<void> {
  const url = buildExportUrl(`/api/TrialBalanceReports/${params.accountId}/ledger-movement/export`, {
    format,
    FiscalYearId: params.fiscalYearId,
    DisplayLevel: params.displayLevel,
  });
  await downloadBlobExport(url, `AccountStatement-${params.accountId}-${new Date().toISOString().slice(0, 10)}.${format}`);
}
