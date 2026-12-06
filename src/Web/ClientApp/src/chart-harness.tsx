import { createRoot } from 'react-dom/client';
import './styles.scss';
import { BudgetExecutionChart } from './features/dashboard/components/BudgetExecutionChart';
import type { DashboardBudgetCategoryDto } from './web-api-client';

const zeroPaid = [
  { itemCode: 'INV-3100', itemName: 'شراء حواسيب وأجهزة', appropriatedAmount: 3_000_000, paidAmount: 0 },
  { itemCode: '1120', itemName: 'رواتب الموظفين الفنيين', appropriatedAmount: 3_600_000, paidAmount: 0 },
  { itemCode: '1110', itemName: 'رواتب الإدارة العليا', appropriatedAmount: 4_800_000, paidAmount: 0 },
  { itemCode: 'INV-1200', itemName: 'مشروع إنشاء قاعة مؤتمرات مجهزة', appropriatedAmount: 5_000_000, paidAmount: 0 },
  { itemCode: 'INV-1100', itemName: 'مشروع تجديد المبنى الإداري', appropriatedAmount: 8_000_000, paidAmount: 0 },
] as unknown as DashboardBudgetCategoryDto[];

const withPaid = [
  { itemCode: 'INV-3100', itemName: 'شراء حواسيب وأجهزة', appropriatedAmount: 3_000_000, paidAmount: 2_400_000 },
  { itemCode: '1120', itemName: 'رواتب الموظفين الفنيين', appropriatedAmount: 3_600_000, paidAmount: 3_600_000 },
  { itemCode: '1110', itemName: 'رواتب الإدارة العليا', appropriatedAmount: 4_800_000, paidAmount: 5_100_000 },
  { itemCode: 'INV-1200', itemName: 'مشروع إنشاء قاعة مؤتمرات مجهزة وطويلة جدًا لاختبار القطع', appropriatedAmount: 5_000_000, paidAmount: 1_250_000 },
  { itemCode: 'INV-1100', itemName: 'مشروع تجديد المبنى الإداري', appropriatedAmount: 8_000_000, paidAmount: 6_800_000 },
] as unknown as DashboardBudgetCategoryDto[];

createRoot(document.getElementById('root')!).render(
  <div className="p-4 space-y-8">
    <div className="w-full max-w-[420px] rounded-lg border border-[var(--color-border-container)] bg-[var(--color-surface)] p-3">
      <h2 className="mb-2 text-sm font-semibold">حالة: لا توجد مصروفات منفذة</h2>
      <BudgetExecutionChart items={zeroPaid} currencyCode="YER" />
    </div>
    <div className="w-full max-w-[420px] rounded-lg border border-[var(--color-border-container)] bg-[var(--color-surface)] p-3">
      <h2 className="mb-2 text-sm font-semibold">حالة: مع مصروفات وتجاوز</h2>
      <BudgetExecutionChart items={withPaid} currencyCode="YER" />
    </div>
    <div className="w-[340px] rounded-lg border border-[var(--color-border-container)] bg-[var(--color-surface)] p-3">
      <h2 className="mb-2 text-sm font-semibold">حالة: عرض الجوال 340px</h2>
      <BudgetExecutionChart items={withPaid} currencyCode="YER" />
    </div>
  </div>
);

window.setTimeout(() => {
  const bars = Array.from(document.querySelectorAll('rect')).filter((rect) =>
    (rect.getAttribute('fill') ?? '').includes('chart-1')
  );
  const target = bars[1];
  if (target) {
    const rect = target.getBoundingClientRect();
    target.dispatchEvent(
      new MouseEvent('mouseover', {
        bubbles: true,
        clientX: rect.left + rect.width / 2,
        clientY: rect.top + rect.height / 2,
      })
    );
  }
}, 1200);
