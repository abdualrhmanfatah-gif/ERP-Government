import { useQuery } from '@tanstack/react-query';
import { AccountsClient } from '../../../web-api-client';
import { apiFetchFn } from '@/shared/api/http';

const client = new AccountsClient("", apiFetchFn);

export function useAccountsList(filters?: {
  isActive?: boolean;
  accountGroupId?: number;
  isPostable?: boolean;
  normalBalance?: number;
}, enabled = true) {
  return useQuery({
    queryKey: ['accounts', filters],
    queryFn: () =>
      client.accountsAll(
        filters?.isActive,
        filters?.accountGroupId,
        filters?.isPostable,
        filters?.normalBalance,
      ),
    enabled,
  });
}
