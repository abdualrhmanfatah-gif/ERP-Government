import { useQuery } from '@tanstack/react-query';
import {
  FiscalYearsClient,
  FiscalPeriodsClient,
  type TrialBalanceReportDto,
  type LedgerMovementDto,
} from '@/web-api-client';
import { reportingKeys } from '@/shared/api/query-keys';
import type { TrialBalanceFilters } from '../shared/types';
import { apiFetchFn } from '@/shared/api/http';
import { api } from '@/shared/api';

const fiscalYearsClient = new FiscalYearsClient("", apiFetchFn);
const fiscalPeriodsClient = new FiscalPeriodsClient("", apiFetchFn);

export function useTrialBalanceReport(filters: TrialBalanceFilters | null, displayLevel: number) {
  return useQuery({
    queryKey: [...reportingKeys.trialBalance(filters), displayLevel],
    queryFn: (): Promise<TrialBalanceReportDto> => api.get<TrialBalanceReportDto>('/api/TrialBalanceReports', {
      params: {
        FiscalYearId: filters!.fiscalYearId,
        FiscalPeriodId: filters!.fiscalPeriodId,
        DisplayLevel: displayLevel,
      },
    }),
    enabled: filters !== null,
  });
}

export function useLedgerMovement(accountId: number | null, fiscalYearId: number | null, displayLevel: number) {
  return useQuery({
    queryKey: [...reportingKeys.ledgerMovement(accountId ?? 0, fiscalYearId ?? 0), displayLevel],
    queryFn: (): Promise<LedgerMovementDto> => api.get<LedgerMovementDto>(
      `/api/TrialBalanceReports/${accountId!}/ledger-movement`,
      { params: { FiscalYearId: fiscalYearId!, DisplayLevel: displayLevel } },
    ),
    enabled: accountId !== null && Number.isFinite(accountId) && fiscalYearId !== null,
  });
}

export function useTrialBalanceFiscalYears() {
  return useQuery({
    queryKey: ['reporting', 'trial-balance', 'fiscal-years'],
    queryFn: () => fiscalYearsClient.fiscalYearsAll(true),
  });
}

export function useTrialBalancePeriods(fiscalYearId: number | undefined) {
  return useQuery({
    queryKey: ['reporting', 'trial-balance', 'periods', fiscalYearId],
    queryFn: () => fiscalPeriodsClient.fiscalPeriodsAll(fiscalYearId!),
    enabled: fiscalYearId !== undefined,
  });
}

export function selectDefaultFiscalYear<T extends { status?: string; isActive?: boolean; yearNumber?: number }>(
  years: T[] | undefined,
): T | undefined {
  if (!years || years.length === 0) return undefined;
  return (
    years.find((y) => y.status === 'Open') ??
    years.find((y) => y.isActive) ??
    [...years].sort((a, b) => (b.yearNumber ?? 0) - (a.yearNumber ?? 0))[0]
  );
}
