import { useQuery } from '@tanstack/react-query';
import { api } from '@/shared/api';

export interface PurchaseOrderDetailLine {
  id: number;
  itemId: number;
  itemName?: string;
  unitId: number;
  unitName?: string;
  orderedQuantity: number;
  receivedQuantity: number;
  remainingQuantity: number;
  unitPrice?: number;
  netUnitPrice?: number;
}

export interface PurchaseOrderForGRN {
  id: number;
  ponumber: string;
  supplierPartyId: number;
  supplierName?: string;
  status: string;
  lines: PurchaseOrderDetailLine[];
}

export interface PurchaseOrderListItem {
  id: number;
  purchaseOrderNumber: string;
  supplierName?: string;
  status: string;
}

export function usePurchaseOrderForGRN(id: number) {
  return useQuery({
    queryKey: ['purchaseOrder', id],
    queryFn: () => api.get<PurchaseOrderForGRN>(`/api/PurchaseOrders/${id}`),
    enabled: id > 0,
  });
}

export function usePurchaseOrdersForGRN() {
  return useQuery({
    queryKey: ['purchaseOrders', 'forGRN'],
    queryFn: () =>
      api.get<{ items: PurchaseOrderListItem[]; totalCount: number }>('/api/PurchaseOrders', {
        params: { pageSize: 200 },
      }),
  });
}
