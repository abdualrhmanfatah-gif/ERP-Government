import { useQuery } from '@tanstack/react-query';
import { AccountsClient } from '../../../web-api-client';
import { apiFetchFn } from '@/shared/api/http';

const client = new AccountsClient(undefined, apiFetchFn);

export function useAccountDetail(id: number | null) {
  return useQuery({
    queryKey: ['account', id],
    queryFn: () => client.accountsGET(id!),
    enabled: id !== null && id > 0,
  });
}
