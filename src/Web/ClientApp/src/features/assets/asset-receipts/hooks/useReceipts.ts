import { useAddTypeLine, useCreateTypeDocument, useTypeList, useTypePagedDetail } from '../../operations/hooks/useTypeOperations';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { api } from '@/shared/api';
import { operationsQueryKeys } from '../../operations/hooks/useOperations';
import type {
  AddReceiptLineRequest,
  AssetReceiptListResponse,
  PagedReceiptDetail,
} from '../../operations/shared/types';

const TYPE = 'Receipt' as const;

export interface ReceiptListParams {
  search?: string;
  status?: string;
  sourceType?: string;
  fromDate?: string;
  toDate?: string;
  page?: number;
  pageSize?: number;
}

export function useReceiptsList(params?: ReceiptListParams) {
  return useTypeList<AssetReceiptListResponse>(TYPE, params as Record<string, unknown> | undefined);
}

export function useReceiptDetail(id: number, linePage = 1, linePageSize = 50) {
  return useTypePagedDetail<PagedReceiptDetail>(TYPE, id, linePage, linePageSize);
}

export function useCreateReceipt() {
  return useCreateTypeDocument(TYPE);
}

export function useAddReceiptLine(id: number) {
  return useAddTypeLine(TYPE, id);
}

export interface RecordInspectionInput {
  lineId: number;
  isAccepted: boolean;
  condition?: string;
  rejectionReason?: string;
  notes?: string;
}

export function useRecordReceiptInspection(id: number) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({ lineId, ...body }: RecordInspectionInput) =>
      api.post<void>(`/api/AssetReceipts/${id}/lines/${lineId}/inspection`, body),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: operationsQueryKeys.all });
    },
  });
}

export type { AddReceiptLineRequest };
