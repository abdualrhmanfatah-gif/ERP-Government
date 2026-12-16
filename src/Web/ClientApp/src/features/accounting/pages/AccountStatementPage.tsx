import { useEffect, useMemo, useState } from 'react';
import { useNavigate, useParams } from 'react-router-dom';
import { Page, Card, DataGrid, EmptyState, ErrorState, MoneyDisplay, Select } from '@/components/ui';
import type { DataGridColumn } from '@/components/ui/DataGrid';
import type { LedgerMovementLineDto } from '@/web-api-client';
import { useAccountDetail } from '../hooks/useAccountDetail';
import { useAccountsList } from '../hooks/useAccountsList';
import {
  selectDefaultFiscalYear,
  useLedgerMovement,
  useTrialBalanceFiscalYears,
} from '@/features/reporting/trial-balance-report/hooks/useTrialBalanceReport';

export function AccountStatementPage() {
  const { id } = useParams<{ id: string }>();
  const navigate = useNavigate();
  const parsedAccountId = Number(id);
  const routeAccountId = Number.isInteger(parsedAccountId) && parsedAccountId > 0 ? parsedAccountId : null;
  const [selectedAccountId, setSelectedAccountId] = useState<number | null>(null);
  const accountId = routeAccountId ?? selectedAccountId;
  const { data: account, isLoading: accountLoading, error: accountError } = useAccountDetail(accountId);
  const {
    data: accounts = [],
    isLoading: accountsLoading,
    isError: accountsError,
    refetch: refetchAccounts,
  } = useAccountsList({ isActive: true, isPostable: true }, routeAccountId === null);
  const { data: fiscalYears, isLoading: yearsLoading } = useTrialBalanceFiscalYears();
  const defaultFiscalYear = useMemo(() => selectDefaultFiscalYear(fiscalYears), [fiscalYears]);
  const [fiscalYearId, setFiscalYearId] = useState<number | null>(null);

  useEffect(() => {
    if (fiscalYearId === null && defaultFiscalYear?.id) {
      setFiscalYearId(defaultFiscalYear.id);
    }
  }, [defaultFiscalYear?.id, fiscalYearId]);

  const {
    data: movement,
    isLoading: movementLoading,
    isError: movementError,
    refetch,
  } = useLedgerMovement(accountId, fiscalYearId);

  const columns: DataGridColumn<LedgerMovementLineDto>[] = [
    {
      header: 'التاريخ',
      cell: (row) => row.entryDate
        ? new Intl.DateTimeFormat('ar-YE', { dateStyle: 'medium' }).format(new Date(row.entryDate))
        : '—',
    },
    { header: 'رقم القيد', cell: (row) => <span dir="ltr" className="font-mono">{row.entryNumber ?? '—'}</span> },
    { header: 'البيان', cell: (row) => row.description || '—' },
    { header: 'مدين', align: 'right', cell: (row) => <MoneyDisplay value={row.debit ?? 0} /> },
    { header: 'دائن', align: 'right', cell: (row) => <MoneyDisplay value={row.credit ?? 0} /> },
    { header: 'الرصيد الجاري', align: 'right', cell: (row) => <MoneyDisplay value={row.runningBalance ?? 0} /> },
  ];

  const entries = movement?.entries ?? [];
  const totals = movement?.totals;
  const openingBalance = (totals?.finalBalance ?? 0) - (totals?.totalDebits ?? 0) + (totals?.totalCredits ?? 0);

  return (
    <Page
      title="كشف حساب تفصيلي"
      description={account ? `${account.code} — ${account.name}` : undefined}
      onBack={() => navigate(routeAccountId ? `/accounting/accounts/${routeAccountId}` : '/accounting/accounts')}
      loading={accountLoading || yearsLoading || (!routeAccountId && accountsLoading) || (movementLoading && !movement)}
      error={accountError ? 'تعذر تحميل بيانات الحساب' : undefined}
      onRetry={() => navigate('/accounting/accounts')}
      toolbar={(
        <div className="flex flex-col sm:flex-row gap-3 max-w-2xl">
          {routeAccountId === null && (
            <Select
              label="الحساب"
              value={selectedAccountId ? String(selectedAccountId) : ''}
              onChange={(event) => setSelectedAccountId(event.target.value ? Number(event.target.value) : null)}
              options={[{ value: '', label: 'اختر الحساب' }, ...accounts.map((item) => ({
                value: String(item.id),
                label: `${item.code} — ${item.name}`,
              }))]}
              loading={accountsLoading}
            />
          )}
          <Select
            label="السنة المالية"
            value={fiscalYearId ? String(fiscalYearId) : ''}
            onChange={(event) => setFiscalYearId(event.target.value ? Number(event.target.value) : null)}
            options={[{ value: '', label: 'اختر السنة المالية' }, ...(fiscalYears ?? []).map((year) => ({
              value: String(year.id ?? ''),
              label: year.name ?? String(year.yearNumber),
            }))]}
          />
        </div>
      )}
    >
      {accountsError && routeAccountId === null ? (
        <ErrorState onRetry={() => refetchAccounts()} />
      ) : movementError ? (
        <ErrorState onRetry={() => refetch()} />
      ) : !accountId ? (
        <EmptyState message="اختر الحساب والسنة المالية لعرض كشف الحساب" />
      ) : !movement ? (
        <EmptyState message="اختر سنة مالية لعرض كشف الحساب" />
      ) : (
        <div className="space-y-4">
          <div className="grid grid-cols-1 sm:grid-cols-2 xl:grid-cols-4 gap-3">
            <Card padding="sm">
              <div className="text-label-sm text-[var(--color-on-surface-variant)]">الرصيد الافتتاحي</div>
              <div className="mt-1 text-headline-sm"><MoneyDisplay value={openingBalance} /></div>
            </Card>
            <Card padding="sm">
              <div className="text-label-sm text-[var(--color-on-surface-variant)]">إجمالي المدين</div>
              <div className="mt-1 text-headline-sm"><MoneyDisplay value={totals?.totalDebits ?? 0} /></div>
            </Card>
            <Card padding="sm">
              <div className="text-label-sm text-[var(--color-on-surface-variant)]">إجمالي الدائن</div>
              <div className="mt-1 text-headline-sm"><MoneyDisplay value={totals?.totalCredits ?? 0} /></div>
            </Card>
            <Card padding="sm">
              <div className="text-label-sm text-[var(--color-on-surface-variant)]">الرصيد الختامي</div>
              <div className="mt-1 text-headline-sm"><MoneyDisplay value={totals?.finalBalance ?? 0} /></div>
            </Card>
          </div>

          {entries.length === 0 ? (
            <EmptyState message="لا توجد حركات مرحّلة لهذا الحساب في السنة المالية المحددة" />
          ) : (
            <DataGrid
              columns={columns}
              data={entries}
              rowKey={(row) => row.journalEntryId ?? row.entryNumber ?? ''}
              emptyMessage="لا توجد حركات لهذا الحساب"
            />
          )}
        </div>
      )}
    </Page>
  );
}
