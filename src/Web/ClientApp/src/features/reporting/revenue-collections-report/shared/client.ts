// Revenue Collections Report — export via the canonical authenticated download.

import { buildExportUrl, downloadBlobExport } from '@/shared/utils/download';

export interface RevenueCollectionsExportParams {
  fiscalYearId: number;
  fiscalPeriodId?: number;
  fundId?: number;
  revenueAccountId?: number;
  partyId?: number;
  paymentMethod?: string;
}

export async function downloadRevenueCollectionsExport(
  params: RevenueCollectionsExportParams,
  format: 'xlsx' | 'pdf',
): Promise<void> {
  const url = buildExportUrl('/api/RevenueCollectionsReports/export', {
    format,
    FiscalYearId: params.fiscalYearId,
    FiscalPeriodId: params.fiscalPeriodId,
    FundId: params.fundId,
    RevenueAccountId: params.revenueAccountId,
    PartyId: params.partyId,
    PaymentMethod: params.paymentMethod,
  });
  await downloadBlobExport(url, `RevenueCollections-${new Date().toISOString().slice(0, 10)}.${format}`);
}
