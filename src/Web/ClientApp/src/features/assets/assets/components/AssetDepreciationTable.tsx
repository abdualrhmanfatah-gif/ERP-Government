import { DataGrid, MoneyDisplay } from '@/components/ui';
import { getQueryErrorMessage } from '@/shared/api/query-error';
import { formatDate } from '@/shared/utils/formatters';
import { useDepreciationSchedule } from '../../asset-depreciation/hooks/useDepreciation';
import type { DepreciationSchedulePeriod } from '@/web-api-client';

export function AssetDepreciationTable({ assetId }: { assetId: number }) {
  const { data, isLoading, error, refetch } = useDepreciationSchedule(assetId);

  return (
    <DataGrid<DepreciationSchedulePeriod>
      data={data?.periods ?? []}
      rowKey={(row) => String(row.periodFrom)}
      loading={isLoading}
      error={error ? getQueryErrorMessage(error) : undefined}
      onRetry={() => refetch()}
      emptyMessage="لا توجد فترات إهلاك متوقعة"
      columns={[
        { id: 'periodFrom', accessorKey: 'periodFrom', header: 'بداية الفترة', width: 120, cell: (row) => formatDate(row.periodFrom) },
        { id: 'periodTo', accessorKey: 'periodTo', header: 'نهاية الفترة', width: 120, cell: (row) => formatDate(row.periodTo) },
        {
          id: 'amount',
          accessorKey: 'amount',
          header: 'الإهلاك المتوقع',
          align: 'right',
          cell: (row) => row.amount == null ? '—' : <MoneyDisplay value={row.amount} />,
        },
      ]}
    />
  );
}
