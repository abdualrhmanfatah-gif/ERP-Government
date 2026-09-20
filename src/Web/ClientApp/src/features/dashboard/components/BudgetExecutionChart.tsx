import { useLayoutEffect, useMemo, useRef, useState } from 'react';
import { ResponsiveBar, type BarTooltipProps } from '@nivo/bar';
import type { DashboardBudgetCategoryDto } from '../../../web-api-client';
import { cn } from '@/lib/utils';
import { resolveCssVars } from '../utils/chartColors';
import { formatCurrency } from '@/shared/utils/formatters';

const ROW_HEIGHT = 56;
const MIN_HEIGHT = 200;
const EXTRA_SPACE = 32;

type BudgetSeriesId = 'estimated' | 'paid';

const SERIES_LABELS: Record<BudgetSeriesId, string> = {
  estimated: 'الاعتماد',
  paid: 'المنصرف',
};

type BudgetChartDatum = {
  [key: string]: string | number;
  itemCode: string;
  itemName: string;
  estimated: number;
  paid: number;
  paidAvailable: number;
};

interface AxisUnit {
  divisor: number;
  label: string;
}

function resolveAxisUnit(maxValue: number): AxisUnit {
  if (maxValue >= 1_000_000_000) return { divisor: 1_000_000_000, label: 'مليار' };
  if (maxValue >= 1_000_000) return { divisor: 1_000_000, label: 'مليون' };
  if (maxValue >= 1_000) return { divisor: 1_000, label: 'ألف' };
  return { divisor: 1, label: '' };
}

function toChartData(items: DashboardBudgetCategoryDto[]): BudgetChartDatum[] {
  return items.map((item) => {
    const estimated = Number.isFinite(item.appropriatedAmount) ? item.appropriatedAmount : 0;
    const paidAvailable = Number.isFinite(item.paidAmount);
    return {
      itemCode: item.itemCode,
      itemName: item.itemName,
      estimated,
      paid: paidAvailable ? item.paidAmount : 0,
      paidAvailable: paidAvailable ? 1 : 0,
    };
  });
}

function executionPercent(datum: BudgetChartDatum): number | null {
  if (!datum.paidAvailable || datum.estimated <= 0) return null;
  return (datum.paid / datum.estimated) * 100;
}

function useContainerWidth() {
  const ref = useRef<HTMLDivElement>(null);
  const [width, setWidth] = useState(0);

  useLayoutEffect(() => {
    const element = ref.current;
    if (!element) return;
    const update = () => setWidth(element.clientWidth);
    update();
    const observer = new ResizeObserver(update);
    observer.observe(element);
    return () => observer.disconnect();
  }, []);

  return [ref, width] as const;
}

let _resolvedColors: string[] | null = null;

function getResolvedColors(): string[] {
  if (_resolvedColors) return _resolvedColors;
  _resolvedColors = resolveCssVars(['var(--chart-1)', 'var(--chart-2)']);
  return _resolvedColors;
}

interface TooltipRowProps {
  label: string;
  value: string;
  emphasis?: boolean;
  danger?: boolean;
}

function TooltipRow({ label, value, emphasis = false, danger = false }: TooltipRowProps) {
  return (
    <div className="flex items-center justify-between gap-4">
      <dt className="text-[var(--color-on-surface-variant)]">{label}</dt>
      <dd
        className={cn(
          'tabular-nums',
          emphasis && 'font-bold text-[var(--color-on-surface)]',
          danger && 'font-bold text-[var(--color-error)]'
        )}
      >
        {value}
      </dd>
    </div>
  );
}

interface BudgetExecutionChartProps {
  items: DashboardBudgetCategoryDto[];
  currencyCode: string;
}

export function BudgetExecutionChart({ items, currencyCode }: BudgetExecutionChartProps) {
  const [containerRef, containerWidth] = useContainerWidth();
  const COLORS = getResolvedColors();

  const data = useMemo(() => toChartData(items), [items]);

  const nameByCode = useMemo(
    () => new Map(data.map((datum) => [datum.itemCode, datum.itemName])),
    [data]
  );

  // Nivo strips falsy values (including 0) from the datum passed to tooltips,
  // so the pristine row is resolved by index value instead.
  const rowByCode = useMemo(
    () => new Map(data.map((datum) => [datum.itemCode, datum])),
    [data]
  );

  const leftMargin = containerWidth
    ? Math.round(Math.min(180, Math.max(120, containerWidth * 0.38)))
    : 150;
  const maxNameLength = Math.max(12, Math.floor((leftMargin - 20) / 7));

  const axisUnit = useMemo(
    () =>
      resolveAxisUnit(
        Math.max(...data.map((datum) => Math.max(datum.estimated, datum.paid)), 0)
      ),
    [data]
  );

  const chartHeight = Math.max(MIN_HEIGHT, data.length * ROW_HEIGHT + EXTRA_SPACE);

  const formatAxisTick = (value: number) =>
    new Intl.NumberFormat('ar-YE', { maximumFractionDigits: 1 }).format(
      value / axisUnit.divisor
    );

  const shortName = (itemCode: string) => {
    const name = nameByCode.get(itemCode) ?? itemCode;
    return name.length > maxNameLength ? `${name.slice(0, maxNameLength)}…` : name;
  };

  const missingPaidData = data.some((datum) => !datum.paidAvailable);
  const paidTotal = data.reduce((sum, datum) => sum + datum.paid, 0);
  const dataNote = missingPaidData
    ? 'تعذر عرض قيم المنصرف لبعض البنود'
    : data.length > 0 && paidTotal === 0
      ? 'لا توجد مدفوعات منفذة مسجلة على هذه البنود حتى تاريخ البيانات'
      : null;

  return (
    <div>
      <div ref={containerRef} dir="ltr" className="w-full" style={{ height: chartHeight }}>
        <ResponsiveBar
          data={data}
          keys={['estimated', 'paid']}
          indexBy="itemCode"
          layout="horizontal"
          groupMode="grouped"
          margin={{ top: 24, right: 16, bottom: axisUnit.label ? 56 : 40, left: leftMargin }}
          padding={0.3}
          valueScale={{ type: 'linear' }}
          indexScale={{ type: 'band', round: true }}
          colors={({ id }) => (id === 'paid' ? COLORS[1] : COLORS[0])}
          borderRadius={4}
          role="img"
          ariaLabel="رسم بياني لتنفيذ الموازنة حسب البند: الاعتماد مقابل المنصرف"
          axisBottom={{
            tickSize: 5,
            tickPadding: 5,
            tickRotation: 0,
            format: (value) => formatAxisTick(Number(value)),
            legend: axisUnit.label ? `${axisUnit.label} ${currencyCode}` : undefined,
            legendPosition: 'middle',
            legendOffset: 42,
          }}
          axisLeft={{
            tickSize: 0,
            tickPadding: 8,
            tickRotation: 0,
            format: (value) => shortName(String(value)),
          }}
          enableLabel={false}
          legends={[
            {
              dataFrom: 'keys',
              anchor: 'top-left',
              direction: 'row',
              translateX: 0,
              translateY: -18,
              itemsSpacing: 2,
              itemWidth: 80,
              itemHeight: 18,
              symbolSize: 10,
              data: [
                { id: 'estimated', label: SERIES_LABELS.estimated, color: COLORS[0] },
                { id: 'paid', label: SERIES_LABELS.paid, color: COLORS[1] },
              ],
            },
          ]}
          theme={{
            text: { fill: 'var(--color-on-surface-variant)', fontSize: 11 },
            grid: { line: { stroke: 'var(--color-border-container)' } },
          }}
          tooltip={({ id, indexValue }: BarTooltipProps<BudgetChartDatum>) => {
            const datum = rowByCode.get(String(indexValue));
            if (!datum) return null;
            const series: BudgetSeriesId = id === 'paid' ? 'paid' : 'estimated';
            const percent = executionPercent(datum);
            const remaining = datum.estimated - datum.paid;
            const overspent = remaining < 0;
            return (
              <div className="min-w-[230px] rounded-lg border border-[var(--color-border-container)] bg-[var(--color-surface)] px-3 py-2 text-sm shadow-md">
                <div className="mb-1 flex items-center gap-2">
                  <span
                    className="h-3 w-3 shrink-0 rounded-sm"
                    style={{ backgroundColor: series === 'paid' ? COLORS[1] : COLORS[0] }}
                  />
                  <span className="font-medium text-[var(--color-on-surface)]">
                    {SERIES_LABELS[series]}
                  </span>
                </div>
                <div className="mb-2 border-b border-[var(--color-border-container)] pb-1 text-xs text-[var(--color-on-surface-variant)]">
                  {datum.itemName}
                  <span dir="ltr" className="ms-1 font-mono">
                    {datum.itemCode}
                  </span>
                </div>
                <dl className="space-y-1">
                  <TooltipRow
                    label="الاعتماد"
                    value={formatCurrency(datum.estimated, currencyCode)}
                    emphasis={series === 'estimated'}
                  />
                  <TooltipRow
                    label="المنصرف"
                    value={
                      datum.paidAvailable
                        ? formatCurrency(datum.paid, currencyCode)
                        : 'غير متاح'
                    }
                    emphasis={series === 'paid'}
                  />
                  <TooltipRow
                    label="نسبة التنفيذ"
                    value={percent === null ? '—' : `${percent.toFixed(1)}%`}
                    danger={percent !== null && percent > 100}
                  />
                  {percent !== null && (
                    <div className="mt-1">
                      <div className="h-1.5 w-full overflow-hidden rounded-full bg-[var(--color-surface-container)]">
                        <div
                          className={cn(
                            'h-full rounded-full transition-all',
                            percent > 100
                              ? 'bg-[var(--color-error)]'
                              : percent > 90
                                ? 'bg-[var(--color-warning)]'
                                : 'bg-[var(--color-primary)]'
                          )}
                          style={{ width: `${Math.min(percent, 100)}%` }}
                        />
                      </div>
                    </div>
                  )}
                  <TooltipRow
                    label={overspent ? 'تجاوز الاعتماد' : 'المتبقي'}
                    value={formatCurrency(Math.abs(remaining), currencyCode)}
                    danger={overspent}
                  />
                </dl>
              </div>
            );
          }}
        />
      </div>

      {dataNote && (
        <p className="mt-1 text-xs text-[var(--color-on-surface-variant)]">{dataNote}</p>
      )}

      <table className="sr-only">
        <caption>قيم تنفيذ الموازنة حسب البند</caption>
        <thead>
          <tr>
            <th scope="col">كود البند</th>
            <th scope="col">البند</th>
            <th scope="col">الاعتماد</th>
            <th scope="col">المنصرف</th>
            <th scope="col">نسبة التنفيذ</th>
            <th scope="col">المتبقي</th>
          </tr>
        </thead>
        <tbody>
          {data.map((datum) => {
            const percent = executionPercent(datum);
            const remaining = datum.estimated - datum.paid;
            return (
              <tr key={datum.itemCode}>
                <td>{datum.itemCode}</td>
                <td>{datum.itemName}</td>
                <td>{formatCurrency(datum.estimated, currencyCode)}</td>
                <td>
                  {datum.paidAvailable ? formatCurrency(datum.paid, currencyCode) : 'غير متاح'}
                </td>
                <td>{percent === null ? 'غير محدد' : `${percent.toFixed(1)}%`}</td>
                <td>
                  {remaining < 0
                    ? `تجاوز بمقدار ${formatCurrency(Math.abs(remaining), currencyCode)}`
                    : formatCurrency(remaining, currencyCode)}
                </td>
              </tr>
            );
          })}
        </tbody>
      </table>
    </div>
  );
}
