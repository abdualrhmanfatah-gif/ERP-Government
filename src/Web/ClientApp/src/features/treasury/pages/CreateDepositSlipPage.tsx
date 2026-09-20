import { useNavigate } from 'react-router-dom';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { Page } from '@/components/ui';
import { notify } from '@/features/notifications/notify';
import {
  CreateDepositSlip47Command,
  CreateDepositSlip48Command,
  DepositSlipsClient,
} from '../../../web-api-client';
import { DepositSlipForm } from '../components/DepositSlipForm';
import { apiFetchFn } from '@/shared/api/http';

const client = new DepositSlipsClient(undefined, apiFetchFn);

type DepositSlipFormType = 'Form47' | 'Form48';

function parseDateOnlyLocal(value: string): Date {
  const [year, month, day] = value.slice(0, 10).split('-').map(Number);
  return new Date(year, month - 1, day);
}

export default function CreateDepositSlipPage() {
  const navigate = useNavigate();
  const queryClient = useQueryClient();

  const createMutation = useMutation({
    mutationFn: async (data: { slipDate: string; formType: DepositSlipFormType; voucherIds: number[] }) => {
      const slipDate = parseDateOnlyLocal(data.slipDate);
      const result = data.formType === 'Form47'
        ? await client.slip47(new CreateDepositSlip47Command({
            slipDate,
            receiptVoucherIds: data.voucherIds,
          }))
        : await client.slip48(new CreateDepositSlip48Command({
            slipDate,
            checkIds: data.voucherIds,
          }));

      if (!result.succeeded || !result.value?.id) {
        throw new Error(result.message ?? result.errors?.join('\n') ?? 'فشل إنشاء بطاقة الإيداع');
      }
      return result.value.id;
    },
    onSuccess: (id) => {
      queryClient.invalidateQueries({ queryKey: ['deposit-slips'] });
      notify({ type: 'success', title: 'تم إنشاء بطاقة الإيداع' });
      navigate(`/treasury/deposit-slips/${id}`);
    },
    onError: () => notify({ type: 'error', title: 'فشل إنشاء بطاقة الإيداع' }),
  });

  return (
    <Page title="إنشاء بطاقة إيداع">
      <DepositSlipForm
        onSubmit={(data) => createMutation.mutate(data)}
        onCancel={() => navigate('/treasury/deposit-slips')}
        isPending={createMutation.isPending}
      />
    </Page>
  );
}
