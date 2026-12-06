import { useMemo, useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { Eye } from 'lucide-react';
import {
  Button,
  DataGrid,
  FilterBar,
  FilterDate,
  FilterSearch,
  FilterSelect,
  Page,
  Select,
} from '@/components/ui';
import { usePermission } from '@/shared/hooks/usePermission';
import { getQueryErrorMessage } from '@/shared/api/query-error';
import { formatDate } from '@/shared/utils/formatters';
import { getOperationTypeLabel, operationTypeLabels, documentStatusLabels } from '../../shared/status';
import { operationTypeList } from '../shared/config';
import type { AssetOperationListResponse, OperationType } from '../shared/types';
import { useOperationsList } from '../hooks/useOperations';
import { useAssetGroupsList } from '../../asset-groups/hooks/useAssetGroups';
import { useAssetsList } from '../../assets/hooks/useAssets';
import { DocumentStatusBadge } from '../components/OperationStatusBadges';

const typeOptions = (Object.keys(operationTypeLabels) as OperationType[]).map((value) => ({
  value,
  label: operationTypeLabels[value],
}));

const statusOptions = Object.entries(documentStatusLabels).map(([value, label]) => ({
  value,
  label,
}));

export function OperationsListPage() {
  const navigate = useNavigate();
  const [search, setSearch] = useState('');
  const [type, setType] = useState('');
  const [status, setStatus] = useState('');
  const [fromDate, setFromDate] = useState('');
  const [toDate, setToDate] = useState('');
  const [assetId, setAssetId] = useState('');
  const [assetGroupId, setAssetGroupId] = useState('');
  const [organizationalUnitId, setOrganizationalUnitId] = useState('');
  const [createdById, setCreatedById] = useState('');
  const [approvedById, setApprovedById] = useState('');
  const [page, setPage] = useState(1);

  const { data: groups } = useAssetGroupsList({ isActive: true });
  const { data: assets } = useAssetsList({ pageSize: 200 });

  const { data, isLoading, isFetching, error, refetch } = useOperationsList({
    search: search || undefined,
    type: (type as OperationType) || undefined,
    status: status || undefined,
    fromDate: fromDate || undefined,
    toDate: toDate || undefined,
    assetId: assetId ? Number(assetId) : undefined,
    assetGroupId: assetGroupId ? Number(assetGroupId) : undefined,
    organizationalUnitId: organizationalUnitId ? Number(organizationalUnitId) : undefined,
    createdById: createdById ? Number(createdById) : undefined,
    approvedById: approvedById ? Number(approvedById) : undefined,
    page,
  });

  const rows = useMemo(() => data?.items ?? [], [data]);
  const hasFilters = Boolean(
    search || type || status || fromDate || toDate || assetId || assetGroupId
      || organizationalUnitId || createdById || approvedById,
  );

  const clearFilters = () => {
    setSearch('');
    setType('');
    setStatus('');
    setFromDate('');
    setToDate('');
    setAssetId('');
    setAssetGroupId('');
    setOrganizationalUnitId('');
    setCreatedById('');
    setApprovedById('');
    setPage(1);
  };

  return (
    <Page
      title="عمليات الأصول"
      description="سجل موحد لكل عمليات الأصول، مفلتر تلقائياً حسب الأنواع المسموح بعرضها."
      maxWidth="full"
      loading={isLoading && !data}
      actions={<CreateOperationMenu />}
      toolbar={
        <FilterBar hasFilters={hasFilters} onClear={clearFilters} className="flex-col items-stretch md:flex-row md:flex-wrap">
          <FilterSearch
            value={search}
            onChange={(value) => { setSearch(value); setPage(1); }}
            placeholder="رقم العملية أو الملاحظات…"
            className="flex-1 min-w-48"
          />
          <FilterSelect label="نوع العملية" value={type} onChange={(value) => { setType(value); setPage(1); }} options={typeOptions} placeholder="كل الأنواع" />
          <FilterSelect label="الحالة" value={status} onChange={(value) => { setStatus(value); setPage(1); }} options={statusOptions} placeholder="كل الحالات" />
          <FilterDate label="من تاريخ" value={fromDate} onChange={(value) => { setFromDate(value); setPage(1); }} />
          <FilterDate label="إلى تاريخ" value={toDate} onChange={(value) => { setToDate(value); setPage(1); }} />
          <FilterSelect
            label="الأصل"
            value={assetId}
            onChange={(value) => { setAssetId(value); setPage(1); }}
            options={(assets?.items ?? []).map((asset) => ({
              value: String(asset.id),
              label: `${asset.code} — ${asset.name}`,
            }))}
            placeholder="كل الأصول"
            className="min-w-48"
          />
          <FilterSelect
            label="مجموعة الأصول"
            value={assetGroupId}
            onChange={(value) => { setAssetGroupId(value); setPage(1); }}
            options={(groups ?? []).map((group) => ({
              value: String(group.id),
              label: `${group.code} — ${group.name}`,
            }))}
            placeholder="كل المجموعات"
            className="min-w-40"
          />
          <FilterNumber label="الوحدة التنظيمية" value={organizationalUnitId} onChange={(value) => { setOrganizationalUnitId(value); setPage(1); }} placeholder="معرف الوحدة" />
          <FilterNumber label="المُعد" value={createdById} onChange={(value) => { setCreatedById(value); setPage(1); }} placeholder="معرف المُعد" />
          <FilterNumber label="المُعتمد" value={approvedById} onChange={(value) => { setApprovedById(value); setPage(1); }} placeholder="معرف المُعتمد" />
        </FilterBar>
      }
    >
      <DataGrid<AssetOperationListResponse>
        data={rows}
        rowKey={(row) => row.assetOperationId}
        onRowClick={(row) => navigate(`/assets/operations/${row.assetOperationId}`)}
        loading={isFetching && !isLoading}
        error={error ? getQueryErrorMessage(error) : undefined}
        onRetry={() => refetch()}
        emptyMessage={hasFilters ? 'لا توجد نتائج مطابقة لمعايير البحث' : 'لا توجد عمليات أصول بعد'}
        pagination={{ pageIndex: page - 1, pageSize: data?.pageSize ?? 20 }}
        totalItems={data?.totalCount ?? 0}
        onPageChange={(pageIndex) => setPage(pageIndex + 1)}
        columns={[
          { id: 'operationNumber', accessorKey: 'operationNumber', header: 'رقم العملية', width: 130, cell: (row) => <span dir="ltr" className="tabular-nums font-mono">{row.operationNumber}</span> },
          { id: 'operationType', accessorKey: 'operationType', header: 'نوع العملية', cell: (row) => getOperationTypeLabel(row.operationType) },
          { id: 'status', accessorKey: 'status', header: 'الحالة', width: 120, cell: (row) => <DocumentStatusBadge status={row.status} /> },
          { id: 'operationDate', accessorKey: 'operationDate', header: 'تاريخ العملية', width: 120, cell: (row) => formatDate(row.operationDate) },
          { id: 'createdByName', accessorKey: 'createdByName', header: 'المُعد', cell: (row) => row.createdByName ?? '—' },
          { id: 'approvedByName', accessorKey: 'approvedByName', header: 'المُعتمد', cell: (row) => row.approvedByName ?? '—' },
          { id: 'organizationalUnitName', accessorKey: 'organizationalUnitName', header: 'الوحدة التنظيمية', cell: (row) => row.organizationalUnitName ?? '—' },
          { id: 'lineCount', accessorKey: 'lineCount', header: 'عدد السطور', width: 100, align: 'center' },
          {
            id: 'actions',
            header: 'إجراء',
            width: 70,
            cell: (row) => (
              <Button
                variant="ghost"
                size="sm"
                icon={<Eye size={16} />}
                aria-label="عرض التفاصيل"
                onClick={(event) => {
                  event.stopPropagation();
                  navigate(`/assets/operations/${row.assetOperationId}`);
                }}
              />
            ),
          },
        ]}
      />
    </Page>
  );
}

function FilterNumber({
  label,
  value,
  onChange,
  placeholder,
}: {
  label: string;
  value: string;
  onChange: (value: string) => void;
  placeholder?: string;
}) {
  return (
    <label className="flex flex-col gap-1 text-label-sm text-[var(--color-on-surface-variant)]">
      <span>{label}</span>
      <input
        type="number"
        inputMode="numeric"
        value={value}
        placeholder={placeholder}
        onChange={(event) => onChange(event.target.value)}
        className="h-[var(--density-compact-control-height)] w-32 rounded-lg border border-[var(--color-input-border)] bg-[var(--color-surface-container-lowest)] px-3 text-sm text-[var(--color-on-surface)] focus:outline-2 focus:outline-[var(--color-focus-ring)] focus:outline-offset-2"
      />
    </label>
  );
}

/** Create entries only for types the caller can prepare. */
function CreateOperationMenu() {
  const navigate = useNavigate();
  const receipt = usePermission('AssetReceipts.Prepare');
  const registration = usePermission('AssetRegistrations.Prepare');
  const transfer = usePermission('AssetTransfers.Prepare');
  const disposal = usePermission('AssetDisposals.Prepare');
  const revaluation = usePermission('AssetRevaluations.Prepare');
  const impairment = usePermission('AssetImpairments.Prepare');
  const depreciation = usePermission('AssetDepreciation.Run');
  const count = usePermission('AssetCounts.Prepare');

  const allowed: Record<string, boolean> = {
    Receipt: receipt.hasPermission,
    Registration: registration.hasPermission,
    Transfer: transfer.hasPermission,
    Disposal: disposal.hasPermission,
    Revaluation: revaluation.hasPermission,
    Impairment: impairment.hasPermission,
    Depreciation: depreciation.hasPermission,
    Count: count.hasPermission,
  };

  const options = operationTypeList
    .filter((config) => allowed[config.type])
    .map((config) => ({ value: config.routeBase, label: config.createLabel }));

  if (options.length === 0) return null;

  return (
    <Select
      aria-label="إنشاء عملية"
      value=""
      onChange={(event) => {
        if (event.target.value) navigate(`${event.target.value}${event.target.value.endsWith('/depreciation') ? '/run' : '/create'}`);
      }}
      options={[{ value: '', label: 'إنشاء عملية…' }, ...options]}
    />
  );
}
