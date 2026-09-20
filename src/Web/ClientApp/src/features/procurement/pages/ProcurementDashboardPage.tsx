import { useMemo } from 'react';
import { useNavigate } from 'react-router-dom';
import {
  FileText,
  ShoppingCart,
  Package,
  Receipt,
  Lock,
  PiggyBank,
  CheckCircle,
  Plus,
  ChevronLeft,
} from 'lucide-react';
import { ResponsivePie } from '@nivo/pie';
import { ResponsiveBar } from '@nivo/bar';
import { Page, Loading, ErrorState } from '@/components/ui';
import { DashboardCard } from '../../dashboard/components/DashboardCard';
import { useProcurementDashboard } from '../hooks/useProcurementDashboard';
import { formatCurrency } from '@/shared/utils/formatters';
import { resolveCssVars } from '../../dashboard/utils/chartColors';

const KPI_CARDS = [
  {
    key: 'pendingApprovals' as const,
    title: 'طلبات الشراء المعلقة',
    icon: FileText,
    iconColor: 'var(--color-primary)',
    route: '/procurement/purchase-requests',
  },
  {
    key: 'openPurchaseOrders' as const,
    title: 'أوامر الشراء المفتوحة',
    icon: ShoppingCart,
    iconColor: 'var(--color-warning)',
    route: '/procurement/purchase-orders',
  },
  {
    key: 'pendingReceipts' as const,
    title: 'إشعارات الاستلام المعلقة',
    icon: Package,
    iconColor: 'var(--color-success)',
    route: '/procurement/goods-receipt-notes',
  },
  {
    key: 'pendingInvoices' as const,
    title: 'فواتير الموردين المعلقة',
    icon: Receipt,
    iconColor: 'var(--color-error)',
    route: '/procurement/supplier-invoices',
  },
] as const;

const ENCUMBRANCE_CARDS = [
  {
    key: 'totalEncumbered' as const,
    title: 'إجمالي الالتزامات',
    icon: Lock,
    iconColor: 'var(--color-primary)',
    bgClass: 'bg-[var(--color-surface-container-low)]',
  },
  {
    key: 'totalLiquidated' as const,
    title: 'المُحَلَّاة',
    icon: CheckCircle,
    iconColor: 'var(--color-success)',
    bgClass: 'bg-[var(--color-success-bg)]',
  },
  {
    key: 'totalOutstanding' as const,
    title: 'المتبقي',
    icon: PiggyBank,
    iconColor: 'var(--color-warning)',
    bgClass: 'bg-[var(--color-warning-bg)]',
  },
] as const;

const QUICK_ACTIONS = [
  {
    title: 'إنشاء طلب شراء',
    route: '/procurement/purchase-requests/create',
    icon: Plus,
  },
  {
    title: 'إنشاء أمر شراء',
    route: '/procurement/purchase-orders/create',
    icon: Plus,
  },
  {
    title: 'عرض الموردين',
    route: '/parties',
    icon: ChevronLeft,
  },
];

let _chartColors: string[] | null = null;
function getChartColors(): string[] {
  if (_chartColors) return _chartColors;
  _chartColors = resolveCssVars([
    'var(--chart-1)',
    'var(--chart-2)',
    'var(--chart-3)',
    'var(--chart-4)',
  ]);
  return _chartColors;
}

export default function ProcurementDashboardPage() {
  const navigate = useNavigate();
  const { data, isLoading, error, refetch } = useProcurementDashboard();
  const COLORS = getChartColors();

  const donutData = useMemo(() => {
    if (!data) return [];
    return [
      { id: 'pendingApprovals', label: 'طلبات الشراء', value: data.pendingApprovals, color: COLORS[0] },
      { id: 'openPurchaseOrders', label: 'أوامر الشراء', value: data.openPurchaseOrders, color: COLORS[1] },
      { id: 'pendingReceipts', label: 'إشعارات الاستلام', value: data.pendingReceipts, color: COLORS[2] },
      { id: 'pendingInvoices', label: 'فواتير الموردين', value: data.pendingInvoices, color: COLORS[3] },
    ].filter((d) => d.value > 0);
  }, [data, COLORS]);

  const encumbranceBarData = useMemo(() => {
    if (!data?.encumbranceSummary) return [];
    const e = data.encumbranceSummary;
    return [
      { category: 'الإجمالي', amount: e.totalEncumbered },
      { category: 'المُحَلَّاة', amount: e.totalLiquidated },
      { category: 'المتبقي', amount: e.totalOutstanding },
    ];
  }, [data]);

  if (isLoading) {
    return (
      <Page title="لوحة المشتريات">
        <div className="flex items-center justify-center h-64">
          <Loading text="جاري تحميل البيانات…" />
        </div>
      </Page>
    );
  }

  if (error) {
    return (
      <Page title="لوحة المشتريات">
        <ErrorState message={error.message} onRetry={refetch} />
      </Page>
    );
  }

  const encumbrance = data?.encumbranceSummary;

  return (
    <Page title="لوحة المشتريات">
      {/* Context bar */}
      <div className="flex items-center gap-3 text-body-sm text-[var(--color-on-surface-variant)] mb-3">
        <span className="text-label-sm ms-auto">
          آخر تحديث {new Date().toLocaleTimeString('ar-YE')}
        </span>
      </div>

      {/* KPI Cards */}
      <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-6">
        {KPI_CARDS.map((card) => {
          const Icon = card.icon;
          const value = data?.[card.key] ?? 0;
          return (
            <DashboardCard
              key={card.key}
              title={card.title}
              onClick={() => navigate(card.route)}
              className="min-h-[80px]"
            >
              <div className="flex flex-col h-full justify-center">
                <div className="flex items-center justify-between">
                  <span className="text-headline-md text-[var(--color-on-surface)] tabular-nums">
                    {value}
                  </span>
                  <Icon size={32} style={{ color: card.iconColor }} />
                </div>
                <p className="text-body-sm text-[var(--color-on-surface-variant)] mt-auto">
                  {value === 0 ? 'لا توجد عناصر' : `${value} عنصر`}
                </p>
              </div>
            </DashboardCard>
          );
        })}
      </div>

      {/* Charts Row */}
      <div className="grid grid-cols-1 lg:grid-cols-3 gap-6 mt-6">
        {/* Donut Chart - Pending Items Distribution */}
        <DashboardCard title="توزيع العناصر المعلقة" className="lg:col-span-1">
          {donutData.length > 0 ? (
            <div className="h-72" dir="ltr">
              <ResponsivePie
                data={donutData}
                margin={{ top: 20, right: 20, bottom: 20, left: 20 }}
                innerRadius={50}
                padAngle={2}
                cornerRadius={4}
                activeOuterRadiusOffset={8}
                colors={donutData.map((d) => d.color)}
                borderWidth={0}
                arcLinkLabelsSkipAngle={10}
                arcLinkLabelsTextColor="var(--color-on-surface-variant)"
                arcLinkLabelsThickness={1}
                arcLinkLabelsColor={{ from: 'color' }}
                arcLabelsSkipAngle={10}
                arcLabelsTextColor="var(--color-on-surface)"
                theme={{
                  text: { fill: 'var(--color-on-surface-variant)', fontSize: 11 },
                }}
                tooltip={({ datum }) => (
                  <div className="rounded-lg border border-[var(--color-container-border)] bg-[var(--color-surface)] px-3 py-2 shadow-md text-body-sm">
                    <div className="flex items-center gap-2">
                      <span
                        className="h-3 w-3 shrink-0 rounded-sm"
                        style={{ backgroundColor: datum.color }}
                      />
                      <span className="text-label-md text-[var(--color-on-surface)]">
                        {datum.label}
                      </span>
                    </div>
                    <div className="mt-1 text-label-sm">
                      <span className="text-[var(--color-on-surface-variant)]">{datum.value} عنصر</span>
                    </div>
                  </div>
                )}
              />
            </div>
          ) : (
            <div className="h-72 flex items-center justify-center text-body-sm">
              <span className="text-[var(--color-on-surface-variant)]">لا توجد بيانات</span>
            </div>
          )}
        </DashboardCard>

        {/* Bar Chart - Encumbrance Summary */}
        <DashboardCard title="ملخص الالتزامات" className="lg:col-span-2">
          {encumbranceBarData.length > 0 ? (
            <div className="h-72" dir="ltr">
              <ResponsiveBar
                data={encumbranceBarData}
                keys={['amount']}
                indexBy="category"
                layout="horizontal"
                groupMode="grouped"
                margin={{ top: 20, right: 20, bottom: 50, left: 120 }}
                padding={0.3}
                valueScale={{ type: 'linear' }}
                indexScale={{ type: 'band', round: true }}
                colors={[COLORS[0]]}
                borderRadius={4}
                axisBottom={{
                  tickSize: 5,
                  tickPadding: 10,
                  tickRotation: 0,
                  format: (v) =>
                    new Intl.NumberFormat('ar-YE', { notation: 'compact' }).format(v as number),
                  tickColor: 'var(--color-on-surface-variant)',
                  tickTextColor: 'var(--color-on-surface-variant)',
                  lineColor: 'var(--color-on-surface-variant)',
                  lineWidth: 1,
                }}
                axisLeft={{
                  tickSize: 5,
                  tickPadding: 12,
                  tickRotation: 0,
                  tickColor: 'var(--color-on-surface-variant)',
                  tickTextColor: 'var(--color-on-surface-variant)',
                  lineColor: 'var(--color-on-surface-variant)',
                  lineWidth: 1,
                }}
                enableGridX={true}
                enableGridY={false}
                enableLabel={false}
                theme={{
                  text: { fill: 'var(--color-on-surface-variant)', fontSize: 12 },
                  grid: { line: { stroke: 'var(--color-container-border)' } },
                  axis: {
                    ticks: {
                      text: { fill: 'var(--color-on-surface-variant)' },
                    },
                  },
                }}
                tooltip={({ value, indexValue }) => (
                  <div className="rounded-lg border border-[var(--color-container-border)] bg-[var(--color-surface)] px-3 py-2 shadow-md text-body-sm">
                    <div className="text-label-md text-[var(--color-on-surface)]">
                      {indexValue}
                    </div>
                    <div className="mt-1 text-label-sm">
                      <span className="text-[var(--color-on-surface-variant)]">{formatCurrency(value as number)}</span>
                    </div>
                  </div>
                )}
              />
            </div>
          ) : (
            <div className="h-72 flex items-center justify-center text-body-sm">
              <span className="text-[var(--color-on-surface-variant)]">لا توجد بيانات التزامات</span>
            </div>
          )}
        </DashboardCard>
      </div>

      {/* Encumbrance Summary */}
      {encumbrance && (
        <DashboardCard title="ملخص الالتزامات" className="mt-6">
          <div className="grid grid-cols-1 sm:grid-cols-3 gap-6">
            {ENCUMBRANCE_CARDS.map((card) => {
              const Icon = card.icon;
              const value = encumbrance[card.key];
              return (
                <div
                  key={card.key}
                  className="flex items-center gap-3 p-3 rounded-lg border border-[var(--color-container-border)]"
                >
                  <div
                    className={`w-10 h-10 rounded-lg ${card.bgClass} flex items-center justify-center shrink-0`}
                  >
                    <Icon size={18} style={{ color: card.iconColor }} />
                  </div>
                  <div className="min-w-0">
                    <div className="text-label-sm text-[var(--color-on-surface-variant)]">
                      {card.title}
                    </div>
                    <div className="text-label-md text-[var(--color-on-surface)] tabular-nums">
                      {formatCurrency(value)}
                    </div>
                  </div>
                </div>
              );
            })}
          </div>
        </DashboardCard>
      )}

      {/* Quick Actions */}
      <DashboardCard title="إجراءات سريعة" className="mt-6">
        <div className="grid grid-cols-1 sm:grid-cols-3 gap-6">
          {QUICK_ACTIONS.map((action) => {
            const Icon = action.icon;
            return (
              <div
                key={action.route}
                className="flex items-center gap-3 p-3 rounded-lg border border-[var(--color-container-border)] hover:bg-[var(--color-surface-container-low)] transition-colors cursor-pointer"
                onClick={() => navigate(action.route)}
                onKeyDown={(e) => {
                  if (e.key === 'Enter' || e.key === ' ') {
                    e.preventDefault();
                    navigate(action.route);
                  }
                }}
                tabIndex={0}
                role="button"
              >
                <div className="w-10 h-10 rounded-lg bg-[var(--color-surface-container-low)] flex items-center justify-center shrink-0">
                  <Icon size={18} className="text-[var(--color-primary)]" />
                </div>
                <div className="min-w-0">
                  <div className="text-body-sm text-[var(--color-on-surface)]">
                    {action.title}
                  </div>
                </div>
                <ChevronLeft
                  size={14}
                  className="text-[var(--color-on-surface-variant)] ms-auto shrink-0"
                />
              </div>
            );
          })}
        </div>
      </DashboardCard>
    </Page>
  );
}
