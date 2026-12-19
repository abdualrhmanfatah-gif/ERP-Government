import { useState } from 'react';
import { useNavigate, useParams } from 'react-router-dom';
import { usePermission } from '@/shared/hooks/usePermission';
import { PERMISSIONS } from '@/shared/constants/permissions';
import { Page, Button, FilterBar, FilterSelect, Badge } from '@/components/ui';
import { DataGrid, type DataGridColumn } from '@/components/ui/DataGrid';
import { Plus, Eye } from 'lucide-react';
import { useClosingEntriesByFiscalYear } from '../../hooks/useClosingEntries';
import { useFiscalYearsList } from '../../hooks/useFiscalYears';
import { closingEntryStatusLabels } from '../../shared/types';
import type { ClosingEntryStatus } from '../../shared/types';

const statusVariants: Record<string, 'default' | 'success' | 'warning' | 'danger'> = {
  Draft: 'default',
  PendingApproval: 'warning',
  Approved: 'success',
  Posted: 'success',
  Cancelled: 'danger',
  Reversed: 'default',
};

export default function ClosingEntriesListPage() {
  const navigate = useNavigate();
  const { fiscalYearId: paramFyId } = useParams<{ fiscalYearId: string }>();
  const canGenerate = usePermission(PERMISSIONS.ClosingEntries.Generate);
  const [fyFilter, setFyFilter] = useState(paramFyId || '');

  const { data: fiscalYears = [] } = useFiscalYearsList();
  const { data: entries = [], isLoading } = useClosingEntriesByFiscalYear(Number(fyFilter) || 0);

  const fyOptions = fiscalYears.map((fy) => ({ value: String(fy.id), label: `${fy.name} (${fy.yearNumber})` }));

  const columns: DataGridColumn<typeof entries[0]>[] = [
    { header: 'رقم القيد', cell: (row) => <span className="font-mono font-medium">{row.closingEntryNumber}</span> },
    { header: 'التاريخ', cell: (row) => <span className="whitespace-nowrap">{new Intl.DateTimeFormat('ar-YE', { dateStyle: 'medium' }).format(new Date(row.closingDate))}</span> },
    { header: 'الحالة', cell: (row) => <Badge variant={statusVariants[row.status] ?? 'default'}>{closingEntryStatusLabels[row.status as unknown as ClosingEntryStatus] ?? row.status}</Badge> },
    { header: '逆转', cell: (row) => row.isReversal && <span className="text-xs">逆转: {row.reversalOfNumber}</span> },
    {
      header: 'إجراءات',
      cell: (row) => <Button variant="ghost" size="icon" onClick={() => navigate(`/financial-settings/closing-entries/${row.id}`)} aria-label="عرض" className="cursor-pointer"><Eye size={16} /></Button>,
    },
  ];

  return (
    <Page
      title="قيود الإغلاق"
      description="إدارة قيود إغلاق السنة المالية"
      actions={
        canGenerate && fyFilter && (
          <Button onClick={() => navigate(`/financial-settings/year-end-closing-wizard?fiscalYearId=${fyFilter}`)} icon={<Plus size={16} />} className="cursor-pointer shadow-sm hover:shadow transition-shadow">
            بدء إقفال السنة
          </Button>
        )
      }
      toolbar={
        <FilterBar hasFilters={!!fyFilter} onClear={() => setFyFilter('')}>
          <FilterSelect value={fyFilter} onChange={setFyFilter} options={fyOptions} placeholder="اختر السنة المالية" label="السنة المالية" />
        </FilterBar>
      }
    >
      {!fyFilter ? (
        <div className="text-center py-12 border-2 border-dashed border-[var(--color-border-container)] rounded-xl">
          <p className="text-[var(--color-on-surface-variant)]">اختر سنة مالية لعرض قيود الإغلاق</p>
        </div>
      ) : (
        <DataGrid
          columns={columns}
          data={entries}
          loading={isLoading}
          emptyMessage="لا توجد قيود إغلاق بعد"
          rowKey={(row) => row.id}
        />
      )}

    </Page>
  );
}
