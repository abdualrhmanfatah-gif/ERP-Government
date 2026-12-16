import { useMemo, useState } from 'react';
import { Page, FilterBar, FilterSearch, FilterSelect, DataGrid, MoneyDisplay } from '@/components/ui';
import { type DataGridColumn } from '@/components/ui/DataGrid';
import { useStockTransactions } from '../hooks/useStockTransactions';
import { formatDate } from '@/shared/utils/formatters';
import type { StockTransaction } from '../shared/types';

const typeOptions = [
  { value: 'Receipt', label: 'استلام' },
];

export default function StockTransactionsListPage() {
  const [search, setSearch] = useState('');
  const [transactionType, setTransactionType] = useState('');
  const [page, setPage] = useState(0);
  const pageSize = 20;

  const params = useMemo(() => ({
    search: search || undefined,
    transactionType: transactionType || undefined,
    page: page + 1,
    pageSize,
  }), [search, transactionType, page, pageSize]);

  const { data, isLoading, error, refetch } = useStockTransactions(params);
  const items = data?.items ?? [];
  const totalCount = data?.totalCount ?? 0;

  const hasFilters = !!search || !!transactionType;

  function handleClearFilters() {
    setSearch('');
    setTransactionType('');
    setPage(0);
  }

  const columns: DataGridColumn<StockTransaction>[] = [
    {
      header: 'رقم الحركة',
      cell: (row) => <span className="font-mono tabular-nums" dir="ltr">{row.transactionNumber}</span>,
    },
    {
      header: 'النوع',
      cell: (row) => row.transactionType,
    },
    {
      header: 'التاريخ',
      cell: (row) => formatDate(row.transactionDate),
    },
    {
      header: 'المرجع',
      cell: (row) => row.referenceNumber || row.referenceType || '—',
    },
    {
      header: 'الصنف',
      cell: (row) => row.item ? `${row.item.code} — ${row.item.name}` : `#${row.itemId}`,
    },
    {
      header: 'المستودع',
      cell: (row) => row.warehouse?.name ?? `#${row.warehouseId}`,
    },
    {
      header: 'الموقع',
      cell: (row) => row.location?.name ?? `#${row.locationId}`,
    },
    {
      header: 'الكمية',
      cell: (row) => <span className="tabular-nums">{row.quantity}</span>,
      align: 'right',
    },
    {
      header: 'الوحدة',
      cell: (row) => row.unit?.name ?? row.unit?.code ?? `#${row.unitId}`,
    },
    {
      header: 'التكلفة',
      cell: (row) => row.totalCost != null ? <MoneyDisplay value={row.totalCost} currency="" /> : '—',
      align: 'right',
    },
    {
      header: 'معكوسة',
      cell: (row) => (row.isReversed ? 'نعم' : '—'),
    },
  ];

  return (
    <Page
      title="حركات المخزون"
      description="عرض حركات المخزون (Stock Transactions)"
      maxWidth="full"
      loading={isLoading}
      error={error ? 'خطأ في تحميل حركات المخزون' : undefined}
      onRetry={error ? () => refetch() : undefined}
      toolbar={
        <FilterBar hasFilters={hasFilters} onClear={handleClearFilters}>
          <FilterSearch value={search} onChange={setSearch} placeholder="بحث بالرقم أو الصنف..." />
          <FilterSelect value={transactionType} onChange={setTransactionType} options={typeOptions} placeholder="النوع" label="النوع" />
        </FilterBar>
      }
    >
      <DataGrid
        columns={columns}
        data={items}
        loading={isLoading}
        emptyMessage="لا توجد حركات مخزون"
        rowKey={(row) => row.id}
        pagination={{ pageIndex: page, pageSize }}
        totalItems={totalCount}
        onPageChange={(pageIndex) => setPage(pageIndex)}
      />
    </Page>
  );
}