import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { api } from '@/shared/api';
import type { PaginatedList } from '../../operations/shared/types';
import type {
  CountDetailResponse,
  CountImportResult,
  CountLineResponse,
  CountListResponse,
  RecordCountLineRequest,
  StartCountRequest,
  UpdateCountLineRequest,
} from '../../operations/shared/types';
import { operationsQueryKeys } from '../../operations/hooks/useOperations';

const TYPE = 'Count' as const;
const BASE = '/api/AssetCounts';
const linesKey = (id: number, params?: Record<string, unknown>) =>
  [...operationsQueryKeys.typeDetail(TYPE, id), 'lines', params] as const;

export interface CountListParams {
  search?: string;
  status?: string;
  fromDate?: string;
  toDate?: string;
  page?: number;
  pageSize?: number;
}

export interface CountLineParams {
  search?: string;
  foundState?: string;
  isMatch?: boolean;
  physicalLocationId?: number;
  assetId?: number;
  page?: number;
  pageSize?: number;
}

export function useCountsList(params?: CountListParams) {
  return useQuery({
    queryKey: operationsQueryKeys.typeList(TYPE, params),
    queryFn: () =>
      api.get<PaginatedList<CountListResponse>>(BASE, {
        params: params as Record<string, unknown> | undefined,
      }),
  });
}

export function useCountDetail(id: number) {
  return useQuery({
    queryKey: operationsQueryKeys.typeDetail(TYPE, id),
    queryFn: () => api.get<CountDetailResponse>(`${BASE}/${id}`),
    enabled: id > 0,
  });
}

export function useCountLines(id: number, params?: CountLineParams) {
  return useQuery({
    queryKey: linesKey(id, params as Record<string, unknown> | undefined),
    queryFn: () =>
      api.get<PaginatedList<CountLineResponse>>(`${BASE}/${id}/lines`, {
        params: params as Record<string, unknown> | undefined,
      }),
    enabled: id > 0,
  });
}

function useInvalidateCount(id: number) {
  const queryClient = useQueryClient();
  return () => {
    queryClient.invalidateQueries({ queryKey: operationsQueryKeys.typeDetail(TYPE, id) });
    queryClient.invalidateQueries({ queryKey: [...operationsQueryKeys.typeDetail(TYPE, id), 'lines'] });
    queryClient.invalidateQueries({ queryKey: operationsQueryKeys.all });
  };
}

export function useStartCount() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (body: StartCountRequest) => api.post<number>(BASE, body),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: operationsQueryKeys.all }),
  });
}

export function useRecordCountLine(id: number) {
  const invalidate = useInvalidateCount(id);
  return useMutation({
    mutationFn: (body: RecordCountLineRequest) =>
      api.post<number>(`${BASE}/${id}/lines`, body),
    onSuccess: invalidate,
  });
}

export function useUpdateCountLine(id: number, lineId: number) {
  const invalidate = useInvalidateCount(id);
  return useMutation({
    mutationFn: (body: UpdateCountLineRequest) =>
      api.put<void>(`${BASE}/${id}/lines/${lineId}`, body),
    onSuccess: invalidate,
  });
}

export function useDeleteCountLine(id: number) {
  const invalidate = useInvalidateCount(id);
  return useMutation({
    mutationFn: ({ lineId, rowVersion }: { lineId: number; rowVersion: string }) =>
      api.delete<void>(`${BASE}/${id}/lines/${lineId}`, { params: { rowVersion } }),
    onSuccess: invalidate,
  });
}

export function useImportCountLines(id: number) {
  const invalidate = useInvalidateCount(id);
  return useMutation({
    mutationFn: (file: File) =>
      api.upload<CountImportResult>(`${BASE}/${id}/lines/import`, file, { fieldName: 'file' }),
    onSuccess: invalidate,
  });
}

export function useReviewCount(id: number) {
  const invalidate = useInvalidateCount(id);
  return useMutation({
    mutationFn: (rowVersion: string) => api.post<void>(`${BASE}/${id}/review`, { rowVersion }),
    onSuccess: invalidate,
  });
}

export function useCompleteCount(id: number) {
  const invalidate = useInvalidateCount(id);
  return useMutation({
    mutationFn: (rowVersion: string) => api.post<void>(`${BASE}/${id}/execute`, { rowVersion }),
    onSuccess: invalidate,
  });
}

export { downloadBlobExport } from '@/shared/utils/download';
