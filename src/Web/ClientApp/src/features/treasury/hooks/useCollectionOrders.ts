import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { handleLifecycleError } from '@/shared/api/result-to-ui';
import {
  CollectionOrdersClient,
  CreateCollectionOrderCommand,
  CollectionOrderStatus,
} from '@/web-api-client';
import { apiFetchFn } from '@/shared/api/http';

const client = new CollectionOrdersClient(undefined, apiFetchFn);

export function useCollectionOrders(filters?: {
  revenueClaimId?: number;
  status?: CollectionOrderStatus;
}) {
  return useQuery({
    queryKey: ['collection-orders', 'list', filters],
    queryFn: () => client.collectionOrdersAll(filters?.revenueClaimId, filters?.status),
  });
}

export function useCreateCollectionOrder() {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (data: CreateCollectionOrderCommand) => client.collectionOrders(data),
    onSuccess: () => qc.invalidateQueries({ queryKey: ['collection-orders'] }),
    onError: handleLifecycleError,
  });
}
