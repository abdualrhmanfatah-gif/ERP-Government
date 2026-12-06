import { formatCurrency, formatDate } from '@/shared/utils/formatters';
import { TypeOperationsListPage } from '../../operations/components/TypeOperationsListPage';
import type { DepreciationRunListResponse } from '../../operations/shared/types';

export function DepreciationListPage() {
  return (
    <TypeOperationsListPage<DepreciationRunListResponse>
      type="Depreciation"
      createPath="/assets/depreciation/run"
      emptyMessage="لا توجد عمليات إهلاك بعد"
      columns={[
        {
          id: 'periodFrom',
          accessorKey: 'periodFrom',
          header: 'من فترة',
          width: 120,
          cell: (row) => formatDate(row.periodFrom),
        },
        {
          id: 'periodTo',
          accessorKey: 'periodTo',
          header: 'إلى فترة',
          width: 120,
          cell: (row) => formatDate(row.periodTo),
        },
        {
          id: 'processedAssetCount',
          accessorKey: 'processedAssetCount',
          header: 'عدد الأصول المعالجة',
          width: 160,
          align: 'center',
        },
        {
          id: 'totalAmount',
          accessorKey: 'totalAmount',
          header: 'إجمالي الإهلاك',
          width: 160,
          align: 'left',
          cell: (row) => formatCurrency(row.totalAmount),
        },
      ]}
    />
  );
}
