// Eligible voucher picker hook — FR-001 pre-filter: Approved + unassigned + method-matching
import { useMemo } from 'react';
import { useQuery } from '@tanstack/react-query';
import { ReceiptVouchersClient, PaymentMethod, ReceiptVoucherStatus } from '../../../web-api-client';
import { apiFetchFn } from '@/shared/api/http';

const client = new ReceiptVouchersClient(undefined, apiFetchFn);

export function useEligibleVouchers(formType: 'Form47' | 'Form48') {
  const targetMethod = formType === 'Form47' ? PaymentMethod.Cash : PaymentMethod.Check;

  const { data: allApproved = [], isLoading } = useQuery({
    queryKey: ['receipt-vouchers', 'eligible', formType],
    queryFn: () =>
      client.receiptVouchersAll(undefined, undefined, ReceiptVoucherStatus.Approved),
  });

  // Payment method is not a server-side filter; apply it locally together with
  // the unassigned-voucher rule (FR-001).
  const eligible = useMemo(
    () => allApproved.filter((v) => v.paymentMethod === targetMethod && !v.depositSlipId),
    [allApproved, targetMethod],
  );

  return { eligible, isLoading };
}
