import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { api } from '@/shared/api';
import type { OperationType } from '../../shared/status';
import type { PaginatedList, ReverseOperationResponse } from '../shared/types';
import { configFor } from '../shared/config';
import { operationsQueryKeys } from './useOperations';

/**
 * Per-type document hooks. The eight families share the same lifecycle route
 * shapes, so one factory keeps the endpoints and cache keys in a single place.
 */
export function useTypeList<T>(type: OperationType, params?: Record<string, unknown>) {
  const config = configFor(type);
  return useQuery({
    queryKey: operationsQueryKeys.typeList(type, params),
    queryFn: () => api.get<PaginatedList<T>>(config.apiBase, { params }),
  });
}

export function useTypeDetail<T>(type: OperationType, id: number) {
  const config = configFor(type);
  return useQuery({
    queryKey: operationsQueryKeys.typeDetail(type, id),
    queryFn: () => api.get<T>(`${config.apiBase}/${id}`),
    enabled: id > 0,
  });
}

/** Detail routes that return a paged wrapper (header + one page of lines). */
export function useTypePagedDetail<T>(type: OperationType, id: number, linePage: number, linePageSize = 50) {
  const config = configFor(type);
  return useQuery({
    queryKey: [...operationsQueryKeys.typeDetail(type, id), linePage, linePageSize],
    queryFn: () => api.get<T>(`${config.apiBase}/${id}`, { params: { linePage, linePageSize } }),
    enabled: id > 0,
  });
}

function useInvalidateType(type: OperationType, id?: number) {
  const queryClient = useQueryClient();
  return () => {
    queryClient.invalidateQueries({ queryKey: operationsQueryKeys.all });
    if (id) {
      queryClient.invalidateQueries({ queryKey: operationsQueryKeys.typeDetail(type, id) });
    }
  };
}

export function useCreateTypeDocument(type: OperationType) {
  const config = configFor(type);
  const invalidate = useInvalidateType(type);
  return useMutation({
    mutationFn: (body: unknown) => api.post<number>(config.apiBase, body),
    onSuccess: invalidate,
  });
}

export function useUpdateTypeDocument(type: OperationType, id: number) {
  const config = configFor(type);
  const invalidate = useInvalidateType(type, id);
  return useMutation({
    mutationFn: (body: unknown) => api.put<unknown>(`${config.apiBase}/${id}`, body),
    onSuccess: invalidate,
  });
}

export function useAddTypeLine(type: OperationType, id: number) {
  const config = configFor(type);
  const invalidate = useInvalidateType(type, id);
  return useMutation({
    mutationFn: (body: unknown) => api.post<unknown>(`${config.apiBase}/${id}/lines`, body),
    onSuccess: invalidate,
  });
}

export function useDeleteTypeLine(type: OperationType, id: number) {
  const config = configFor(type);
  const invalidate = useInvalidateType(type, id);
  return useMutation({
    mutationFn: (lineId: number) =>
      api.delete<void>(`${config.apiBase}/${id}/lines/${lineId}`),
    onSuccess: invalidate,
  });
}

// ── Lifecycle actions ───────────────────────────────────────────────────────

export interface LifecycleTarget {
  assetOperationId: number;
  rowVersion: string;
}

export interface ReverseTarget extends LifecycleTarget {
  effectiveDate: string;
  reason: string;
}

export interface ReasonTarget extends LifecycleTarget {
  reason: string;
}

export interface ExecuteTarget extends LifecycleTarget {
  assetGroupId?: number;
}

export function useOperationActions(type: OperationType) {
  const config = configFor(type);
  const invalidate = useInvalidateType(type);

  const submit = useMutation({
    mutationFn: ({ assetOperationId, rowVersion }: LifecycleTarget) =>
      api.post<void>(`${config.apiBase}/${assetOperationId}/submit`, { rowVersion }),
    onSuccess: invalidate,
  });

  const approve = useMutation({
    mutationFn: ({
      assetOperationId,
      rowVersion,
      comments,
    }: LifecycleTarget & { comments?: string }) =>
      api.post<void>(`${config.apiBase}/${assetOperationId}/approve`, { rowVersion, comments }),
    onSuccess: invalidate,
  });

  const returnForCorrection = useMutation({
    mutationFn: ({ assetOperationId, rowVersion, reason }: ReasonTarget) =>
      api.post<void>(`${config.apiBase}/${assetOperationId}/return`, { rowVersion, reason }),
    onSuccess: invalidate,
  });

  const cancel = useMutation({
    mutationFn: ({ assetOperationId, rowVersion, reason }: ReasonTarget) =>
      api.post<void>(`${config.apiBase}/${assetOperationId}/cancel`, { rowVersion, reason }),
    onSuccess: invalidate,
  });

  const reverse = useMutation({
    mutationFn: ({ assetOperationId, rowVersion, effectiveDate, reason }: ReverseTarget) =>
      api.post<ReverseOperationResponse>(`${config.apiBase}/${assetOperationId}/reverse`, {
        rowVersion,
        effectiveDate,
        reason,
      }),
    onSuccess: invalidate,
  });

  const execute = useMutation({
    mutationFn: ({ assetOperationId, rowVersion, assetGroupId }: ExecuteTarget) =>
      api.post<void>(
        `${config.apiBase}/${assetOperationId}/execute`,
        config.executeIsComplete
          ? { rowVersion }
          : config.executeNeedsAssetGroup
            ? { assetGroupId }
            : undefined,
      ),
    onSuccess: invalidate,
  });

  return { config, submit, approve, returnForCorrection, cancel, execute, reverse };
}
