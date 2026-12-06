import { formatCurrency } from '@/shared/utils/formatters';
import { TypeOperationsListPage } from '../../../operations/components/TypeOperationsListPage';
import { labelFor, measurementBasisLabels } from '../../../operations/shared/enums';
import type { RevaluationListResponse } from '../../../operations/shared/types';

export function RevaluationsListPage() {
  return (
    <TypeOperationsListPage<RevaluationListResponse>
      type="Revaluation"
      emptyMessage="لا توجد عمليات إعادة تقييم بعد"
      columns={[
        {
          id: 'groupName',
          accessorKey: 'groupName',
          header: 'مجموعة الأصول',
          cell: (row) => `${row.groupCode} — ${row.groupName}`,
        },
        {
          id: 'measurementBasis',
          accessorKey: 'measurementBasis',
          header: 'أساس القياس',
          cell: (row) => labelFor(measurementBasisLabels, row.measurementBasis),
        },
        {
          id: 'appraiserName',
          accessorKey: 'appraiserName',
          header: 'المُقيّم',
        },
        {
          id: 'reportNumber',
          accessorKey: 'reportNumber',
          header: 'رقم التقرير',
        },
        {
          id: 'totalRevaluationAmount',
          accessorKey: 'totalRevaluationAmount',
          header: 'مبلغ إعادة التقييم',
          width: 170,
          align: 'left',
          cell: (row) => formatCurrency(row.totalRevaluationAmount),
        },
      ]}
    />
  );
}
