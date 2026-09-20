import { useQuery } from '@tanstack/react-query';
import { DashboardClient } from '../../../web-api-client';
import { apiFetchFn } from '@/shared/api/http';

const client = new DashboardClient(undefined, apiFetchFn);

export function useDashboard(fiscalYearId?: number, fiscalPeriodId?: number) {
  return useQuery({
    queryKey: ['dashboard-finance', fiscalYearId ?? null, fiscalPeriodId ?? null],
    queryFn: () => client.dashboard(fiscalYearId, fiscalPeriodId),
  });
}
