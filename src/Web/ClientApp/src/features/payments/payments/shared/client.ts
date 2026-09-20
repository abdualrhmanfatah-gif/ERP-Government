import {
  PaymentsClient,
  RecordPaymentRequest,
  type PaymentDto,
  type PaymentMethod,
} from '../../../../web-api-client';
import { apiFetchFn } from '@/shared/api/http';
import { api } from '@/shared/api';

const generatedClient = new PaymentsClient(undefined, apiFetchFn);

export const paymentsClient = {
  // Shared wrapper adapter: the backend DateOnly query parameters must keep their
  // "yyyy-MM-dd" wire form (the generated client serializes them as ISO date-time),
  // and the backend has no method filter — it is applied client-side to preserve
  // the existing UI behavior.
  async list(filters?: { method?: string; status?: string; from?: string; to?: string }): Promise<PaymentDto[]> {
    const items = await api.get<PaymentDto[]>('/api/Payments', {
      params: {
        status: filters?.status,
        fromDate: filters?.from,
        toDate: filters?.to,
      },
    });
    if (!filters?.method) return items;
    return items.filter((payment) => payment.paymentMethod === filters.method);
  },

  getById: (id: number) => generatedClient.paymentsGET(id),

  record: (cmd: {
    paymentOrderId: number;
    paymentMethod: PaymentMethod;
    referenceNumber?: string;
    notes?: string;
  }) =>
    generatedClient.paymentsPOST(new RecordPaymentRequest({
      paymentOrderId: cmd.paymentOrderId,
      paymentMethod: cmd.paymentMethod,
      referenceNumber: cmd.referenceNumber,
      notes: cmd.notes,
    })),
};
