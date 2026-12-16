import { useEffect, useMemo, useState } from 'react';
import { Download, FileText, Scale } from 'lucide-react';

import { notify } from '@/features/notifications/notify';
import { buildExportUrl, downloadBlobExport } from '@/shared/utils/download';

import {
  useBalanceSheet,
  useFinancialStatementFiscalYears,
  selectDefaultFiscalYear,
} from '../hooks/useFinancialStatements';

import type { FinancialStatementFilters } from '../shared/types';
import { balanceSheetFilterSchema } from '../shared/schemas';

import {
  Alert,
  Button,
  DataGrid,
  EmptyState,
  ErrorState,
  FilterDate,
  FilterSelect,
  MoneyDisplay,
  Page,
} from '@/components/ui';
import type { DataGridColumn } from '@/components/ui/DataGrid';

type BalanceSheetLine = {
  accountCode?: string;
  accountName?: string;
  balance?: number;
};

type BalanceSheetSection = {
  title?: string;
  lines?: BalanceSheetLine[];
  total?: number;
};

type BalanceSheetGroup = {
  sections?: BalanceSheetSection[];
  total?: number;
};

type DetailedBalanceSheet = {
  asOfDate?: string | Date;
  assets?: BalanceSheetGroup;
  liabilities?: BalanceSheetGroup;
  currentAssets?: BalanceSheetGroup;
  nonCurrentAssets?: BalanceSheetGroup;
  currentLiabilities?: BalanceSheetGroup;
  nonCurrentLiabilities?: BalanceSheetGroup;
  equity?: BalanceSheetGroup;
  liabilitiesAndEquity?: number;
  balanced?: boolean;
};

type FiscalYearWithDates = {
  id?: number;
  name?: string;
  yearNumber?: number;
  status?: string;
  startDate?: string | Date;
  endDate?: string | Date;
};

function toDateInputValue(value: string | Date | undefined) {
  if (!value) {
    return undefined;
  }

  if (value instanceof Date) {
    return value.toISOString().slice(0, 10);
  }

  return value.slice(0, 10);
}

function todayDateInputValue() {
  const today = new Date();
  const month = String(today.getMonth() + 1).padStart(2, '0');
  const day = String(today.getDate()).padStart(2, '0');

  return `${today.getFullYear()}-${month}-${day}`;
}

function fiscalYearDefaultAsOfDate(year: FiscalYearWithDates | undefined) {
  const today = todayDateInputValue();
  const endDate = toDateInputValue(year?.endDate);

  return endDate ?? today;
}

function hasLines(group: BalanceSheetGroup | undefined) {
  return group?.sections?.some((section) => section.lines?.length) ?? false;
}

function displayText(value: string | undefined) {
  const text = value?.trim();

  return text && text.length > 0 ? text : '-';
}

type StatementTableRow = {
  kind: 'section' | 'line' | 'subtotal' | 'total';
  name: string;
  accountCode?: string;
  balance?: number;
};

type StatementTableRowPair = {
  id: number;
  assets: StatementTableRow;
  liabilities: StatementTableRow;
};

const SUMMARY_MAX_ACCOUNT_LEVEL = 6;

function buildStatementRows(group: BalanceSheetGroup | undefined, title: string, showDetails: boolean): StatementTableRow[] {
  if (!group) return [];
  const rows: StatementTableRow[] = [{ kind: 'section', name: title }];
  for (const section of group.sections ?? []) {
    const lines = (section.lines ?? []).filter((line) =>
      (line.balance ?? 0) !== 0 && (showDetails || (line.accountCode?.length ?? 0) <= SUMMARY_MAX_ACCOUNT_LEVEL)
    );
    if (!lines.length && !(section.total ?? 0)) continue;
    rows.push({
      kind: 'section',
      name: section.title ?? '\u063a\u064a\u0631 \u0645\u0635\u0646\u0641',
      accountCode: lines[0]?.accountCode?.slice(0, 2),
    });
    for (const line of lines) {
      rows.push({ kind: 'line', name: displayText(line.accountName), accountCode: line.accountCode, balance: line.balance ?? 0 });
    }
    rows.push({ kind: 'subtotal', name: '\u0627\u0644\u0625\u062c\u0645\u0627\u0644\u064a', balance: section.total ?? 0 });
  }
  rows.push({ kind: 'total', name: `\u0625\u062c\u0645\u0627\u0644\u064a ${title}`, balance: group.total ?? 0 });
  return rows;
}

function StatementBalanceTable({ assets, liabilities, equity, totalLiabilitiesAndEquity, showDetails }: {
  assets?: BalanceSheetGroup;
  liabilities?: BalanceSheetGroup;
  equity?: BalanceSheetGroup;
  totalLiabilitiesAndEquity: number;
  showDetails: boolean;
}) {
  const leftRows = buildStatementRows(assets, '\u0627\u0644\u0645\u0648\u062c\u0648\u062f\u0627\u062a', showDetails);
  const rightSections = [...(liabilities?.sections ?? []), ...(equity?.sections ?? [])]
    .sort((first, second) =>
      (first.lines?.[0]?.accountCode ?? '').localeCompare(second.lines?.[0]?.accountCode ?? '')
    );
  const rightRows = buildStatementRows(
    { sections: rightSections, total: totalLiabilitiesAndEquity },
    'المطاليب وحقوق الملكية',
    showDetails
  );
  const rowCount = Math.max(leftRows.length, rightRows.length);
  const emptyRow: StatementTableRow = { kind: 'line', name: '' };
  const rows = Array.from({ length: rowCount }, (_, index) => ({
    id: index,
    assets: leftRows[index] ?? emptyRow,
    liabilities: rightRows[index] ?? emptyRow,
  }));
  function statementHighlightClass(row: StatementTableRow) {
    if (row.kind === 'section') return 'bg-surface-container-low font-semibold';
    if (row.kind === 'subtotal') return 'bg-surface-container font-semibold';
    if (row.kind === 'total') return 'bg-surface-container-high font-bold';
    return '';
  }

  function statementIndentClass(row: StatementTableRow) {
    return row.kind === 'line'
      ? ['ps-0', 'ps-4', 'ps-8', 'ps-12'][Math.min(Math.max((row.accountCode?.length ?? 3) - 3, 0), 3)]
      : '';
  }

  const columns: DataGridColumn<StatementTableRowPair>[] = [
    { id: 'assets-name', header: 'الموجودات', cellClassName: (row) => statementHighlightClass(row.assets), cell: (row) => <span className={statementIndentClass(row.assets)}>{row.assets.name}</span> },
    { id: 'assets-account-code', header: 'رقم الحساب', align: 'center', cellClassName: (row) => statementHighlightClass(row.assets), cell: (row) => <span dir="ltr" className="font-mono">{row.assets.accountCode ?? ''}</span> },
    { id: 'assets-balance', header: 'الرصيد', align: 'right', cellClassName: (row) => statementHighlightClass(row.assets), cell: (row) => row.assets.balance === undefined ? null : <MoneyDisplay value={row.assets.balance} /> },
    { id: 'liabilities-name', header: 'المطاليب وحقوق الملكية', cellClassName: (row) => statementHighlightClass(row.liabilities), cell: (row) => <span className={statementIndentClass(row.liabilities)}>{row.liabilities.name}</span> },
    { id: 'liabilities-account-code', header: 'رقم الحساب', align: 'center', cellClassName: (row) => statementHighlightClass(row.liabilities), cell: (row) => <span dir="ltr" className="font-mono">{row.liabilities.accountCode ?? ''}</span> },
    { id: 'liabilities-balance', header: 'الرصيد', align: 'right', cellClassName: (row) => statementHighlightClass(row.liabilities), cell: (row) => row.liabilities.balance === undefined ? null : <MoneyDisplay value={row.liabilities.balance} /> },
  ];

  return <DataGrid columns={columns} data={rows} rowKey={(row) => row.id} striped={false} emptyMessage="لا توجد بيانات للميزانية" />;
}
export default function BalanceSheetReportPage() {
  const { data: fiscalYears, isLoading: yearsLoading } = useFinancialStatementFiscalYears();

  const [filters, setFilters] = useState<Partial<FinancialStatementFilters>>({});
  const [exporting, setExporting] = useState(false);
  const [detailLevel, setDetailLevel] = useState<'summary' | 'analytical'>('analytical');

  const defaultYear = useMemo(() => selectDefaultFiscalYear(fiscalYears), [fiscalYears]);

  useEffect(() => {
    if (!defaultYear?.id || filters.fiscalYearId !== undefined) {
      return;
    }

    setFilters((current) => ({
      ...current,
      fiscalYearId: defaultYear.id,
      asOfDate: current.asOfDate ?? fiscalYearDefaultAsOfDate(defaultYear as FiscalYearWithDates),
    }));
  }, [defaultYear, filters.fiscalYearId]);

  const parsedFilters = balanceSheetFilterSchema.safeParse(filters);
  const validFilters = parsedFilters.success ? (parsedFilters.data as FinancialStatementFilters) : null;

  const {
    data: reportData,
    isLoading,
    isError,
    refetch,
  } = useBalanceSheet(validFilters);

  const report = reportData as DetailedBalanceSheet | undefined;

  const hasReportDetails =
    hasLines(report?.currentAssets) ||
    hasLines(report?.nonCurrentAssets) ||
    hasLines(report?.currentLiabilities) ||
    hasLines(report?.nonCurrentLiabilities) ||
    hasLines(report?.equity);

  async function handleExport(format: 'xlsx' | 'pdf') {
    if (!validFilters) {
      return;
    }

    setExporting(true);

    try {
      const url = buildExportUrl('/api/Reports/balance-sheet/export', {
        format,
        fiscalYearId: validFilters.fiscalYearId,
        fiscalPeriodId: validFilters.fiscalPeriodId,
        asOfDate: validFilters.asOfDate,
        isAnalytical: detailLevel === 'analytical',
      });

      await downloadBlobExport(url, `BalanceSheet-${validFilters.asOfDate}.${format}`);

      notify({
        type: 'success',
        title: 'تم تصدير الميزانية العمومية بنجاح',
      });
    } catch {
      notify({
        type: 'error',
        title: 'فشل تصدير الميزانية العمومية',
      });
    } finally {
      setExporting(false);
    }
  }

  return (
    <Page
      title="الميزانية العمومية"
      loading={yearsLoading || (isLoading && !report)}
      actions={
        <div className="flex flex-wrap items-center gap-2 print:hidden">
          <Button
            variant="outline"
            size="sm"
            disabled={!report || exporting}
            onClick={() => handleExport('xlsx')}
          >
            <Download size={16} className="ms-1" />
            Excel
          </Button>

          <Button
            variant="outline"
            size="sm"
            disabled={!report || exporting}
            onClick={() => handleExport('pdf')}
          >
            <FileText size={16} className="ms-1" />
            PDF
          </Button>
        </div>
      }
      toolbar={
        <div className="flex flex-wrap items-end gap-3 print:hidden">
          <div className="min-w-[200px]">
            <FilterSelect
              label="السنة المالية"
              value={filters.fiscalYearId ? String(filters.fiscalYearId) : ''}
              onChange={(value) => {
                const fiscalYearId = value ? Number(value) : undefined;
                const fiscalYear = fiscalYears?.find((year) => year.id === fiscalYearId);

                setFilters((current) => ({
                  ...current,
                  fiscalYearId,
                  fiscalPeriodId: undefined,
                  asOfDate: fiscalYearId
                    ? fiscalYearDefaultAsOfDate(fiscalYear as FiscalYearWithDates | undefined)
                    : undefined,
                }));
              }}
              options={(fiscalYears ?? []).map((year) => ({
                value: String(year.id),
                label: year.name ?? String(year.yearNumber),
              }))}
              placeholder="اختر السنة المالية"
            />
          </div>

          <div className="min-w-[200px]">
            <FilterDate
              label="تاريخ الرصيد"
              value={filters.asOfDate ?? ''}
              onChange={(value) =>
                setFilters((current) => ({
                  ...current,
                  asOfDate: value || undefined,
                }))
              }
            />
          </div>
          <div className="min-w-[180px]">
            <FilterSelect
              label={'\u0645\u0633\u062a\u0648\u0649 \u0627\u0644\u0639\u0631\u0636'}
              value={detailLevel}
              onChange={(value) => setDetailLevel(value === 'summary' ? 'summary' : 'analytical')}
              options={[
                { value: 'summary', label: '\u0625\u062c\u0645\u0627\u0644\u064a' },
                { value: 'analytical', label: '\u062a\u062d\u0644\u064a\u0644\u064a' },
              ]}
            />
          </div>
        </div>
      }
    >
      <div className="space-y-5">
        {isError ? (
          <ErrorState onRetry={() => refetch()} />
        ) : !validFilters || (isLoading && !report) ? null : !report || !hasReportDetails ? (
          <EmptyState message="لا توجد بيانات للفترة المحددة" />
        ) : (
          <>
            <div className="space-y-5">
              {report.balanced === false && (
                <Alert variant="error">
                  الميزانية غير متوازنة. إجمالي الأصول لا يساوي إجمالي الخصوم وحقوق الملكية.
                </Alert>
              )}

              <StatementBalanceTable
                assets={report.assets}
                liabilities={report.liabilities}
                equity={report.equity}
                totalLiabilitiesAndEquity={report.liabilitiesAndEquity ?? 0}
                showDetails={detailLevel === 'analytical'}
              />

              <div className="flex justify-center pt-1">
                <div
                  className={[
                    'inline-flex items-center gap-2 rounded-full border px-4 py-2 text-sm font-semibold',
                    report.balanced
                      ? 'bg-muted/30'
                      : 'border-destructive/30 bg-destructive/5 text-destructive',
                  ].join(' ')}
                >
                  <Scale size={16} />
                  {report.balanced ? 'الميزانية متوازنة' : 'الميزانية غير متوازنة'}
                </div>
              </div>
            </div>
          </>
        )}
      </div>
    </Page>
  );
}
