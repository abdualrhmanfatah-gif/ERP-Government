import { useState } from 'react';
import { Card, CardContent, CardHeader, CardTitle } from '@/components/ui/Card';
import { DataGrid } from '@/components/ui/DataGrid';
import { DatePicker } from '@/components/ui/DatePicker';
import { getQueryErrorMessage } from '@/shared/api/query-error';
import { formatCurrency, formatDate } from '@/shared/utils/formatters';
import {
  getOperationTypeLabel,
} from '../../shared/status';
import { useAssetHistory } from '../hooks/useOperations';
import type { AssetHistoryEntryResponse } from '../shared/types';
import { DocumentStatusBadge } from './OperationStatusBadges';

const today = () => new Date().toISOString().slice(0, 10);

interface AssetHistoryPanelProps {
  assetId: number;
  /** Current carrying value from the asset record, shown above the as-of history. */
  carryingValue?: number;
}

/**
 * سجل الحركات — every operation that touched the asset, including both sides of a
 * reversal, as of a chosen date. Read-only.
 */
export function AssetHistoryPanel({ assetId, carryingValue }: AssetHistoryPanelProps) {
  const [asOf, setAsOf] = useState(today());
  const { data, isLoading, error, refetch } = useAssetHistory(assetId, asOf);

  return (
    <div className="flex flex-col gap-4">
      <Card padding="md">
        <div className="flex flex-wrap items-end gap-4">
          <DatePicker
            label="كما في تاريخ"
            value={asOf}
            onChange={setAsOf}
            className="w-52"
          />
          <div className="text-body-sm text-[var(--color-on-surface-variant)]">
            القيمة الدفترية الحالية:{' '}
            <span className="tabular-nums text-[var(--color-on-surface)]">
              {carryingValue != null ? formatCurrency(carryingValue) : '—'}
            </span>
          </div>
        </div>
      </Card>

      <Card padding="none">
        <CardHeader>
          <CardTitle>سجل الحركات ({data?.length ?? 0})</CardTitle>
        </CardHeader>
        <CardContent className="p-0">
          <DataGrid<AssetHistoryEntryResponse>
            data={data ?? []}
            rowKey={(row) => row.assetOperationId}
            loading={isLoading}
            error={error ? getQueryErrorMessage(error) : undefined}
            onRetry={() => refetch()}
            emptyMessage="لا توجد حركات على هذا الأصل حتى هذا التاريخ"
            columns={[
              {
                id: 'operationNumber',
                accessorKey: 'operationNumber',
                header: 'رقم العملية',
                width: 150,
                cell: (row) => (
                  <span dir="ltr" className="tabular-nums">
                    {row.operationNumber}
                  </span>
                ),
              },
              {
                id: 'operationType',
                accessorKey: 'operationType',
                header: 'نوع العملية',
                cell: (row) => getOperationTypeLabel(row.operationType),
              },
              {
                id: 'operationDate',
                accessorKey: 'operationDate',
                header: 'التاريخ',
                width: 130,
                cell: (row) => formatDate(row.operationDate),
              },
              {
                id: 'status',
                accessorKey: 'status',
                header: 'الحالة',
                width: 140,
                cell: (row) => <DocumentStatusBadge status={row.status} />,
              },
              {
                id: 'reversal',
                header: 'العكس',
                width: 170,
                cell: (row) =>
                  row.isReversal ? (
                    <span className="text-body-sm">
                      عكس للعملية #{row.reversalOfOperationId ?? '—'}
                    </span>
                  ) : (
                    <span className="text-body-sm text-[var(--color-on-surface-variant)]">
                      أصلية
                    </span>
                  ),
              },
              {
                id: 'reason',
                accessorKey: 'reason',
                header: 'السبب',
                cell: (row) => row.reason ?? '—',
              },
            ]}
          />
        </CardContent>
      </Card>
    </div>
  );
}
