import {
  useCreateTypeDocument,
  useTypeList,
  useTypePagedDetail,
} from '../../../operations/hooks/useTypeOperations';
import type {
  DisposalListResponse,
  PagedDisposalDetail,
} from '../../../operations/shared/types';

const TYPE = 'Disposal' as const;

export interface DisposalListParams {
  search?: string;
  status?: string;
  fromDate?: string;
  toDate?: string;
  page?: number;
}

export function useDisposalsList(params?: DisposalListParams) {
  return useTypeList<DisposalListResponse>(
    TYPE,
    params as Record<string, unknown> | undefined,
  );
}

export function useDisposalDetail(id: number, linePage = 1) {
  return useTypePagedDetail<PagedDisposalDetail>(TYPE, id, linePage);
}

export function useCreateDisposal() {
  return useCreateTypeDocument(TYPE);
}
