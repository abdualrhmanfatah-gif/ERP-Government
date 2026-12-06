import { formatCurrency } from '@/shared/utils/formatters';
import { TypeOperationsListPage } from '../../../operations/components/TypeOperationsListPage';
import type { DisposalListResponse } from '../../../operations/shared/types';

export function DisposalsListPage() {
  return (
    <TypeOperationsListPage<DisposalListResponse>
      type="Disposal"
      emptyMessage="لا توجد عمليات استبعاد بعد"
      columns={[
        {
          id: 'decisionReference',
          accessorKey: 'decisionReference',
          header: 'مرجع القرار',
        },
        {
          id: 'totalGainOrLoss',
          accessorKey: 'totalGainOrLoss',
          header: 'الربح/الخسارة',
          width: 150,
          align: 'left',
          cell: (row) => formatCurrency(row.totalGainOrLoss),
        },
        {
          id: 'reason',
          accessorKey: 'reason',
          header: 'السبب',
          cell: (row) => row.reason ?? '—',
        },
      ]}
    />
  );
}
