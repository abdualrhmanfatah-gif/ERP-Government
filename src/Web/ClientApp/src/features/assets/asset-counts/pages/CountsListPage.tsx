import { formatDate, formatDateTime } from '@/shared/utils/formatters';
import { TypeOperationsListPage } from '../../operations/components/TypeOperationsListPage';
import { countTypeLabels, labelFor } from '../../operations/shared/enums';
import type { CountListResponse } from '../../operations/shared/types';

export function CountsListPage() {
  return (
    <TypeOperationsListPage<CountListResponse>
      type="Count"
      emptyMessage="لا توجد عمليات جرد بعد"
      columns={[
        {
          id: 'countType',
          accessorKey: 'countType',
          header: 'نوع الجرد',
          cell: (row) => labelFor(countTypeLabels, row.countType),
        },
        {
          id: 'resolvedScopeLabel',
          accessorKey: 'resolvedScopeLabel',
          header: 'نطاق الجرد',
        },
        {
          id: 'foundCount',
          header: 'موجود / غير موجود',
          width: 160,
          align: 'center',
          cell: (row) => `${row.foundCount} / ${row.notFoundCount}`,
        },
        {
          id: 'reviewedAt',
          accessorKey: 'reviewedAt',
          header: 'المراجعة',
          width: 160,
          cell: (row) => (row.reviewedAt ? formatDateTime(row.reviewedAt) : 'لم تتم المراجعة'),
        },
        {
          id: 'completedAt',
          accessorKey: 'completedAt',
          header: 'الإكمال',
          width: 150,
          cell: (row) => (row.completedAt ? formatDate(row.completedAt) : '—'),
        },
      ]}
    />
  );
}
