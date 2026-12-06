import { useState } from 'react';
import { FilterSelect } from '@/components/ui';
import { formatDate, formatDateTime } from '@/shared/utils/formatters';
import { TypeOperationsListPage } from '../../operations/components/TypeOperationsListPage';
import { labelFor, optionsFor, receiptSourceLabels } from '../../operations/shared/enums';
import type { AssetReceiptListResponse } from '../../operations/shared/types';

const sourceOptions = optionsFor(receiptSourceLabels);

export function ReceiptsListPage() {
  const [sourceType, setSourceType] = useState('');
  const params = sourceType ? { sourceType } : undefined;

  return (
    <TypeOperationsListPage<AssetReceiptListResponse>
      type="Receipt"
      hasExtraFilters={!!sourceType}
      onClearExtraFilters={() => setSourceType('')}
      emptyMessage="لا توجد إيصالات استلام بعد"
      filters={params}
      extraFilters={
        <FilterSelect
          label="المصدر"
          value={sourceType}
          onChange={setSourceType}
          options={sourceOptions}
          placeholder="كل المصادر"
        />
      }
      columns={[
        {
          id: 'sourceType',
          accessorKey: 'sourceType',
          header: 'المصدر',
          cell: (row) => labelFor(receiptSourceLabels, row.sourceType),
        },
        {
          id: 'locationName',
          accessorKey: 'locationName',
          header: 'الموقع',
          cell: (row) => row.locationName ?? '—',
        },
        {
          id: 'receivedByEmployeeName',
          accessorKey: 'receivedByEmployeeName',
          header: 'المستلم',
          cell: (row) => row.receivedByEmployeeName ?? '—',
        },
        {
          id: 'acceptedLineCount',
          accessorKey: 'acceptedLineCount',
          header: 'مقبول / مرفوض',
          width: 130,
          align: 'center',
          cell: (row) => `${row.acceptedLineCount} / ${row.rejectedLineCount}`,
        },
        {
          id: 'receivedAt',
          header: 'تاريخ الاستلام',
          width: 160,
          cell: (row) => (row.receivedAt ? formatDateTime(row.receivedAt) : formatDate(row.operationDate)),
        },
      ]}
    />
  );
}
