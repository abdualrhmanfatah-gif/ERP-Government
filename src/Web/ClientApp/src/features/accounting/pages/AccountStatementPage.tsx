import { useEffect, useMemo, useState } from 'react';
import { useNavigate, useParams } from 'react-router-dom';
import { notify } from '@/features/notifications/notify';
import { ApiError } from '@/shared/api';
import { ReportExportActions } from '@/components/ReportExportActions';
import { Page, Card, DataGrid, EmptyState, ErrorState, MoneyDisplay, Select, Combobox, FilterBar } from '@/components/ui';
import type { DataGridColumn } from '@/components/ui/DataGrid';
import type { LedgerMovementLineDto } from '@/web-api-client';
import { useAccountDetail } from '../hooks/useAccountDetail';
import { useAccountsList } from '../hooks/useAccountsList';
import {
  selectDefaultFiscalYear,
  useLedgerMovement,
  useTrialBalanceFiscalYears,
} from '@/features/reporting/trial-balance-report/hooks/useTrialBalanceReport';
import { downloadLedgerMovementExport } from '@/features/reporting/trial-balance-report/shared/client';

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
  const [displayLevel, setDisplayLevel] = useState(3);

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
  } = useLedgerMovement(accountId, fiscalYearId, displayLevel);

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

  const [exporting, setExporting] = useState(false);

  async function handleExport(format: 'xlsx' | 'pdf') {
    if (!accountId || !fiscalYearId) return;
    setExporting(true);
    try {
      await downloadLedgerMovementExport({ accountId, fiscalYearId, displayLevel }, format);
      notify({ type: 'success', title: 'تم تصدير كشف الحساب بنجاح' });
    } catch (error) {
      notify({
        type: 'error',
        title: 'تعذر تصدير كشف الحساب',
        message: error instanceof ApiError ? error.message : 'حدث خطأ غير متوقع أثناء التصدير.',
      });
    } finally {
      setExporting(false);
    }
  }

  return (
    <Page
      title="كشف حساب تفصيلي"
      description={account ? `${account.code} — ${account.name}` : undefined}
      onBack={() => navigate(routeAccountId ? `/accounting/accounts/${routeAccountId}` : '/accounting/accounts')}
      loading={accountLoading || yearsLoading || (!routeAccountId && accountsLoading) || (movementLoading && !movement)}
      error={accountError ? 'تعذر تحميل بيانات الحساب' : undefined}
      onRetry={() => navigate('/accounting/accounts')}
      actions={
        <ReportExportActions
          disabled={!accountId || !fiscalYearId || !movement || exporting}
          onExport={handleExport}
        />
      }
      toolbar={(
        <FilterBar showLabel={false} className="w-full max-w-4xl">
          <div className="w-full sm:w-[300px]">
            <Combobox
              ariaLabel="الحساب"
              value={accountId ? String(accountId) : ''}
              onChange={(value) => setSelectedAccountId(value ? Number(value) : null)}
              placeholder="اختر الحساب"
              searchPlaceholder="بحث برقم أو اسم الحساب..."
              options={(
                routeAccountId !== null && account
                  ? [account]
                  : accounts
              ).map((item) => ({
                value: String(item.id),
                label: `${item.code} — ${item.name}`,
              }))}
              loading={accountsLoading || accountLoading}
              disabled={routeAccountId !== null}
              className="w-full"
            />
          </div>
          <div className="w-full sm:w-[200px]">
            <Select
              aria-label="السنة المالية"
              value={fiscalYearId ? String(fiscalYearId) : ''}
              onChange={(event) => setFiscalYearId(event.target.value ? Number(event.target.value) : null)}
              options={[{ value: '', label: 'اختر السنة المالية' }, ...(fiscalYears ?? []).map((year) => ({
                value: String(year.id ?? ''),
                label: year.name ?? String(year.yearNumber),
              }))]}
            />
          </div>
          <div className="w-full sm:w-[200px]">
            <Select
              aria-label="مستوى الحسابات"
              value={String(displayLevel)}
              onChange={(event) => setDisplayLevel(Number(event.target.value))}
              options={[
                { value: '1', label: 'المستوى الأول' },
                { value: '2', label: 'المستوى الثاني' },
                { value: '3', label: 'المستوى الثالث' },
              ]}
            />
          </div>
        </FilterBar>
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
