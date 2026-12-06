import {
  useAddTypeLine,
  useCreateTypeDocument,
  useTypeList,
  useTypePagedDetail,
} from '../../../operations/hooks/useTypeOperations';
import type {
  AddRevaluationLineRequest,
  PagedRevaluationDetail,
  RevaluationListResponse,
} from '../../../operations/shared/types';

const TYPE = 'Revaluation' as const;

export interface RevaluationListParams {
  search?: string;
  status?: string;
  fromDate?: string;
  toDate?: string;
  assetGroupId?: number;
  page?: number;
}

export function useRevaluationsList(params?: RevaluationListParams) {
  return useTypeList<RevaluationListResponse>(
    TYPE,
    params as Record<string, unknown> | undefined,
  );
}

export function useRevaluationDetail(id: number, linePage = 1) {
  return useTypePagedDetail<PagedRevaluationDetail>(TYPE, id, linePage);
}

export function useCreateRevaluation() {
  return useCreateTypeDocument(TYPE);
}

export function useAddRevaluationLine(id: number) {
  return useAddTypeLine(TYPE, id);
}

export type { AddRevaluationLineRequest };
