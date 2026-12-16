import { useNavigate, useParams } from 'react-router-dom';
import { Card, DataGrid, EmptyState, ErrorState, MoneyDisplay, Page, Skeleton, StatusBadge } from '@/components/ui';
import type { DataGridColumn } from '@/components/ui/DataGrid';
import type { LedgerMovementLineDto } from '@/web-api-client';
import { getActiveStatusLabel } from '@/shared/constants/labels';
import { useFundDetail, useFundMovement } from '../hooks/useFunds';
import { fundCategoryLabels, fundTypeLabels } from '../../shared/types';

export default function FundDetailPage() {
  const { id } = useParams<{ id: string }>();
  const navigate = useNavigate();
  const fundId = Number(id);
  const { data: fund, isLoading: fundLoading, error: fundError } = useFundDetail(fundId);
  const { data: movement, isLoading: movementLoading, isError: movementError, refetch } =
    useFundMovement(fund?.id);
  const entries = movement?.entries ?? [];
  const totals = movement?.totals;
  const openingBalance = (totals?.finalBalance ?? 0) - (totals?.totalDebits ?? 0) + (totals?.totalCredits ?? 0);

  const columns: DataGridColumn<LedgerMovementLineDto>[] = [
    {
      header: 'التاريخ',
      cell: (row) => row.entryDate
        ? new Intl.DateTimeFormat('ar-YE', { dateStyle: 'medium' }).format(new Date(row.entryDate))
        : '—',
    },
    { header: 'رقم القيد', cell: (row) => <span dir="ltr" className="font-mono">{row.entryNumber}</span> },
    { header: 'البيان', cell: (row) => row.description || '—' },
    { header: 'مدين', align: 'right', cell: (row) => <MoneyDisplay value={row.debit ?? 0} /> },
    { header: 'دائن', align: 'right', cell: (row) => <MoneyDisplay value={row.credit ?? 0} /> },
    { header: 'الرصيد الجاري', align: 'right', cell: (row) => <MoneyDisplay value={row.runningBalance ?? 0} /> },
  ];

  return (
    <Page
      title={fund?.fundName ?? 'تفاصيل الصندوق'}
      description={fund ? `رقم الصندوق: ${fund.fundNumber}` : undefined}
      onBack={() => navigate('/budgeting/funds')}
      breadcrumbs={[{ label: 'صناديق الميزانية', path: '/budgeting/funds' }, { label: fund?.fundName ?? '' }]}
      loading={fundLoading}
      error={fundError || !fund && !fundLoading ? 'تعذر تحميل بيانات الصندوق' : undefined}
    >
      {fund && (
        <div className="space-y-5">
          <Card className="bg-[var(--color-surface-container-lowest)]">
            <div className="grid grid-cols-2 gap-x-6 gap-y-4 md:grid-cols-3 xl:grid-cols-5">
              <div>
                <span className="mb-1 block text-label-sm text-[var(--color-on-surface-variant)]">رقم الصندوق</span>
                <span dir="ltr" className="block font-mono text-body-md text-[var(--color-on-surface)]">{fund.fundNumber}</span>
              </div>
              <div>
                <span className="mb-1 block text-label-sm text-[var(--color-on-surface-variant)]">اسم الصندوق</span>
                <span className="block text-body-md text-[var(--color-on-surface)]">{fund.fundName}</span>
              </div>
              <div>
                <span className="mb-1 block text-label-sm text-[var(--color-on-surface-variant)]">النوع</span>
                <span className="block text-body-md text-[var(--color-on-surface)]">{fundTypeLabels[fund.fundType]}</span>
              </div>
              <div>
                <span className="mb-1 block text-label-sm text-[var(--color-on-surface-variant)]">الفئة</span>
                <span className="block text-body-md text-[var(--color-on-surface)]">{fundCategoryLabels[fund.fundCategory]}</span>
              </div>
              <div>
                <span className="mb-1 block text-label-sm text-[var(--color-on-surface-variant)]">حساب الصندوق</span>
                <span dir="ltr" className="block font-mono text-body-md text-[var(--color-on-surface)]">
                  {movement ? `${movement.accountCode} — ${movement.accountName}` : fund.fundAccountId}
                </span>
              </div>
              <div className="col-span-2 md:col-span-1">
                <span className="mb-1 block text-label-sm text-[var(--color-on-surface-variant)]">الحالة</span>
                <StatusBadge variant={fund.isActive ? 'active' : 'inactive'}>
                  {getActiveStatusLabel(fund.isActive)}
                </StatusBadge>
              </div>
              {fund.description && (
                <div className="col-span-2 md:col-span-3 xl:col-span-5">
                  <span className="mb-1 block text-label-sm text-[var(--color-on-surface-variant)]">الوصف</span>
                  <p className="text-body-md text-[var(--color-on-surface)]">{fund.description}</p>
                </div>
              )}
            </div>
          </Card>

          <section aria-labelledby="fund-movement-heading" className="space-y-3">
            <div className="flex flex-col gap-1 sm:flex-row sm:items-end sm:justify-between">
              <div>
                <h2 id="fund-movement-heading" className="text-headline-sm text-[var(--color-on-surface)]">حركة الصندوق</h2>
                <p className="text-body-sm text-[var(--color-on-surface-variant)]">
                  القيود المرحلة على حساب الصندوق في السنة المالية المفتوحة، أو الأحدث المتاحة
                </p>
              </div>
              {movement && (
                <span dir="ltr" className="font-mono text-label-md text-[var(--color-on-surface-variant)]">
                  {movement.accountCode} — {movement.accountName}
                </span>
              )}
            </div>

            {movementError ? (
              <ErrorState onRetry={() => refetch()} />
            ) : movementLoading ? (
              <div className="grid grid-cols-2 gap-3 xl:grid-cols-4">
                {Array.from({ length: 4 }, (_, index) => <Skeleton key={index} variant="card" className="h-24" />)}
              </div>
            ) : movement ? (
              <div className="space-y-4">
                <div className="grid grid-cols-2 gap-3 xl:grid-cols-4">
                  <Card padding="sm">
                    <span className="text-label-sm text-[var(--color-on-surface-variant)]">الرصيد الافتتاحي</span>
                    <div className="mt-1 text-headline-sm"><MoneyDisplay value={openingBalance} /></div>
                  </Card>
                  <Card padding="sm">
                    <span className="text-label-sm text-[var(--color-on-surface-variant)]">إجمالي المدين</span>
                    <div className="mt-1 text-headline-sm"><MoneyDisplay value={totals?.totalDebits ?? 0} /></div>
                  </Card>
                  <Card padding="sm">
                    <span className="text-label-sm text-[var(--color-on-surface-variant)]">إجمالي الدائن</span>
                    <div className="mt-1 text-headline-sm"><MoneyDisplay value={totals?.totalCredits ?? 0} /></div>
                  </Card>
                  <Card padding="sm">
                    <span className="text-label-sm text-[var(--color-on-surface-variant)]">الرصيد الختامي</span>
                    <div className="mt-1 text-headline-sm"><MoneyDisplay value={totals?.finalBalance ?? 0} /></div>
                  </Card>
                </div>

                {entries.length === 0 ? (
                  <EmptyState message="لا توجد قيود مرحلة على حساب الصندوق في السنة المالية المحددة" />
                ) : (
                  <DataGrid
                    columns={columns}
                    data={entries}
                    rowKey={(row) => row.journalEntryId}
                    emptyMessage="لا توجد حركات للصندوق"
                  />
                )}
              </div>
            ) : (
              <EmptyState message="لا تتوفر حركة للصندوق في السنة المالية المحددة" />
            )}
          </section>
        </div>
      )}
    </Page>
  );
}
