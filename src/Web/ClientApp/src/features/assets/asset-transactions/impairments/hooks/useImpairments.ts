import {
  useAddTypeLine,
  useCreateTypeDocument,
  useTypeList,
  useTypePagedDetail,
} from '../../../operations/hooks/useTypeOperations';
import type {
  AddImpairmentLineRequest,
  ImpairmentListResponse,
  PagedImpairmentDetail,
} from '../../../operations/shared/types';

const TYPE = 'Impairment' as const;

export interface ImpairmentListParams {
  search?: string;
  status?: string;
  fromDate?: string;
  toDate?: string;
  page?: number;
}

export function useImpairmentsList(params?: ImpairmentListParams) {
  return useTypeList<ImpairmentListResponse>(
    TYPE,
    params as Record<string, unknown> | undefined,
  );
}

export function useImpairmentDetail(id: number, linePage = 1) {
  return useTypePagedDetail<PagedImpairmentDetail>(TYPE, id, linePage);
}

export function useCreateImpairment() {
  return useCreateTypeDocument(TYPE);
}

export function useAddImpairmentLine(id: number) {
  return useAddTypeLine(TYPE, id);
}

export type { AddImpairmentLineRequest };
