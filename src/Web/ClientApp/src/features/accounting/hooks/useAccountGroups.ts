import { useQuery } from '@tanstack/react-query';
import { AccountGroupsClient } from '../../../web-api-client';
import { apiFetchFn } from '@/shared/api/http';

const client = new AccountGroupsClient(undefined, apiFetchFn);

export function useAccountGroups() {
  return useQuery({
    queryKey: ['accountGroups'],
    queryFn: async () => {
      const response = await client.accountGroupsGET(undefined, undefined, undefined, 1, 200);
      return response.items ?? [];
    },
  });
}
