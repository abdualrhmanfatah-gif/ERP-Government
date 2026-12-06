import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { api } from '@/shared/api';
import type { OperationType } from '../../shared/status';
import type {
  AssetHistoryEntryResponse,
  AssetOperationListResponse,
  AssetOperationProcessingStatus,
  OperationByIdResponse,
  OperationHistoryItemResponse,
  OperationJournalLinksResponse,
  PaginatedList,
  ProcessingStatusItem,
  ReviewQueueItemResponse,
} from '../shared/types';

export const operationsQueryKeys = {
  all: ['assetOps'] as const,
  list: (params?: Record<string, unknown>) => [...operationsQueryKeys.all, 'list', params] as const,
  review: (params?: Record<string, unknown>) => [...operationsQueryKeys.all, 'review', params] as const,
  processing: (params?: Record<string, unknown>) => [...operationsQueryKeys.all, 'processing', params] as const,
  detail: (id: number) => [...operationsQueryKeys.all, 'detail', id] as const,
  history: (id: number) => [...operationsQueryKeys.all, 'history', id] as const,
  journal: (id: number) => [...operationsQueryKeys.all, 'journal', id] as const,
  assetHistory: (assetId: number, asOf?: string) =>
    [...operationsQueryKeys.all, 'assetHistory', assetId, asOf ?? null] as const,
  typeList: (type: OperationType, params?: Record<string, unknown>) =>
    [...operationsQueryKeys.all, type, 'list', params] as const,
  typeDetail: (type: OperationType, id: number) =>
    [...operationsQueryKeys.all, type, 'detail', id] as const,
};

// ── Shared reads ────────────────────────────────────────────────────────────

export interface OperationsListParams {
  search?: string;
  type?: OperationType;
  status?: string;
  fromDate?: string;
  toDate?: string;
  assetId?: number;
  assetGroupId?: number;
  organizationalUnitId?: number;
  createdById?: number;
  approvedById?: number;
  page?: number;
  pageSize?: number;
}

export function useOperationsList(params?: OperationsListParams) {
  return useQuery({
    queryKey: operationsQueryKeys.list(params as Record<string, unknown> | undefined),
    queryFn: () =>
      api.get<PaginatedList<AssetOperationListResponse>>('/api/AssetOperations', {
        params: params as Record<string, unknown> | undefined,
      }),
  });
}

export interface ReviewQueueParams {
  type?: OperationType;
  status?: string;
  fromDate?: string;
  toDate?: string;
  createdById?: number;
  organizationalUnitId?: number;
  page?: number;
  pageSize?: number;
}

export function useReviewQueue(params?: ReviewQueueParams) {
  return useQuery({
    queryKey: operationsQueryKeys.review(params as Record<string, unknown> | undefined),
    queryFn: () =>
      api.get<PaginatedList<ReviewQueueItemResponse>>('/api/AssetOperations/review-queue', {
        params: params as Record<string, unknown> | undefined,
      }),
  });
}

export interface ProcessingMonitorParams {
  failedOnly?: boolean;
  type?: OperationType;
  stage?: string;
  effect?: string;
  fromDate?: string;
  toDate?: string;
  page?: number;
  pageSize?: number;
}

export function useProcessingMonitor(params?: ProcessingMonitorParams) {
  return useQuery({
    queryKey: operationsQueryKeys.processing(params as Record<string, unknown> | undefined),
    queryFn: () =>
      api.get<PaginatedList<ProcessingStatusItem>>('/api/AssetOperations/processing', {
        params: params as Record<string, unknown> | undefined,
      }),
  });
}

export function useOperationDetail(id: number) {
  return useQuery({
    queryKey: operationsQueryKeys.detail(id),
    queryFn: () => api.get<OperationByIdResponse>(`/api/AssetOperations/${id}`),
    enabled: id > 0,
  });
}

export function useOperationHistory(id: number, enabled = true) {
  return useQuery({
    queryKey: operationsQueryKeys.history(id),
    queryFn: () =>
      api.get<OperationHistoryItemResponse[]>(`/api/AssetOperations/${id}/history`),
    enabled: id > 0 && enabled,
  });
}

export function useOperationJournalLinks(id: number, enabled = true) {
  return useQuery({
    queryKey: operationsQueryKeys.journal(id),
    queryFn: () =>
      api.get<OperationJournalLinksResponse>(`/api/AssetOperations/${id}/journal-links`),
    enabled: id > 0 && enabled,
  });
}

export function useAssetHistory(assetId: number, asOf?: string) {
  return useQuery({
    queryKey: operationsQueryKeys.assetHistory(assetId, asOf),
    queryFn: () =>
      api.get<AssetHistoryEntryResponse[]>(`/api/Assets/${assetId}/history`, { params: { asOf } }),
    enabled: assetId > 0,
  });
}

// ── Processing re-drive ─────────────────────────────────────────────────────

export interface ReDriveRequest {
  assetOperationId: number;
  stage: string;
  effect: string;
}

export function useReDriveProcessing() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({ assetOperationId, stage, effect }: ReDriveRequest) =>
      api.post<void>(`/api/AssetOperations/${assetOperationId}/processing/redrive`, {
        stage,
        effect,
      }),
    onSuccess: (_data, variables) => {
      queryClient.invalidateQueries({ queryKey: operationsQueryKeys.all });
      queryClient.invalidateQueries({
        queryKey: operationsQueryKeys.detail(variables.assetOperationId),
      });
    },
  });
}

/** Read the processing projection for one operation (same derivation as the monitor). */
export function useOperationProcessing(id: number) {
  const detail = useOperationDetail(id);
  return {
    ...detail,
    processing: detail.data?.processing as AssetOperationProcessingStatus | undefined,
  };
}
