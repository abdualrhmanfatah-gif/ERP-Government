import { useQuery } from '@tanstack/react-query';
import { api } from '@/shared/api';
import type { StockTransaction, PaginatedList } from '../shared/types';

export function useStockTransactions(params?: {
  search?: string;
  itemId?: number;
  warehouseId?: number;
  locationId?: number;
  transactionType?: string;
  page?: number;
  pageSize?: number;
}) {
  return useQuery({
    queryKey: ['stockTransactions', params],
    queryFn: () => api.get<PaginatedList<StockTransaction>>('/api/StockTransactions', { params }),
  });
}