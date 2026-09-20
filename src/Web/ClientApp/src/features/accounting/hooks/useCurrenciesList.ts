import { useQuery } from '@tanstack/react-query';
import { CurrenciesClient } from '../../../web-api-client';
import { apiFetchFn } from '@/shared/api/http';

const client = new CurrenciesClient(undefined, apiFetchFn);

export function useCurrenciesList(filters?: { isActive?: boolean }) {
  return useQuery({
    queryKey: ['currencies', filters],
    queryFn: () => client.currenciesAll(filters?.isActive),
  });
}
