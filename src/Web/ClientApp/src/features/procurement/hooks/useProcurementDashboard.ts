import { useQuery } from '@tanstack/react-query';
import { ProcurementDashboardClient } from '../../../web-api-client';
import { apiFetchFn } from '@/shared/api/http';

const client = new ProcurementDashboardClient(undefined, apiFetchFn);

export function useProcurementDashboard() {
  return useQuery({
    queryKey: ['procurement-dashboard'],
    queryFn: () => client.procurementDashboard(),
  });
}
