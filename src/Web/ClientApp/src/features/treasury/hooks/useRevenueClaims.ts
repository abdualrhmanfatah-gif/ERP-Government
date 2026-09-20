import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { handleLifecycleError } from '@/shared/api/result-to-ui';
import {
  RevenueClaimsClient,
  CreateRevenueClaimCommand,
  ClaimStatus,
} from '@/web-api-client';
import { apiFetchFn } from '@/shared/api/http';

const client = new RevenueClaimsClient(undefined, apiFetchFn);

export function useRevenueClaims(filters?: {
  partyId?: number;
  status?: ClaimStatus;
}) {
  return useQuery({
    queryKey: ['revenue-claims', 'list', filters],
    queryFn: () => client.revenueClaimsAll(filters?.partyId, filters?.status),
  });
}

export function useCreateRevenueClaim() {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (data: CreateRevenueClaimCommand) => client.revenueClaims(data),
    onSuccess: () => qc.invalidateQueries({ queryKey: ['revenue-claims'] }),
    onError: handleLifecycleError,
  });
}
