import { useEffect, useMemo, useState } from 'react';
import { notify } from '@/features/notifications/notify';
import { ReportExportActions } from '@/components/ReportExportActions';
import { ReportAccountLevelSelect } from '@/components/ReportAccountLevelSelect';
import { downloadBlobExport, buildExportUrl } from '@/shared/utils/download';
import {
  useIncomeStatement,
  useFinancialStatementFiscalYears,
  selectDefaultFiscalYear,
} from '../hooks/useFinancialStatements';
import {
  type FinancialStatementFilters,
} from '../shared/types';
import { incomeStatementFilterSchema } from '../shared/schemas';
import { FilterSelect, FilterDate, Page, MoneyDisplay, EmptyState, ErrorState, DataGrid, FilterBar } from '@/components/ui';
import type { DataGridColumn } from '@/components/ui/DataGrid';

type OperationsReportLine = {
  accountCode?: string;
  accountName?: string;
  balance?: number;
};

type OperationsReportSection = {
  title?: string;
  lines?: OperationsReportLine[];
  total?: number;
};

type OperationsReportGroup = {
  sections?: OperationsReportSection[];
  total?: number;
};

type OperationsTableRow = {
  kind: 'section' | 'line' | 'subtotal' | 'total';
  name: string;
  accountCode?: string;
  balance?: number;
};

type OperationsTableRowPair = {
  id: number;
  revenue: OperationsTableRow;
  expenses: OperationsTableRow;
};

function buildOperationsRows(group: OperationsReportGroup | undefined, title: string): OperationsTableRow[] {
  if (!group) return [];

  const rows: OperationsTableRow[] = [{ kind: 'section', name: title }];
  for (const section of group.sections ?? []) {
    const lines = (section.lines ?? []).filter((line) => (line.balance ?? 0) !== 0);
    if (!lines.length && !(section.total ?? 0)) continue;

    rows.push({ kind: 'section', name: section.title ?? 'غير مصنف', accountCode: lines[0]?.accountCode?.slice(0, 2) });
    for (const line of lines) {
      rows.push({ kind: 'line', name: line.accountName ?? '—', accountCode: line.accountCode, balance: line.balance ?? 0 });
    }
    rows.push({ kind: 'subtotal', name: 'إجمالي المجموعة', balance: section.total ?? 0 });
  }
  rows.push({ kind: 'total', name: `إجمالي ${title}`, balance: group.total ?? 0 });
  return rows;
}

function OperationsStatementTable({ revenue, expenses }: { revenue?: OperationsReportGroup; expenses?: OperationsReportGroup }) {
  const revenueRows = buildOperationsRows(revenue, 'الإيرادات');
  const expensesRows = buildOperationsRows(expenses, 'المصروفات');
  const rowCount = Math.max(revenueRows.length, expensesRows.length);
  const emptyRow: OperationsTableRow = { kind: 'line', name: '' };
  const rows = Array.from({ length: rowCount }, (_, index) => ({
    id: index,
    revenue: revenueRows[index] ?? emptyRow,
    expenses: expensesRows[index] ?? emptyRow,
  }));

  function highlight(row: OperationsTableRow) {
    if (row.kind === 'section') return 'bg-surface-container-low font-semibold';
    if (row.kind === 'subtotal') return 'bg-surface-container font-semibold';
    if (row.kind === 'total') return 'bg-surface-container-high font-bold';
    return '';
  }

  function indent(row: OperationsTableRow) {
    return row.kind === 'line'
      ? ['ps-0', 'ps-4', 'ps-8', 'ps-12'][Math.min(Math.max((row.accountCode?.length ?? 3) - 3, 0), 3)]
      : '';
  }

  const columns: DataGridColumn<OperationsTableRowPair>[] = [
    { id: 'revenue-name', header: 'الإيرادات', cellClassName: (row) => highlight(row.revenue), cell: (row) => <span className={indent(row.revenue)}>{row.revenue.name}</span> },
    { id: 'revenue-code', header: 'رقم الحساب', align: 'center', cellClassName: (row) => highlight(row.revenue), cell: (row) => <span dir="ltr" className="font-mono">{row.revenue.accountCode ?? ''}</span> },
    { id: 'revenue-balance', header: 'المبلغ', align: 'right', cellClassName: (row) => highlight(row.revenue), cell: (row) => row.revenue.balance === undefined ? null : <MoneyDisplay value={row.revenue.balance} /> },
    { id: 'expenses-name', header: 'المصروفات', cellClassName: (row) => highlight(row.expenses), cell: (row) => <span className={indent(row.expenses)}>{row.expenses.name}</span> },
    { id: 'expenses-code', header: 'رقم الحساب', align: 'center', cellClassName: (row) => highlight(row.expenses), cell: (row) => <span dir="ltr" className="font-mono">{row.expenses.accountCode ?? ''}</span> },
    { id: 'expenses-balance', header: 'المبلغ', align: 'right', cellClassName: (row) => highlight(row.expenses), cell: (row) => row.expenses.balance === undefined ? null : <MoneyDisplay value={row.expenses.balance} /> },
  ];

  return <DataGrid columns={columns} data={rows} rowKey={(row) => row.id} striped={false} emptyMessage="لا توجد بيانات للفترة المحددة" />;
}

function toDateInput(value: unknown) {
  if (!value) return '';
  return value instanceof Date
    ? value.toISOString().slice(0, 10)
    : String(value).slice(0, 10);
}

export default function CashFlowStatementReportPage() {
  const { data: fiscalYears, isLoading: yearsLoading } = useFinancialStatementFiscalYears();

  const [filters, setFilters] = useState<Partial<FinancialStatementFilters>>({});
  const [displayLevel, setDisplayLevel] = useState(3);
  const defaultYear = useMemo(
    () => selectDefaultFiscalYear(fiscalYears),
    [fiscalYears],
  );

  useEffect(() => {
    if (defaultYear?.id && filters.fiscalYearId === undefined) {
      setFilters((f) => ({
        ...f,
        fiscalYearId: defaultYear.id!,
        startDate: f.startDate ?? toDateInput(defaultYear.startDate),
        endDate: f.endDate ?? toDateInput(defaultYear.endDate),
      }));
    }
  }, [defaultYear, filters.fiscalYearId]);

  const parsed = incomeStatementFilterSchema.safeParse(filters);
  const validFilters = parsed.success ? (parsed.data as FinancialStatementFilters) : null;

  const { data: report, isLoading, isError, refetch } = useIncomeStatement(validFilters, displayLevel);

  const [exporting, setExporting] = useState(false);

  async function handleExport(format: 'xlsx' | 'pdf') {
    setExporting(true);
    try {
      const url = buildExportUrl('/api/Reports/current-operations/export', {
        format,
        startDate: report?.startDate ? new Date(report.startDate).toISOString().slice(0, 10) : undefined,
        endDate: report?.endDate ? new Date(report.endDate).toISOString().slice(0, 10) : undefined,
        displayLevel,
      });
      await downloadBlobExport(url, `CurrentOperations-${new Date().toISOString().slice(0, 10)}.${format}`);
      notify({ type: 'success', title: 'تم تصدير تقرير العمليات الجارية بنجاح' });
    } catch {
      notify({ type: 'error', title: 'فشل تصدير تقرير العمليات الجارية' });
    } finally {
      setExporting(false);
    }
  }

  return (
    <Page
      title="تقرير العمليات الجارية"
      loading={yearsLoading || (isLoading && !report)}
      actions={<ReportExportActions disabled={!report || exporting} onExport={handleExport} />}
      toolbar={
        <FilterBar className="print:hidden">
          <FilterSelect
            className="min-w-[200px]"
            value={filters.fiscalYearId ? String(filters.fiscalYearId) : ''}
            onChange={(v) => {
              const fiscalYearId = v ? Number(v) : undefined;
              const selectedYear = fiscalYears?.find((year) => year.id === fiscalYearId);
              setFilters((f) => ({
                ...f,
                fiscalYearId,
                startDate: selectedYear ? toDateInput(selectedYear.startDate) : f.startDate,
                endDate: selectedYear ? toDateInput(selectedYear.endDate) : f.endDate,
              }));
            }}
            options={(fiscalYears ?? []).map((fy) => ({ value: String(fy.id), label: fy.name ?? String(fy.yearNumber) }))}
            placeholder="السنة المالية"
            label="السنة المالية"
          />
          <FilterDate
            className="min-w-[200px]"
            label="من تاريخ"
            value={filters.startDate ?? ''}
            onChange={(v) => setFilters((f) => ({ ...f, startDate: v || undefined }))}
          />
          <FilterDate
            className="min-w-[200px]"
            label="إلى تاريخ"
            value={filters.endDate ?? ''}
            onChange={(v) => setFilters((f) => ({ ...f, endDate: v || undefined }))}
          />
          <ReportAccountLevelSelect value={displayLevel} onChange={setDisplayLevel} className="min-w-[180px]" />
        </FilterBar>
      }
    >
      {isError ? (
        <ErrorState onRetry={() => refetch()} />
      ) : !validFilters || (isLoading && !report) ? null : !report ? (
        <EmptyState message="لا توجد بيانات للفترة المحددة" />
      ) : (
        <>
          <div className="space-y-4">
            <OperationsStatementTable
              revenue={report.revenue as OperationsReportGroup}
              expenses={report.expenses as OperationsReportGroup}
            />
            <section className="flex flex-wrap items-center justify-between gap-3 rounded-xl border border-[var(--color-outline-variant)] bg-surface-container-low px-5 py-4">
              <h2 className="text-headline-sm">{(report.netIncome ?? 0) >= 0 ? 'فائض العمليات الجارية' : 'عجز العمليات الجارية'}</h2>
              <MoneyDisplay value={report.netIncome ?? 0} />
            </section>
          </div>
        </>
      )}
    </Page>
  );
}
