import { useMemo, useState, type ReactNode } from 'react';
import { useNavigate } from 'react-router-dom';
import {
  Wallet,
  TrendingUp,
  Receipt,
  Percent,
  Clock,
  PiggyBank,
  AlertTriangle,
  ChevronLeft,
} from 'lucide-react';
import { ResponsiveLine } from '@nivo/line';
import {
  Page,
  Loading,
  ErrorState,
  DataGrid,
  StatusBadge,
  Alert,
  Button,
  FilterSelect,
} from '@/components/ui';
import type { DataGridColumn } from '@/components/ui/DataGrid';
import { BudgetExecutionChart } from '../components/BudgetExecutionChart';
import { DashboardCard } from '../components/DashboardCard';
import { useDashboard } from '../hooks/useDashboard';
import { resolveCssVars } from '../utils/chartColors';
import { formatCurrency, formatDateCompact } from '@/shared/utils/formatters';
import { DashboardDataState } from '../../../web-api-client';
import type {
  DashboardMetricDto,
  DashboardRecentOperationDto,
} from '../../../web-api-client';

const CHART_COLORS = resolveCssVars([
  'var(--chart-1)',
  'var(--chart-2)',
  'var(--chart-3)',
  'var(--chart-4)',
  'var(--chart-5)',
]);

const MONTH_NAMES = [
  'يناير',
  'فبراير',
  'مارس',
  'أبريل',
  'مايو',
  'يونيو',
  'يوليو',
  'أغسطس',
  'سبتمبر',
  'أكتوبر',
  'نوفمبر',
  'ديسمبر',
];

const actionMeta: Record<string, { label: string; route: string }> = {
  unpostedJournalEntries: { label: 'قيود يومية غير مرحلة', route: '/accounting/journal-entries' },
  pendingPaymentOrders: { label: 'أوامر دفع بانتظار الاعتماد', route: '/payments/payment-orders' },
  rejectedPaymentOrders: { label: 'أوامر دفع مرفوضة', route: '/payments/payment-orders' },
  pendingDisbursementRequests: { label: 'طلبات صرف قيد المراجعة', route: '/payments/disbursement-requests' },
  rejectedDisbursementRequests: { label: 'طلبات صرف مرفوضة', route: '/payments/disbursement-requests' },
  draftReceiptVouchers: { label: 'سندات قبض غير معتمدة', route: '/treasury/receipt-vouchers' },
};

const alertMeta: Record<string, { label: string; route: string }> = {
  unbalancedJournalEntries: { label: 'قيود غير متوازنة', route: '/accounting/journal-entries' },
  overBudgetAllocations: { label: 'تجاوزات الاعتمادات', route: '/budgeting/budgets' },
};

const statusVariant: Record<string, 'approved' | 'pending' | 'draft' | 'closed'> = {
  Draft: 'draft',
  Submitted: 'pending',
  Approved: 'pending',
  Posted: 'approved',
  Cancelled: 'closed',
};

const statusLabel: Record<string, string> = {
  Draft: 'مسودة',
  Submitted: 'مقدَّم',
  Approved: 'معتمد',
  Posted: 'مرحّل',
  Cancelled: 'ملغي',
};

const severityVariant: Record<string, 'warning' | 'error'> = {
  warning: 'warning',
  error: 'error',
};

interface SectionMessageOptions {
  empty?: string;
  notConfigured?: string;
  notPermitted?: string;
}

function sectionMessage(state: DashboardDataState, options: SectionMessageOptions): string | null {
  switch (state) {
    case DashboardDataState.NotPermitted:
      return options.notPermitted ?? 'لا تملك صلاحية عرض هذا القسم';
    case DashboardDataState.NotConfigured:
      return options.notConfigured ?? 'لم يتم إعداد بيانات هذا القسم بعد';
    case DashboardDataState.Empty:
      return options.empty ?? 'لا توجد بيانات';
    default:
      return null;
  }
}

interface MetricCardProps {
  title: string;
  metric: DashboardMetricDto;
  icon: ReactNode;
  iconClassName?: string;
  hint?: string;
  notConfiguredHint?: string;
  format?: (value: number) => string;
  onClick?: () => void;
}

function MetricCard({
  title,
  metric,
  icon,
  iconClassName,
  hint,
  notConfiguredHint,
  format,
  onClick,
}: MetricCardProps) {
  const isValue = metric.state === DashboardDataState.Ok && metric.value != null;
  const message = isValue
    ? null
    : sectionMessage(metric.state, { notConfigured: notConfiguredHint, empty: 'لا توجد بيانات بعد' });

  return (
    <DashboardCard title={title} onClick={onClick}>
      <div className="flex flex-col h-full">
        <div className="flex items-center justify-between gap-2">
          {isValue ? (
            <span className="text-headline-lg text-[var(--color-on-surface)] tabular-nums">
              {format ? format(metric.value!) : formatCurrency(metric.value!)}
            </span>
          ) : (
            <span className="text-sm text-[var(--color-on-surface-variant)]">{message}</span>
          )}
          <span className={iconClassName}>{icon}</span>
        </div>
        {isValue && hint && (
          <p className="text-xs text-[var(--color-on-surface-variant)] mt-auto">{hint}</p>
        )}
      </div>
    </DashboardCard>
  );
}

const opColumns: DataGridColumn<DashboardRecentOperationDto>[] = [
  {
    header: 'رقم القيد',
    cell: (row) => <span className="font-medium">{row.entryNumber}</span>,
  },
  {
    header: 'التاريخ',
    cell: (row) => formatDateCompact(row.documentDate),
  },
  {
    header: 'الوصف',
    cell: (row) => row.description,
  },
  {
    header: 'المبلغ',
    align: 'left',
    cell: (row) => <span className="tabular-nums">{formatCurrency(row.amount)}</span>,
  },
  {
    header: 'الحالة',
    align: 'center',
    cell: (row) => (
      <StatusBadge variant={statusVariant[row.status] ?? 'pending'} size="sm">
        {statusLabel[row.status] ?? row.status}
      </StatusBadge>
    ),
  },
];

export function DashboardPage() {
  const navigate = useNavigate();
  const [fiscalYearId, setFiscalYearId] = useState<number | undefined>(undefined);
  const [fiscalPeriodId, setFiscalPeriodId] = useState<number | undefined>(undefined);
  const { data, isLoading, error, refetch } = useDashboard(fiscalYearId, fiscalPeriodId);

  const chartFlowData = useMemo(() => {
    const section = data?.monthlyFlow;
    if (!section || section.state !== DashboardDataState.Ok) return [];
    return [
      {
        id: 'revenue',
        color: CHART_COLORS[0],
        data: section.points.map((p) => ({
          x: MONTH_NAMES[(p.month ?? 1) - 1] ?? String(p.month),
          y: p.revenue ?? 0,
        })),
      },
      {
        id: 'expense',
        color: CHART_COLORS[1],
        data: section.points.map((p) => ({
          x: MONTH_NAMES[(p.month ?? 1) - 1] ?? String(p.month),
          y: p.expense ?? 0,
        })),
      },
    ];
  }, [data]);

  const chartBudgetItems =
    data?.topBudgetCategories.state === DashboardDataState.Ok
      ? data.topBudgetCategories.items
      : [];

  if (isLoading) {
    return (
      <Page title="لوحة التحكم">
        <div className="flex items-center justify-center h-64">
          <Loading text="جاري تحميل البيانات…" />
        </div>
      </Page>
    );
  }

  if (error) {
    return (
      <Page title="لوحة التحكم">
        <ErrorState message={error.message} onRetry={refetch} />
      </Page>
    );
  }

  const ctx = data?.context;
  const fin = data?.financial;

  const money = (value: number) => formatCurrency(value, ctx?.baseCurrencyCode ?? 'YER');

  const handleYearChange = (value: string) => {
    setFiscalYearId(value ? Number(value) : undefined);
    setFiscalPeriodId(undefined);
  };

  const handlePeriodChange = (value: string) => {
    setFiscalPeriodId(value ? Number(value) : undefined);
  };

  const executionHint =
    fin?.paidAmount.state === DashboardDataState.Ok &&
    fin?.appropriatedAmount.state === DashboardDataState.Ok
      ? `${money(fin.paidAmount.value!)} من ${money(fin.appropriatedAmount.value!)}`
      : 'المنصرف الفعلي ÷ الاعتماد النهائي';

  const actionSectionMessage = data
    ? sectionMessage(data.actions.state, {
        empty: 'لا توجد إجراءات مطلوبة حالياً',
        notPermitted: 'لا تملك صلاحية عرض الإجراءات',
      })
    : null;

  const alertSectionMessage = data
    ? sectionMessage(data.alerts.state, {
        empty: 'لا توجد تنبيهات رقابية',
        notPermitted: 'لا تملك صلاحية عرض التنبيهات',
      })
    : null;

  const flowSectionMessage = data
    ? sectionMessage(data.monthlyFlow.state, {
        empty: 'لا توجد حركات مالية خلال الفترة المحددة',
        notPermitted: 'لا تملك صلاحية عرض هذا القسم',
      })
    : null;

  const budgetSectionMessage = data
    ? sectionMessage(data.topBudgetCategories.state, {
        empty: 'لا توجد بنود موازنة معتمدة',
        notConfigured: 'لا توجد موازنة معتمدة',
        notPermitted: 'لا تملك صلاحية عرض هذا القسم',
      })
    : null;

  return (
    <Page title="لوحة التحكم">
      {/* Context bar */}
      {ctx && (
        <div className="flex flex-wrap items-end gap-3 mb-3">
          <FilterSelect
            label="السنة المالية"
            options={ctx.fiscalYears.map((fy) => ({ value: String(fy.id), label: fy.name }))}
            value={String(ctx.fiscalYearId)}
            onChange={handleYearChange}
          />
          <FilterSelect
            label="الفترة المالية"
            options={ctx.fiscalPeriods.map((p) => ({ value: String(p.id), label: p.name }))}
            value={ctx.fiscalPeriodId ? String(ctx.fiscalPeriodId) : ''}
            onChange={handlePeriodChange}
            placeholder="كل الفترات (تراكمي)"
          />
          <StatusBadge variant={ctx.isClosed ? 'closed' : 'active'} size="sm">
            {ctx.isClosed ? 'مقفلة' : 'مفتوحة'}
          </StatusBadge>
          <div className="text-xs text-[var(--color-on-surface-variant)] mr-auto text-left">
            <div>
              البيانات حتى {formatDateCompact(ctx.asOfDate)} — العملة {ctx.baseCurrencyCode}
            </div>
            <div>آخر تحديث {new Date(ctx.generatedAt).toLocaleTimeString('ar-YE')}</div>
          </div>
        </div>
      )}

      {/* KPI Cards */}
      {fin && (
        <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-3 gap-3">
          <MetricCard
            title="الرصيد النقدي"
            metric={fin.cashBalance}
            icon={<Wallet size={18} />}
            iconClassName="text-[var(--color-primary)]"
            hint="إجمالي أرصدة الحسابات البنكية الفعّالة"
            notConfiguredHint="لا توجد حسابات بنكية فعّالة"
            onClick={() => navigate('/payments/bank-accounts')}
          />
          <MetricCard
            title="الإيرادات المحصّلة"
            metric={fin.revenueCollected}
            icon={<TrendingUp size={18} />}
            iconClassName="text-[var(--color-success)]"
            hint="الإيرادات المعتمدة منذ بداية السنة حتى نهاية الفترة"
            onClick={() => navigate('/treasury/receipt-vouchers')}
          />
          <MetricCard
            title="النفقات المنصرفة"
            metric={fin.paidAmount}
            icon={<Receipt size={18} />}
            iconClassName="text-[var(--color-warning)]"
            hint="المدفوعات المنفذة منذ بداية السنة حتى نهاية الفترة"
            notConfiguredHint="لا توجد موازنة معتمدة"
            onClick={() => navigate('/reporting/budget-execution')}
          />
          <MetricCard
            title="نسبة تنفيذ الموازنة"
            metric={fin.executionPercent}
            icon={<Percent size={18} />}
            iconClassName="text-[var(--color-primary)]"
            hint={executionHint}
            notConfiguredHint="لا توجد موازنة معتمدة"
            format={(value) => `${value.toFixed(1)}%`}
            onClick={() => navigate('/reporting/budget-execution')}
          />
          <MetricCard
            title="الالتزامات القائمة"
            metric={fin.encumberedAmount}
            icon={<Clock size={18} />}
            iconClassName="text-[var(--color-primary)]"
            hint="التزامات معتمدة لم تُصفَّ بعد"
            notConfiguredHint="لا توجد موازنة معتمدة"
            onClick={() => navigate('/budgeting/encumbrances')}
          />
          <MetricCard
            title="الاعتماد المتاح"
            metric={fin.availableAmount}
            icon={<PiggyBank size={18} />}
            iconClassName="text-[var(--color-success)]"
            hint="الاعتماد النهائي ناقص المنصرف والالتزامات القائمة — توفره لا يعني توفر سيولة"
            notConfiguredHint="لا توجد موازنة معتمدة"
            onClick={() => navigate('/reporting/budget-execution')}
          />
        </div>
      )}

      {/* Charts Row */}
      <div className="grid grid-cols-1 lg:grid-cols-3 gap-3 mt-3">
        <DashboardCard title="الإيرادات والمصروفات شهرياً" className="lg:col-span-2">
          {chartFlowData.length > 0 ? (
            <div className="h-72" dir="ltr">
              <ResponsiveLine
                data={chartFlowData}
                margin={{ top: 20, right: 20, bottom: 40, left: 55 }}
                xScale={{ type: 'point' }}
                yScale={{ type: 'linear', min: 'auto', max: 'auto' }}
                axisBottom={{
                  tickSize: 5,
                  tickPadding: 5,
                  tickRotation: 0,
                  format: (v) => String(v),
                }}
                axisLeft={{
                  tickSize: 5,
                  tickPadding: 5,
                  tickRotation: 0,
                  format: (v) =>
                    new Intl.NumberFormat('ar-YE', { notation: 'compact' }).format(v as number),
                }}
                enablePoints
                pointSize={5}
                pointBorderWidth={0}
                colors={chartFlowData.map((s) => s.color)}
                legends={[
                  {
                    dataFrom: 'keys',
                    anchor: 'top-left',
                    direction: 'row',
                    translateX: 0,
                    translateY: -15,
                    itemsSpacing: 2,
                    itemWidth: 80,
                    itemHeight: 18,
                    symbolSize: 10,
                    data: [
                      { id: 'revenue', label: 'الإيرادات', color: CHART_COLORS[0] },
                      { id: 'expense', label: 'المصروفات', color: CHART_COLORS[1] },
                    ],
                  },
                ]}
                theme={{
                  text: { fill: 'var(--color-on-surface-variant)', fontSize: 11 },
                  grid: { line: { stroke: 'var(--color-border-container)' } },
                  tooltip: {
                    container: {
                      background: 'var(--color-surface)',
                      border: '1px solid var(--color-border-container)',
                      borderRadius: '8px',
                    },
                  },
                }}
                tooltip={({ point }) => (
                  <div className="rounded-lg border border-border-container bg-surface px-3 py-2 shadow-md text-sm">
                    <span className="font-medium">
                      {point.serieId === 'revenue' ? 'الإيرادات' : 'المصروفات'}:{' '}
                    </span>
                    {formatCurrency(point.y as number, ctx?.baseCurrencyCode ?? 'YER')}
                  </div>
                )}
              />
            </div>
          ) : (
            <div className="h-72 flex items-center justify-center text-sm text-[var(--color-on-surface-variant)]">
              {flowSectionMessage}
            </div>
          )}
        </DashboardCard>

        <DashboardCard
          title="تنفيذ الموازنة حسب البند"
          action={
            <Button
              variant="ghost"
              size="xs"
              iconEnd={<ChevronLeft size={14} />}
              onClick={() => navigate('/reporting/budget-execution')}
            >
              عرض كل البنود
            </Button>
          }
        >
          {chartBudgetItems.length > 0 ? (
            <BudgetExecutionChart
              items={chartBudgetItems}
              currencyCode={ctx?.baseCurrencyCode ?? 'YER'}
            />
          ) : (
            <div className="h-56 flex items-center justify-center text-sm text-[var(--color-on-surface-variant)]">
              {budgetSectionMessage}
            </div>
          )}
        </DashboardCard>
      </div>

      {/* Action Center */}
      <DashboardCard title="الإجراءات المطلوبة" className="mt-3">
        {data?.actions.items.length ? (
          <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-3 gap-3">
            {data.actions.items.map((a) => {
              const meta = actionMeta[a.key] ?? { label: a.key, route: '/' };
              return (
                <div
                  key={a.key}
                  className="flex items-center gap-3 p-3 rounded-lg border border-[var(--color-border-container)] hover:bg-[var(--color-surface-container-low)] transition-colors cursor-pointer"
                  onClick={() => navigate(meta.route)}
                  onKeyDown={(e) => {
                    if (e.key === 'Enter' || e.key === ' ') {
                      e.preventDefault();
                      navigate(meta.route);
                    }
                  }}
                  tabIndex={0}
                  role="button"
                >
                  <div className="w-10 h-10 rounded-lg bg-[var(--color-warning-bg)] flex items-center justify-center shrink-0">
                    <Clock size={18} className="text-[var(--color-warning)]" />
                  </div>
                  <div className="min-w-0">
                    <div className="text-sm font-medium text-[var(--color-on-surface)] truncate">
                      {meta.label}
                    </div>
                    <div className="text-xs text-[var(--color-on-surface-variant)]">
                      {a.count} عنصر
                      {a.amount != null && ` — ${money(a.amount)}`}
                      {a.oldestDate && ` — أقدمها ${formatDateCompact(a.oldestDate)}`}
                    </div>
                  </div>
                  <ChevronLeft
                    size={14}
                    className="text-[var(--color-on-surface-variant)] mr-auto shrink-0"
                  />
                </div>
              );
            })}
          </div>
        ) : (
          <div className="py-6 text-center text-sm text-[var(--color-on-surface-variant)]">
            {actionSectionMessage}
          </div>
        )}
      </DashboardCard>

      {/* Financial control alerts */}
      <DashboardCard title="الرقابة والتنبيهات المالية" className="mt-3">
        {data?.alerts.items.length ? (
          <div className="space-y-2">
            {data.alerts.items.map((a) => {
              const meta = alertMeta[a.key] ?? { label: a.key, route: '/' };
              return (
                <div
                  key={a.key}
                  className="cursor-pointer"
                  role="button"
                  tabIndex={0}
                  onClick={() => navigate(meta.route)}
                  onKeyDown={(e) => {
                    if (e.key === 'Enter' || e.key === ' ') {
                      e.preventDefault();
                      navigate(meta.route);
                    }
                  }}
                >
                  <Alert variant={severityVariant[a.severity] ?? 'warning'}>
                    <AlertTriangle size={14} className="ml-1 shrink-0" />
                    <span>
                      {meta.label}: {a.count} بنود
                      {a.amount != null && ` — ${money(a.amount)}`}
                    </span>
                  </Alert>
                </div>
              );
            })}
          </div>
        ) : (
          <div className="py-6 text-center text-sm text-[var(--color-on-surface-variant)]">
            {alertSectionMessage}
          </div>
        )}
      </DashboardCard>

      {/* Recent Operations */}
      <DashboardCard title="آخر العمليات" className="mt-3">
        <DataGrid
          columns={opColumns}
          data={data?.recentOperations.items ?? []}
          loading={false}
          emptyMessage={data ? sectionMessage(data.recentOperations.state, { empty: 'لا توجد عمليات حديثة' }) ?? '' : ''}
          rowKey={(row) => String(row.id)}
        />
      </DashboardCard>
    </Page>
  );
}
