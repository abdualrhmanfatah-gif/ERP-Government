import { useQuery } from '@tanstack/react-query';
import { api } from '@/shared/api';

export interface PurchaseRequestDetailLine {
  id: number;
  itemId: number;
  unitId: number;
  requestedQuantity: number;
  approvedQuantity?: number;
  unitCostEstimate?: number;
}

export interface PurchaseRequestDetail {
  id: number;
  requestNumber: string;
  status: string;
  lines: PurchaseRequestDetailLine[];
}

export function usePurchaseRequestDetail(id: number) {
  return useQuery({
    queryKey: ['purchaseRequest', id],
    queryFn: () => api.get<PurchaseRequestDetail>(`/api/PurchaseRequests/${id}`),
    enabled: id > 0,
  });
}

export interface QuotationDetailLine {
  id: number;
  purchaseRequestDetailId: number;
  itemId: number;
  unitId: number;
  quantity: number;
  unitPrice?: number;
  discountPercent?: number;
  taxPercent?: number;
}

export interface QuotationDetail {
  id: number;
  quotationNumber: string;
  supplierPartyId: number;
  status: string;
  currencyCode?: string;
  exchangeRate?: number;
  paymentTerms?: string;
  deliveryTerms?: string;
  lines: QuotationDetailLine[];
}

export function useQuotationDetail(id: number) {
  return useQuery({
    queryKey: ['quotation', id],
    queryFn: () => api.get<QuotationDetail>(`/api/Quotations/${id}`),
    enabled: id > 0,
  });
}
