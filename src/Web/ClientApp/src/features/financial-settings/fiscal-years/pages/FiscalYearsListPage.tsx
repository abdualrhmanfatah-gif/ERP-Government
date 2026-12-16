import { useMemo, useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { usePermission } from '@/shared/hooks/usePermission';
import { PERMISSIONS } from '@/shared/constants/permissions';
import { Page, Button, FilterBar, FilterSearch, Badge } from '@/components/ui';
import { DataGrid, type DataGridColumn } from '@/components/ui/DataGrid';
import { Plus, Eye } from 'lucide-react';
import { FiscalYearStatusBadge } from '@/components/FinancialSettingsFiscalYearStatusBadge';
import { useFiscalYearsList } from '../../hooks/useFiscalYears';

export default function FiscalYearsListPage() {
  const navigate = useNavigate();
  const canCreate = usePermission(PERMISSIONS.FiscalYears.Create);
  const [search, setSearch] = useState('');

  const { data: items = [], isLoading } = useFiscalYearsList();

  const filtered = useMemo(() => {
    return items.filter((item) => {
      if (search) {
        const q = search.toLowerCase();
        if (!item.name.toLowerCase().includes(q) && !String(item.yearNumber).includes(q)) return false;
      }
      return true;
    });
  }, [items, search]);

  const columns: DataGridColumn<typeof items[0]>[] = [
    { header: 'الاسم', cell: (row) => <span className="font-medium">{row.name}</span> },
    { header: 'رقم السنة', cell: (row) => <span className="font-mono">{row.yearNumber}</span> },
    { header: 'تاريخ البداية', cell: (row) => <span className="whitespace-nowrap">{new Intl.DateTimeFormat('ar-YE', { dateStyle: 'medium' }).format(new Date(row.startDate))}</span> },
    { header: 'تاريخ النهاية', cell: (row) => <span className="whitespace-nowrap">{new Intl.DateTimeFormat('ar-YE', { dateStyle: 'medium' }).format(new Date(row.endDate))}</span> },
    { header: 'الحالة', cell: (row) => <FiscalYearStatusBadge status={row.status} /> },
    {
      header: 'إجراءات',
      cell: (row) => <Button variant="ghost" size="icon" onClick={() => navigate(`/financial-settings/fiscal-years/${row.id}`)} aria-label="عرض" className="cursor-pointer"><Eye size={16} /></Button>,
    },
  ];

  return (
    <Page
      title="السنوات المالية"
      description="إدارة السنوات المالية ولفتراتها المحاسبية"
      actions={
        canCreate && (
          <Button onClick={() => navigate('/financial-settings/fiscal-years/create')} icon={<Plus size={16} />} className="cursor-pointer shadow-sm hover:shadow transition-shadow">
            سنة مالية جديدة
          </Button>
        )
      }
      toolbar={
        <FilterBar hasFilters={!!search} onClear={() => setSearch('')}>
          <FilterSearch value={search} onChange={setSearch} placeholder="بحث بالاسم أو رقم السنة..." />
        </FilterBar>
      }
    >
      <div className="flex items-center gap-2 text-sm">
        <Badge variant="default">{filtered.length} نتيجة</Badge>
        {items.length > 0 && <span className="text-[var(--color-on-surface-variant)]">من أصل {items.length} إجمالي</span>}
      </div>

      <DataGrid
        columns={columns}
        data={filtered}
        loading={isLoading}
        emptyMessage="لا توجد سنوات مالية بعد"
        rowKey={(row) => row.id}
      />
    </Page>
  );
}
