import { useState, type ReactNode } from 'react';
import { useNavigate } from 'react-router-dom';
import { Plus } from 'lucide-react';
import {
  Button,
  DataGrid,
  FilterBar,
  FilterDate,
  FilterSearch,
  FilterSelect,
  Page,
} from '@/components/ui';
import type { DataGridColumn } from '@/components/ui/DataGrid';
import { usePermission } from '@/shared/hooks/usePermission';
import { getQueryErrorMessage } from '@/shared/api/query-error';
import { formatDate, formatDateTime } from '@/shared/utils/formatters';
import {
  documentStatusLabels,
  type OperationType,
} from '../../shared/status';
import { configFor } from '../shared/config';
import { useTypeList } from '../hooks/useTypeOperations';
import { DocumentStatusBadge } from './OperationStatusBadges';

const statusOptions = Object.entries(documentStatusLabels).map(([value, label]) => ({
  value,
  label,
}));

interface TypeOperationsListPageProps<T> {
  type: OperationType;
  columns: DataGridColumn<T>[];
  filters?: Record<string, unknown>;
  extraFilters?: ReactNode;
  hasExtraFilters?: boolean;
  onClearExtraFilters?: () => void;
  emptyMessage: string;
  createPath?: string;
}

/**
 * Shared list recipe for a single operation family (ui.md §3.5). Columns beyond the
 * common document columns are supplied per type; filters merge with search/status/date.
 */
export function TypeOperationsListPage<T extends { assetOperationId: number }>({
  type,
  columns,
  filters,
  extraFilters,
  hasExtraFilters,
  onClearExtraFilters,
  emptyMessage,
  createPath,
}: TypeOperationsListPageProps<T>) {
  const navigate = useNavigate();
  const config = configFor(type);
  const prepare = usePermission(config.preparePermission);
  const [search, setSearch] = useState('');
  const [status, setStatus] = useState('');
  const [fromDate, setFromDate] = useState('');
  const [toDate, setToDate] = useState('');
  const [page, setPage] = useState(1);

  const params = {
    search: search || undefined,
    status: status || undefined,
    fromDate: fromDate || undefined,
    toDate: toDate || undefined,
    page,
    ...filters,
  };

  const { data, isLoading, isFetching, error, refetch } = useTypeList<T>(type, params);
  const rows = data?.items ?? [];
  const hasFilters = Boolean(search || status || fromDate || toDate || hasExtraFilters);

  const reset = () => {
    setSearch('');
    setStatus('');
    setFromDate('');
    setToDate('');
    setPage(1);
    onClearExtraFilters?.();
  };

  return (
    <Page
      title={config.listTitle}
      description={`مستندات ${config.listTitle} وحالتها الحالية.`}
      maxWidth="full"
      loading={isLoading && !data}
      actions={
        prepare.hasPermission ? (
          <Button
            variant="primary"
            size="sm"
            icon={<Plus size={16} />}
            onClick={() => navigate(createPath ?? `${config.routeBase}/create`)}
          >
            إنشاء
          </Button>
        ) : null
      }
      toolbar={
        <FilterBar hasFilters={hasFilters} onClear={reset} className="flex-col items-stretch md:flex-row md:flex-wrap">
          <FilterSearch
            value={search}
            onChange={(value) => { setSearch(value); setPage(1); }}
            placeholder="رقم العملية أو الملاحظات…"
            className="flex-1 min-w-48"
          />
          <FilterSelect
            label="الحالة"
            value={status}
            onChange={(value) => { setStatus(value); setPage(1); }}
            options={statusOptions}
            placeholder="كل الحالات"
          />
          <FilterDate label="من تاريخ" value={fromDate} onChange={(value) => { setFromDate(value); setPage(1); }} />
          <FilterDate label="إلى تاريخ" value={toDate} onChange={(value) => { setToDate(value); setPage(1); }} />
          {extraFilters}
        </FilterBar>
      }
    >
      <DataGrid<T>
        data={rows}
        rowKey={(row) => row.assetOperationId}
        onRowClick={(row) => navigate(`${config.routeBase}/${row.assetOperationId}`)}
        loading={isFetching && !isLoading}
        error={error ? getQueryErrorMessage(error) : undefined}
        onRetry={() => refetch()}
        emptyMessage={hasFilters ? 'لا توجد نتائج مطابقة لمعايير البحث' : emptyMessage}
        pagination={{ pageIndex: page - 1, pageSize: data?.pageSize ?? 20 }}
        totalItems={data?.totalCount ?? 0}
        onPageChange={(pageIndex) => setPage(pageIndex + 1)}
        columns={[
          {
            id: 'operationNumber',
            accessorKey: 'operationNumber',
            header: 'رقم العملية',
            width: 130,
            cell: (row) => (
              <span dir="ltr" className="tabular-nums font-mono">
                {(row as { operationNumber: string }).operationNumber}
              </span>
            ),
          },
          ...columns,
          {
            id: 'status',
            accessorKey: 'status',
            header: 'الحالة',
            width: 120,
            cell: (row) => <DocumentStatusBadge status={(row as { status: string }).status} />,
          },
          {
            id: 'operationDate',
            accessorKey: 'operationDate',
            header: 'تاريخ العملية',
            width: 120,
            cell: (row) => formatDate((row as { operationDate: string }).operationDate),
          },
          {
            id: 'lineCount',
            accessorKey: 'lineCount',
            header: 'عدد السطور',
            width: 100,
            align: 'center',
            cell: (row) => String((row as { lineCount?: number }).lineCount ?? '—'),
          },
          {
            id: 'lastModified',
            header: 'آخر تعديل',
            width: 160,
            cell: (row) => {
              const value = (row as { lastModified?: string }).lastModified;
              return value ? formatDateTime(value) : '—';
            },
          },
        ]}
      />
    </Page>
  );
}
