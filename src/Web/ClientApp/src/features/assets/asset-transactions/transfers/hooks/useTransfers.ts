import {
  useCreateTypeDocument,
  useTypeDetail,
  useTypeList,
  useTypePagedDetail,
  useUpdateTypeDocument,
} from '../../../operations/hooks/useTypeOperations';
import type {
  PagedTransferDetail,
  TransferListResponse,
} from '../../../operations/shared/types';

const TYPE = 'Transfer' as const;

export interface TransferListParams {
  search?: string;
  status?: string;
  fromDate?: string;
  toDate?: string;
  page?: number;
}

export function useTransfersList(params?: TransferListParams) {
  return useTypeList<TransferListResponse>(
    TYPE,
    params as Record<string, unknown> | undefined,
  );
}

export function useTransferDetail(id: number, linePage = 1) {
  return useTypePagedDetail<PagedTransferDetail>(TYPE, id, linePage);
}

/** Header-only read, used by the edit form to prefill without paging lines. */
export function useTransferHeader(id: number) {
  return useTypeDetail<PagedTransferDetail>(TYPE, id);
}

export function useCreateTransfer() {
  return useCreateTypeDocument(TYPE);
}

export function useUpdateTransfer(id: number) {
  return useUpdateTypeDocument(TYPE, id);
}
