import { useMemo, useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { Page, Button, FilterBar, FilterSearch, FilterSelect, StatusBadge } from '@/components/ui';
import { DataGrid, type DataGridColumn } from '@/components/ui/DataGrid';
import { Plus, Eye } from 'lucide-react';
import { quotationStatusLabels, type Quotation } from '../shared/types';
import { useQuotationsList } from '../hooks/useQuotations';
import { useSuppliers } from '../../shared/catalog-hooks';
import { getQuotationStatusBadge } from '../shared/status';
import { getQueryErrorMessage } from '@/shared/api/query-error';

const statusOptions = Object.entries(quotationStatusLabels).map(([value, label]) => ({ value, label }));

export default function QuotationsListPage() {
  const navigate = useNavigate();
  const [search, setSearch] = useState('');
  const [statusFilter, setStatusFilter] = useState<string>('');
  const [page, setPage] = useState(1);

  const { data: response, isLoading, isFetching, error, refetch } = useQuotationsList({
    search: search || undefined,
    status: statusFilter || undefined,
    page,
  });
  const { data: suppliers = [] } = useSuppliers();

  const items = response?.items ?? [];
  const pageSize = response?.pageSize ?? 20;
  const hasFilters = !!search || !!statusFilter;
  const isInitialLoading = isLoading && !response;

  const supplierNames = useMemo(
    () => new Map(suppliers.map((supplier) => [supplier.id, supplier.nameAr])),
    [suppliers]
  );

  const columns: DataGridColumn<Quotation>[] = useMemo(() => [
    {
      key: 'quotationNumber',
      header: 'رقم العرض',
      width: 150,
      cell: (row) => <span dir="ltr" className="tabular-nums">{row.quotationNumber}</span>,
    },
    {
      key: 'supplierPartyId',
      header: 'المورد',
      cell: (row) => supplierNames.get(row.supplierPartyId) ?? row.supplierPartyId,
    },
    {
      key: 'quotationDate',
      header: 'التاريخ',
      width: 120,
      cell: (row) => new Date(row.quotationDate).toLocaleDateString('ar-YE'),
    },
    {
      key: 'validUntil',
      header: 'صالح حتى',
      width: 120,
      cell: (row) => (row.validUntil ? new Date(row.validUntil).toLocaleDateString('ar-YE') : '—'),
    },
    {
      key: 'status',
      header: 'الحالة',
      width: 130,
      cell: (row) => {
        const badge = getQuotationStatusBadge(row.status);
        return <StatusBadge variant={badge.variant}>{badge.label}</StatusBadge>;
      },
    },
    {
      key: 'grandTotal',
      header: 'الإجمالي',
      width: 120,
      align: 'right',
      cell: (row) => (row.grandTotal != null ? <span className="tabular-nums">{row.grandTotal.toLocaleString('ar-YE')}</span> : '—'),
    },
    {
      key: 'actions',
      header: 'إجراءات',
      width: 80,
      cell: (row) => (
        <Button
          size="sm"
          variant="ghost"
          aria-label="عرض العرض"
          onClick={() => navigate(`/procurement/quotations/${row.id}`)}
        >
          <Eye className="h-4 w-4" />
        </Button>
      ),
    },
  ], [navigate, supplierNames]);

  function handleClearFilters() {
    setSearch('');
    setStatusFilter('');
    setPage(1);
  }

  return (
    <Page
      title="عروض الأسعار"
      description="عرض ومتابعة عروض أسعار الموردين"
      maxWidth="full"
      loading={isInitialLoading}
      actions={
        <Button
          variant="primary"
          size="sm"
          icon={<Plus size={16} />}
          onClick={() => navigate('/procurement/quotations/create')}
        >
          عرض جديد
        </Button>
      }
      toolbar={
        <FilterBar onClear={handleClearFilters} hasFilters={hasFilters}>
          <FilterSearch
            value={search}
            onChange={(v) => { setSearch(v); setPage(1); }}
            placeholder="بحث برقم العرض..."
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
      <DataGrid<Quotation>
        data={items}
        rowKey={(row) => row.id}
        onRowClick={(row) => navigate(`/procurement/quotations/${row.id}`)}
        loading={isFetching && !isInitialLoading}
        error={error ? getQueryErrorMessage(error) : undefined}
        onRetry={() => refetch()}
        emptyMessage={hasFilters ? 'لا توجد نتائج مطابقة لمعايير البحث' : 'لا توجد عروض أسعار'}
        pagination={{ pageIndex: page - 1, pageSize }}
        totalItems={response?.totalCount ?? 0}
        onPageChange={(pageIndex) => setPage(pageIndex + 1)}
        columns={columns}
      />
    </Page>
  );
}
