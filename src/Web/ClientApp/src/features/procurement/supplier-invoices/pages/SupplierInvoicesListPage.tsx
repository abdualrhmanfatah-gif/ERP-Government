import { useMemo, useState } from 'react';
import { useNavigate, useSearchParams, Link } from 'react-router-dom';
import { Page, Button, FilterBar, FilterSearch, FilterSelect, StatusBadge, MoneyDisplay } from '@/components/ui';
import { DataGrid, type DataGridColumn } from '@/components/ui/DataGrid';
import { Eye } from 'lucide-react';
import { supplierInvoiceStatusLabels, supplierInvoiceStatusVariant } from '../shared/types';
import type { SupplierInvoice } from '../shared/types';
import { useSupplierInvoicesList } from '../hooks/useSupplierInvoices';
import { getQueryErrorMessage } from '@/shared/api/query-error';

const statusOptions = Object.entries(supplierInvoiceStatusLabels).map(([value, label]) => ({ value, label }));

export default function SupplierInvoicesListPage() {
  const navigate = useNavigate();
  const [searchParams] = useSearchParams();
  const [search, setSearch] = useState('');
  const [statusFilter, setStatusFilter] = useState<string>('');
  const [purchaseOrderIdFilter] = useState<number | undefined>(
    searchParams.get('purchaseOrderId') ? Number(searchParams.get('purchaseOrderId')) : undefined,
  );
  const [page, setPage] = useState(1);

  const { data: response, isLoading, isFetching, error, refetch } = useSupplierInvoicesList({
    search: search || undefined,
    status: statusFilter || undefined,
    purchaseOrderId: purchaseOrderIdFilter,
    page,
    pageSize: 20,
  });

  const items = response?.items ?? [];
  const pageSize = response?.pageSize ?? 20;
  const hasFilters = !!search || !!statusFilter || !!purchaseOrderIdFilter;
  const isInitialLoading = isLoading && !response;

  const columns: DataGridColumn<SupplierInvoice>[] = useMemo(() => [
    {
      key: 'invoiceNumber',
      header: 'رقم الفاتورة',
      width: 150,
      cell: (row) => <span dir="ltr" className="tabular-nums">{row.invoiceNumber}</span>,
    },
    { key: 'supplierInvoiceNumber', header: 'رقم فاتورة المورد', width: 150 },
    {
      key: 'purchaseOrderNumber',
      header: 'رقم أمر الشراء',
      width: 130,
      cell: (row) => (
        <Link
          to={`/procurement/purchase-orders/${row.purchaseOrderId}`}
          className="text-[var(--color-link)] underline hover:no-underline"
          dir="ltr"
        >
          {row.purchaseOrderNumber || `#${row.purchaseOrderId}`}
        </Link>
      ),
    },
    {
      key: 'invoiceDate',
      header: 'التاريخ',
      width: 120,
      cell: (row) => new Date(row.invoiceDate).toLocaleDateString('ar-YE'),
    },
    {
      key: 'status',
      header: 'الحالة',
      width: 120,
      cell: (row) => (
        <StatusBadge variant={supplierInvoiceStatusVariant[row.status]}>
          {supplierInvoiceStatusLabels[row.status]}
        </StatusBadge>
      ),
    },
    {
      key: 'grandTotal',
      header: 'الإجمالي',
      width: 150,
      align: 'right',
      cell: (row) => (row.grandTotal != null ? <MoneyDisplay value={row.grandTotal} /> : '—'),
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
          aria-label="عرض الفاتورة"
          onClick={() => navigate(`/procurement/supplier-invoices/${row.id}`)}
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
      title="فواتير الموردين"
      description="عرض ومتابعة فواتير الموردين"
      maxWidth="full"
      loading={isInitialLoading}
      toolbar={
        <FilterBar onClear={handleClearFilters} hasFilters={hasFilters}>
          <FilterSearch
            value={search}
            onChange={(v) => { setSearch(v); setPage(1); }}
            placeholder="بحث برقم الفاتورة..."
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
      <DataGrid<SupplierInvoice>
        data={items}
        rowKey={(row) => row.id}
        onRowClick={(row) => navigate(`/procurement/supplier-invoices/${row.id}`)}
        loading={isFetching && !isInitialLoading}
        error={error ? getQueryErrorMessage(error) : undefined}
        onRetry={() => refetch()}
        emptyMessage={hasFilters ? 'لا توجد نتائج مطابقة لمعايير البحث' : 'لا توجد فواتير موردين'}
        pagination={{ pageIndex: page - 1, pageSize }}
        totalItems={response?.totalCount ?? 0}
        onPageChange={(pageIndex) => setPage(pageIndex + 1)}
        columns={columns}
      />
    </Page>
  );
}
