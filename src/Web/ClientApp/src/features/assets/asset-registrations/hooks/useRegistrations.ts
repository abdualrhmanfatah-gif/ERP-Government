import { useMutation, useQueryClient } from '@tanstack/react-query';
import { api } from '@/shared/api';
import { configFor } from '../../operations/shared/config';
import { useCreateTypeDocument, useTypeList, useTypePagedDetail } from '../../operations/hooks/useTypeOperations';
import { operationsQueryKeys } from '../../operations/hooks/useOperations';
import { assetKeys } from '../../assets/hooks/useAssets';
import type {
  AddRegistrationLineRequest,
  AssetRegistrationListResponse,
  PagedRegistrationDetail,
} from '../../operations/shared/types';

const TYPE = 'Registration' as const;

export interface RegistrationListParams {
  search?: string;
  status?: string;
  sourceType?: string;
  fromDate?: string;
  toDate?: string;
  page?: number;
}

export function useRegistrationsList(params?: RegistrationListParams) {
  return useTypeList<AssetRegistrationListResponse>(
    TYPE,
    params as Record<string, unknown> | undefined,
  );
}

export function useRegistrationDetail(id: number, linePage = 1, linePageSize = 50) {
  return useTypePagedDetail<PagedRegistrationDetail>(TYPE, id, linePage, linePageSize);
}

export function useCreateRegistration() {
  return useCreateTypeDocument(TYPE);
}

/** Q14: edits the registration header while the document is still a Draft. */
export function useUpdateRegistration(id: number) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (data: {
      operationDate: string;
      sourceType?: string;
      counterAccountId: number;
      documentNumber?: string;
      notes?: string;
      rowVersion: string;
    }) => {
      await api.put(`/api/AssetRegistrations/${id}`, { assetOperationId: id, ...data });
    },
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: operationsQueryKeys.typeDetail(TYPE, id) });
      queryClient.invalidateQueries({ queryKey: operationsQueryKeys.all });
    },
  });
}

export function useAddRegistrationLine(id: number) {
  const queryClient = useQueryClient();
  const config = configFor(TYPE);

  return useMutation({
    mutationFn: (body: AddRegistrationLineRequest) =>
      api.post<unknown>(`${config.apiBase}/${id}/lines`, body),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: operationsQueryKeys.all });
      queryClient.invalidateQueries({ queryKey: operationsQueryKeys.typeDetail(TYPE, id) });
      queryClient.invalidateQueries({ queryKey: assetKeys.all });
    },
  });
}

export type { AddRegistrationLineRequest };
