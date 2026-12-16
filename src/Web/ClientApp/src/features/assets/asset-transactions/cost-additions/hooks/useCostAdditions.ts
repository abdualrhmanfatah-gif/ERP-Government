import {
  useCreateTypeDocument,
  useTypeDetail,
  useTypeList,
  useUpdateTypeDocument,
} from '../../../operations/hooks/useTypeOperations';
import type {
  CostAdditionDetailResponse,
  CostAdditionListResponse,
} from '../../../operations/shared/types';

const TYPE = 'CostAddition' as const;

export interface CostAdditionListParams {
  search?: string;
  status?: string;
  assetId?: number;
  currencyId?: number;
  fromDate?: string;
  toDate?: string;
  page?: number;
}

export function useCostAdditionsList(params?: CostAdditionListParams) {
  return useTypeList<CostAdditionListResponse>(
    TYPE,
    params as Record<string, unknown> | undefined,
  );
}

export function useCostAdditionDetail(id: number) {
  return useTypeDetail<CostAdditionDetailResponse>(TYPE, id);
}

export function useCreateCostAddition() {
  return useCreateTypeDocument(TYPE);
}

export function useUpdateCostAddition(id: number) {
  return useUpdateTypeDocument(TYPE, id);
}
