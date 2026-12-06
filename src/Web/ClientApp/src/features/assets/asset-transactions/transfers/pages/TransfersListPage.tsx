import { TypeOperationsListPage } from '../../../operations/components/TypeOperationsListPage';
import type { TransferListResponse } from '../../../operations/shared/types';

export function TransfersListPage() {
  return (
    <TypeOperationsListPage<TransferListResponse>
      type="Transfer"
      emptyMessage="لا توجد تحويلات أصول بعد"
      columns={[
        {
          id: 'reason',
          accessorKey: 'reason',
          header: 'السبب',
          cell: (row) => row.reason ?? '—',
        },
        {
          id: 'lineCount',
          accessorKey: 'lineCount',
          header: 'عدد السطور',
          width: 110,
          align: 'center',
        },
      ]}
    />
  );
}
