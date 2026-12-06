import { useMutation, useQueryClient } from '@tanstack/react-query';
import { AccountsClient, CreateAccountCommand } from '../../../web-api-client';
import { apiFetchFn } from '@/shared/api/http';

const client = new AccountsClient("", apiFetchFn);

export function useCreateAccount() {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (data: Record<string, unknown>) => {
      const cmd = CreateAccountCommand.fromJS(data);
      return client.accountsPOST(cmd);
    },
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: ['accounts'] });
      qc.invalidateQueries({ queryKey: ['account-group-detail'] });
    },
  });
}
