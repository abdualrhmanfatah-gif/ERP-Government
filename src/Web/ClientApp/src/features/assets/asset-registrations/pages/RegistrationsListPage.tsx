import { useState } from 'react';
import { FilterSelect } from '@/components/ui';
import { formatCurrency } from '@/shared/utils/formatters';
import { TypeOperationsListPage } from '../../operations/components/TypeOperationsListPage';
import {
  accountingModeLabels,
  labelFor,
  optionsFor,
  registrationSourceLabels,
} from '../../operations/shared/enums';
import type { AssetRegistrationListResponse } from '../../operations/shared/types';

export function RegistrationsListPage() {
  const [sourceType, setSourceType] = useState('');
  const [accountingMode, setAccountingMode] = useState('');
  const filters = {
    ...(sourceType ? { sourceType } : {}),
    ...(accountingMode ? { accountingMode } : {}),
  };

  return (
    <TypeOperationsListPage<AssetRegistrationListResponse>
      type="Registration"
      hasExtraFilters={!!sourceType || !!accountingMode}
      onClearExtraFilters={() => {
        setSourceType('');
        setAccountingMode('');
      }}
      emptyMessage="لا توجد عمليات تسجيل أصول بعد"
      filters={Object.keys(filters).length > 0 ? filters : undefined}
      extraFilters={
        <>
          <FilterSelect
            label="المصدر"
            value={sourceType}
            onChange={setSourceType}
            options={optionsFor(registrationSourceLabels)}
            placeholder="كل المصادر"
          />
          <FilterSelect
            label="طريقة المحاسبة"
            value={accountingMode}
            onChange={setAccountingMode}
            options={optionsFor(accountingModeLabels)}
            placeholder="كل الطرق"
          />
        </>
      }
      columns={[
        {
          id: 'sourceType',
          accessorKey: 'sourceType',
          header: 'المصدر',
          cell: (row) => labelFor(registrationSourceLabels, row.sourceType),
        },
        {
          id: 'accountingMode',
          accessorKey: 'accountingMode',
          header: 'طريقة المحاسبة',
          cell: (row) => labelFor(accountingModeLabels, row.accountingMode),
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
