// Payment Orders URL helpers.
// All CRUD/lifecycle calls live in hooks/usePaymentOrders.ts on the generated
// PaymentOrdersClient with the canonical apiFetchFn transport.

export const paymentOrdersClient = {
  exportPaymentOrderPdf: (id: number) => `/api/PaymentOrders/${id}/export-pdf`,
};
