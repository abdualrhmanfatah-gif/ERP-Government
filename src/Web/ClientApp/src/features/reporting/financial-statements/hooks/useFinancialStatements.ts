import { useQuery } from '@tanstack/react-query';
import {
  FiscalYearsClient,
  FiscalPeriodsClient,
  type BalanceSheetDto,
  type IncomeStatementDto,
  type CashFlowStatementDto,
  type GeneralLedgerDto,
} from '@/web-api-client';
import { api } from '@/shared/api';
import { reportingKeys } from '@/shared/api/query-keys';
import type { FinancialStatementFilters, GeneralLedgerFilters } from '../shared/types';
import { apiFetchFn } from '@/shared/api/http';

const fiscalYearsClient = new FiscalYearsClient("", apiFetchFn);
const fiscalPeriodsClient = new FiscalPeriodsClient("", apiFetchFn);

export function useBalanceSheet(filters: FinancialStatementFilters | null, displayLevel: number) {
  return useQuery({
    queryKey: [...reportingKeys.balanceSheet(filters), displayLevel],
    queryFn: (): Promise<BalanceSheetDto> =>
      api.get<BalanceSheetDto>('/api/Reports/balance-sheet', {
        params: {
          AsOfDate: filters!.asOfDate,
          FiscalPeriodId: filters!.fiscalPeriodId,
          DisplayLevel: displayLevel,
        },
      }),
    enabled: filters !== null,
  });
}

export function useIncomeStatement(filters: FinancialStatementFilters | null, displayLevel: number) {
  return useQuery({
    queryKey: [...reportingKeys.incomeStatement(filters), displayLevel],
    queryFn: (): Promise<IncomeStatementDto> =>
      api.get<IncomeStatementDto>('/api/Reports/income-statement', {
        params: {
          StartDate: filters!.startDate,
          EndDate: filters!.endDate,
          DisplayLevel: displayLevel,
        },
      }),
    enabled: filters !== null,
  });
}

export function useCashFlowStatement(filters: FinancialStatementFilters | null, displayLevel: number) {
  return useQuery({
    queryKey: [...reportingKeys.cashFlowStatement(filters), displayLevel],
    queryFn: (): Promise<CashFlowStatementDto> =>
      api.get<CashFlowStatementDto>('/api/Reports/cash-flow', {
        params: {
          StartDate: filters!.startDate,
          EndDate: filters!.endDate,
          DisplayLevel: displayLevel,
        },
      }),
    enabled: filters !== null,
  });
}

export function useGeneralLedger(filters: GeneralLedgerFilters | null, displayLevel: number) {
  return useQuery({
    queryKey: [...reportingKeys.generalLedger(filters), displayLevel],
    queryFn: (): Promise<GeneralLedgerDto> =>
      api.get<GeneralLedgerDto>('/api/Reports/general-ledger', {
        params: {
          AccountId: filters!.accountId,
          AccountCode: filters!.accountCode,
          FiscalPeriodId: filters!.fiscalPeriodId,
          StartDate: filters!.startDate,
          EndDate: filters!.endDate,
          Page: filters!.page,
          PageSize: filters!.pageSize,
          DisplayLevel: displayLevel,
        },
      }),
    enabled: filters !== null,
  });
}

export function useFinancialStatementFiscalYears() {
  return useQuery({
    queryKey: ['reporting', 'financial-statements', 'fiscal-years'],
    queryFn: () => fiscalYearsClient.fiscalYearsAll(true),
  });
}

export function useFinancialStatementPeriods(fiscalYearId: number | undefined) {
  return useQuery({
    queryKey: ['reporting', 'financial-statements', 'periods', fiscalYearId],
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
