import { useMemo, useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { DataGrid, FilterBar, FilterDate, FilterSearch, FilterSelect, Page } from '@/components/ui';
import { getQueryErrorMessage } from '@/shared/api/query-error';
import { formatDate, formatDateTime } from '@/shared/utils/formatters';
import { documentStatusLabels, getOperationTypeLabel, operationTypeLabels } from '../../shared/status';
import type { OperationType, ReviewQueueItemResponse } from '../shared/types';
import { useReviewQueue } from '../hooks/useOperations';
import { DocumentStatusBadge } from '../components/OperationStatusBadges';

const typeOptions = (Object.keys(operationTypeLabels) as OperationType[]).map((value) => ({
  value,
  label: operationTypeLabels[value],
}));

export function ReviewQueuePage() {
  const navigate = useNavigate();
  const [type, setType] = useState('');
  const [status, setStatus] = useState('Submitted');
  const [fromDate, setFromDate] = useState('');
  const [toDate, setToDate] = useState('');
  const [createdById, setCreatedById] = useState('');
  const [organizationalUnitId, setOrganizationalUnitId] = useState('');
  const [page, setPage] = useState(1);

  const { data, isLoading, isFetching, error, refetch } = useReviewQueue({
    type: (type as OperationType) || undefined,
    status: status || undefined,
    fromDate: fromDate || undefined,
    toDate: toDate || undefined,
    createdById: createdById ? Number(createdById) : undefined,
    organizationalUnitId: organizationalUnitId ? Number(organizationalUnitId) : undefined,
    page,
  });

  const rows = useMemo(() => data?.items ?? [], [data]);
  const hasFilters = Boolean(type || status !== 'Submitted' || fromDate || toDate || createdById || organizationalUnitId);

  return (
    <Page
      title="قائمة المراجعة"
      description={`${data?.totalCount ?? 0} عملية بانتظار القرار — مرتبة من الأقدم تقديماً.`}
      maxWidth="full"
      loading={isLoading && !data}
      toolbar={
        <FilterBar
          hasFilters={hasFilters}
          onClear={() => {
            setType('');
            setStatus('Submitted');
            setFromDate('');
            setToDate('');
            setCreatedById('');
            setOrganizationalUnitId('');
            setPage(1);
          }}
        >
          <FilterSelect label="نوع العملية" value={type} onChange={(value) => { setType(value); setPage(1); }} options={typeOptions} placeholder="كل الأنواع" />
          <FilterSelect
            label="الحالة"
            value={status}
            onChange={(value) => { setStatus(value); setPage(1); }}
            options={Object.entries(documentStatusLabels).map(([value, label]) => ({ value, label }))}
            placeholder="الكل"
          />
          <FilterDate label="من تاريخ" value={fromDate} onChange={(value) => { setFromDate(value); setPage(1); }} />
          <FilterDate label="إلى تاريخ" value={toDate} onChange={(value) => { setToDate(value); setPage(1); }} />
          <FilterSearch
            value={createdById}
            onChange={(value) => { setCreatedById(value.replace(/\D/g, '')); setPage(1); }}
            placeholder="معرف المُعد"
            className="w-36"
          />
          <FilterSearch
            value={organizationalUnitId}
            onChange={(value) => { setOrganizationalUnitId(value.replace(/\D/g, '')); setPage(1); }}
            placeholder="معرف الوحدة التنظيمية"
            className="w-44"
          />
        </FilterBar>
      }
    >
      <DataGrid<ReviewQueueItemResponse>
        data={rows}
        rowKey={(row) => row.assetOperationId}
        onRowClick={(row) => navigate(`/assets/operations/${row.assetOperationId}`)}
        loading={isFetching && !isLoading}
        error={error ? getQueryErrorMessage(error) : undefined}
        onRetry={() => refetch()}
        emptyMessage={hasFilters ? 'لا توجد نتائج مطابقة لمعايير البحث' : 'لا توجد عمليات بانتظار المراجعة'}
        pagination={{ pageIndex: page - 1, pageSize: data?.pageSize ?? 20 }}
        totalItems={data?.totalCount ?? 0}
        onPageChange={(pageIndex) => setPage(pageIndex + 1)}
        columns={[
          { id: 'operationNumber', accessorKey: 'operationNumber', header: 'رقم العملية', width: 130, cell: (row) => <span dir="ltr" className="tabular-nums font-mono">{row.operationNumber}</span> },
          { id: 'operationType', accessorKey: 'operationType', header: 'نوع العملية', cell: (row) => getOperationTypeLabel(row.operationType) },
          { id: 'status', accessorKey: 'status', header: 'الحالة', width: 120, cell: (row) => <DocumentStatusBadge status={row.status} /> },
          { id: 'operationDate', accessorKey: 'operationDate', header: 'تاريخ العملية', width: 120, cell: (row) => formatDate(row.operationDate) },
          { id: 'createdByName', accessorKey: 'createdByName', header: 'المُعد', cell: (row) => row.createdByName ?? '—' },
          { id: 'submittedAt', accessorKey: 'submittedAt', header: 'تاريخ التقديم', width: 160, cell: (row) => (row.submittedAt ? formatDateTime(row.submittedAt) : '—') },
          { id: 'organizationalUnitName', accessorKey: 'organizationalUnitName', header: 'الوحدة التنظيمية', cell: (row) => row.organizationalUnitName ?? '—' },
          { id: 'lineCount', accessorKey: 'lineCount', header: 'عدد السطور', width: 100, align: 'center' },
        ]}
      />
    </Page>
  );
}
