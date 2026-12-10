import { useState } from 'react';
import { FilterSelect } from '@/components/ui';
import { formatCurrency } from '@/shared/utils/formatters';
import { TypeOperationsListPage } from '../../operations/components/TypeOperationsListPage';
import {
  labelFor,
  optionsFor,
  registrationSourceLabels,
  registrationSourceSelectionLabels,
} from '../../operations/shared/enums';
import type { AssetRegistrationListResponse } from '../../operations/shared/types';

export function RegistrationsListPage() {
  const [sourceType, setSourceType] = useState('');
  const filters = {
    ...(sourceType ? { sourceType } : {}),
  };

  return (
    <TypeOperationsListPage<AssetRegistrationListResponse>
      type="Registration"
      hasExtraFilters={!!sourceType}
      onClearExtraFilters={() => {
        setSourceType('');
      }}
      emptyMessage="لا توجد عمليات تسجيل أصول بعد"
      filters={Object.keys(filters).length > 0 ? filters : undefined}
      extraFilters={
        <FilterSelect
          label="المصدر"
          value={sourceType}
          onChange={setSourceType}
          options={optionsFor(registrationSourceSelectionLabels)}
          placeholder="كل المصادر"
        />
      }
      columns={[
        {
          id: 'sourceType',
          accessorKey: 'sourceType',
          header: 'المصدر',
          cell: (row) => labelFor(registrationSourceLabels, row.sourceType),
        },
        {
          id: 'counterAccountName',
          accessorKey: 'counterAccountName',
          header: 'الحساب المقابل',
          cell: (row) => row.counterAccountName ?? '—',
        },
        {
          id: 'totalRecognizedCost',
          accessorKey: 'totalRecognizedCost',
          header: 'التكلفة المعترف بها',
          width: 160,
          align: 'left',
          cell: (row) => formatCurrency(row.totalRecognizedCost),
        },
      ]}
    />
  );
}
