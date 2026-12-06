import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { api } from '@/shared/api';
import type { DepreciationScheduleResponse } from '@/web-api-client';
import type { PaginatedList } from '../../operations/shared/types';
import type {
  DepreciationLineResponse,
  DepreciationRunListResponse,
  DepreciationRunResponse,
  PreviewDepreciationRequest,
  PreviewDepreciationResult,
  RunDepreciationRequest,
} from '../../operations/shared/types';
import { operationsQueryKeys } from '../../operations/hooks/useOperations';

const TYPE = 'Depreciation' as const;
const BASE = '/api/AssetDepreciation';

export interface DepreciationListParams {
  search?: string;
  status?: string;
  fiscalPeriodId?: number;
  fromDate?: string;
  toDate?: string;
  page?: number;
}

export function useDepreciationRuns(params?: DepreciationListParams) {
  return useQuery({
    queryKey: operationsQueryKeys.typeList(TYPE, params),
    queryFn: () =>
      api.get<PaginatedList<DepreciationRunListResponse>>(BASE, {
        params: params as Record<string, unknown> | undefined,
      }),
  });
}

export function useDepreciationSchedule(assetId: number, asOfDate?: string) {
  return useQuery({
    queryKey: [...operationsQueryKeys.typeDetail(TYPE, assetId), 'schedule', asOfDate],
    queryFn: () =>
      api.get<DepreciationScheduleResponse>(`${BASE}/schedules/asset/${assetId}`, {
        params: { asOfDate },
      }),
    enabled: assetId > 0,
  });
}

export function useDepreciationRun(id: number) {
  return useQuery({
    queryKey: operationsQueryKeys.typeDetail(TYPE, id),
    queryFn: () => api.get<DepreciationRunResponse>(`${BASE}/${id}`),
    enabled: id > 0,
  });
}

export function useDepreciationLines(id: number, page = 1, pageSize = 50) {
  return useQuery({
    queryKey: [...operationsQueryKeys.typeDetail(TYPE, id), 'lines', page, pageSize],
    queryFn: () =>
      api.get<PaginatedList<DepreciationLineResponse>>(`${BASE}/${id}/lines`, {
        params: { page, pageSize },
      }),
    enabled: id > 0,
  });
}

export interface RunDepreciationResult {
  assetOperationId: number;
  processedCount: number;
  skippedCount: number;
  remainingCount: number;
  isComplete: boolean;
  rowVersion: string;
}

export function usePreviewDepreciation() {
  return useMutation({
    mutationFn: (body: PreviewDepreciationRequest) =>
      api.post<PreviewDepreciationResult>(`${BASE}/preview`, body),
  });
}

export function useRunDepreciation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (body: RunDepreciationRequest) => {
      let result = await api.post<RunDepreciationResult>(BASE, body);
      // The run is batched server-side; keep going until the plan is exhausted.
      let guard = 0;
      while (!result.isComplete && result.remainingCount > 0 && guard < 100) {
        result = await api.post<RunDepreciationResult>(BASE, {
          ...body,
          assetOperationId: result.assetOperationId,
        });
        guard += 1;
      }
      return result;
    },
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: operationsQueryKeys.all });
    },
  });
}
