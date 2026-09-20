import { useMemo, useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { Page, Button, FilterBar, FilterSearch, FilterSelect, StatusBadge } from '@/components/ui';
import { DataGrid, type DataGridColumn } from '@/components/ui/DataGrid';
import { Eye, Plus } from 'lucide-react';
import { grnStatusLabels, grnStatusVariant } from '../shared/types';
import type { GRN } from '../shared/types';
import { useGRNsList } from '../hooks/useGRNs';
import { usePermission } from '@/shared/hooks/usePermission';
import { PROCUREMENT_PERMISSIONS } from '@/shared/constants/permissions';
import { getQueryErrorMessage } from '@/shared/api/query-error';

const statusOptions = Object.entries(grnStatusLabels).map(([value, label]) => ({ value, label }));

export default function GRNsListPage() {
  const navigate = useNavigate();
  const { hasPermission: canCreate } = usePermission(PROCUREMENT_PERMISSIONS.GoodsReceipts.Create);
  const [search, setSearch] = useState('');
  const [statusFilter, setStatusFilter] = useState<string>('');
  const [page, setPage] = useState(1);

  const { data: response, isLoading, isFetching, error, refetch } = useGRNsList({
    search: search || undefined,
    status: statusFilter || undefined,
    page,
    pageSize: 20,
  });

  const items = response?.items ?? [];
  const pageSize = response?.pageSize ?? 20;
  const hasFilters = !!search || !!statusFilter;
  const isInitialLoading = isLoading && !response;

  const columns: DataGridColumn<GRN>[] = useMemo(() => [
    {
      key: 'grnNumber',
      header: 'رقم إشعار الاستلام',
      width: 150,
      cell: (row) => <span dir="ltr" className="tabular-nums">{row.grnNumber}</span>,
    },
    { key: 'purchaseOrderNumber', header: 'رقم أمر الشراء', width: 130 },
    { key: 'supplierName', header: 'المورد', width: 150 },
    { key: 'warehouseName', header: 'المستودع', width: 120 },
    {
      key: 'status',
      header: 'الحالة',
      width: 120,
      cell: (row) => (
        <StatusBadge variant={grnStatusVariant[row.status]}>
          {grnStatusLabels[row.status]}
        </StatusBadge>
      ),
    },
    {
      key: 'created',
      header: 'تاريخ الإنشاء',
      width: 120,
      cell: (row) => new Date(row.created).toLocaleDateString('ar-YE'),
    },
    {
      key: 'actions',
      header: 'إجراءات',
      width: 80,
      cell: (row) => (
        <Button
          size="sm"
          variant="ghost"
          aria-label="عرض إشعار الاستلام"
          onClick={() => navigate(`/procurement/goods-receipt-notes/${row.id}`)}
        >
          <Eye className="h-4 w-4" />
        </Button>
      ),
    },
  ], [navigate]);

  function handleClearFilters() {
    setSearch('');
    setStatusFilter('');
    setPage(1);
  }

  return (
    <Page
      title="إشعارات الاستلام"
      description="عرض ومتابعة إشعارات استلام الأصناف"
      maxWidth="full"
      loading={isInitialLoading}
      actions={canCreate ? (
        <Button
          variant="primary"
          size="sm"
          icon={<Plus size={16} />}
          onClick={() => navigate('/procurement/goods-receipt-notes/create')}
        >
          إشعار استلام جديد
        </Button>
      ) : undefined}
      toolbar={
        <FilterBar onClear={handleClearFilters} hasFilters={hasFilters}>
          <FilterSearch
            value={search}
            onChange={(v) => { setSearch(v); setPage(1); }}
            placeholder="بحث برقم الإشعار..."
            className="flex-1 min-w-48"
          />
          <FilterSelect
            label="الحالة"
            value={statusFilter}
            onChange={(v) => { setStatusFilter(v); setPage(1); }}
            options={statusOptions}
          />
        </FilterBar>
      }
    >
      <DataGrid<GRN>
        data={items}
        rowKey={(row) => row.id}
        onRowClick={(row) => navigate(`/procurement/goods-receipt-notes/${row.id}`)}
        loading={isFetching && !isInitialLoading}
        error={error ? getQueryErrorMessage(error) : undefined}
        onRetry={() => refetch()}
        emptyMessage={hasFilters ? 'لا توجد نتائج مطابقة لمعايير البحث' : 'لا توجد إشعارات استلام'}
        pagination={{ pageIndex: page - 1, pageSize }}
        totalItems={response?.totalCount ?? 0}
        onPageChange={(pageIndex) => setPage(pageIndex + 1)}
        columns={columns}
      />
    </Page>
  );
}
