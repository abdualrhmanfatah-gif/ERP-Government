import { formatCurrency, formatDate } from '@/shared/utils/formatters';
import { TypeOperationsListPage } from '../../../operations/components/TypeOperationsListPage';
import type { CostAdditionListResponse } from '../../../operations/shared/types';

export function CostAdditionsListPage() {
  return (
    <TypeOperationsListPage<CostAdditionListResponse>
      type="CostAddition"
      emptyMessage="لا توجد عمليات إضافة تكلفة بعد"
      columns={[
        {
          id: 'asset',
          accessorKey: 'assetCode',
          header: 'الأصل',
          cell: (row) => (
            <span className="flex flex-col gap-0.5">
              <span dir="ltr" className="tabular-nums font-mono text-body-sm">
                {row.assetCode}
              </span>
              <span className="text-body-sm text-[var(--color-on-surface-variant)]">
                {row.assetName}
              </span>
            </span>
          ),
        },
        {
          id: 'amount',
          accessorKey: 'amount',
          header: 'مبلغ الإضافة',
          width: 170,
          align: 'left',
          cell: (row) => (
            <span className="flex flex-col gap-0.5">
              <span>{formatCurrency(row.amount)}</span>
              <span className="text-body-sm text-[var(--color-on-surface-variant)]">
                {row.currencyName}
              </span>
            </span>
          ),
        },
        {
          id: 'amountBase',
          accessorKey: 'amountBase',
          header: 'المبلغ بالعملة الأساسية',
          width: 170,
          align: 'left',
          cell: (row) => (row.amountBase != null ? formatCurrency(row.amountBase) : '—'),
        },
        {
          id: 'counterAccountName',
          accessorKey: 'counterAccountName',
          header: 'الحساب المقابل',
          cell: (row) => row.counterAccountName || '—',
        },
        {
          id: 'documentNumber',
          accessorKey: 'documentNumber',
          header: 'رقم المستند',
          width: 150,
          cell: (row) =>
            row.documentNumber ? (
              <span dir="ltr" className="tabular-nums">
                {row.documentNumber}
              </span>
            ) : (
              '—'
            ),
        },
        {
          id: 'documentDate',
          accessorKey: 'documentDate',
          header: 'تاريخ المستند',
          width: 130,
          cell: (row) => (row.documentDate ? formatDate(row.documentDate) : '—'),
        },
      ]}
    />
  );
}
