import { formatCurrency } from '@/shared/utils/formatters';
import { TypeOperationsListPage } from '../../../operations/components/TypeOperationsListPage';
import {
  assessmentBasisLabels,
  impairmentActionLabels,
  labelFor,
} from '../../../operations/shared/enums';
import type { ImpairmentListResponse } from '../../../operations/shared/types';

export function ImpairmentsListPage() {
  return (
    <TypeOperationsListPage<ImpairmentListResponse>
      type="Impairment"
      emptyMessage="لا توجد عمليات هبوط قيمة بعد"
      columns={[
        {
          id: 'impairmentAction',
          accessorKey: 'impairmentAction',
          header: 'الإجراء',
          cell: (row) => labelFor(impairmentActionLabels, row.impairmentAction),
        },
        {
          id: 'assessmentBasis',
          accessorKey: 'assessmentBasis',
          header: 'أساس التقييم',
          cell: (row) => labelFor(assessmentBasisLabels, row.assessmentBasis),
        },
        {
          id: 'assessorName',
          accessorKey: 'assessorName',
          header: 'المُقيّم',
        },
        {
          id: 'reportNumber',
          accessorKey: 'reportNumber',
          header: 'رقم التقرير',
        },
        {
          id: 'totalAmount',
          accessorKey: 'totalAmount',
          header: 'إجمالي المبلغ',
          width: 160,
          align: 'left',
          cell: (row) => formatCurrency(row.totalAmount),
        },
      ]}
    />
  );
}
