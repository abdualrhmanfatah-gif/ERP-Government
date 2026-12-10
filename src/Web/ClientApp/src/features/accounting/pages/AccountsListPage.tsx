import { useState, useMemo } from 'react';
import { Plus } from 'lucide-react';
import { Page, Button, FilterBar, FilterSearch, FilterSelect, Dialog } from '@/components/ui';
import { AccountGrid } from '@/components/AccountingAccountGrid';
import { AccountForm } from '@/components/AccountingAccountForm';
import { useAccountsList } from '../hooks/useAccountsList';
import { useAccountGroups } from '../hooks/useAccountGroups';
import { useCreateAccount } from '../hooks/useCreateAccount';
import { usePermission } from '@/shared/hooks/usePermission';
import { PERMISSIONS } from '@/shared/constants/permissions';
import { notify } from '@/features/notifications/notify';
import { activeStatusLabels } from '@/shared/constants/labels';
import { getQueryErrorMessage } from '@/shared/api/query-error';
import type { AccountFormData } from '../shared/schemas';

export function AccountsListPage() {
  const [search, setSearch] = useState('');
  const [accountGroupId, setAccountGroupId] = useState<number | undefined>(undefined);
  const [isActive, setIsActive] = useState<boolean | undefined>(undefined);
  const [isPostable, setIsPostable] = useState<boolean | undefined>(undefined);
  const [showCreate, setShowCreate] = useState(false);

  const { data: accounts = [], isLoading, error, refetch } = useAccountsList({
    isActive,
    accountGroupId,
    isPostable,
  });
  const { data: groups = [] } = useAccountGroups();
  const createMut = useCreateAccount();
  const { hasPermission: canCreate } = usePermission(PERMISSIONS.Accounting.ChartOfAccounts.Create);

  const filtered = useMemo(() => {
    if (!search) return accounts;
    const s = search.toLowerCase();
    return accounts.filter((a) =>
      (a.code?.toLowerCase().includes(s)) || (a.name?.toLowerCase().includes(s))
    );
  }, [accounts, search]);

  const hasFilters = !!search || accountGroupId !== undefined || isActive !== undefined || isPostable !== undefined;

  const clearAll = () => {
    setSearch('');
    setAccountGroupId(undefined);
    setIsActive(undefined);
    setIsPostable(undefined);
  };

  const handleCreate = async (data: AccountFormData) => {
    try {
      await createMut.mutateAsync(data as Parameters<typeof createMut.mutateAsync>[0]);
      notify({ type: 'success', title: 'تم إنشاء الحساب بنجاح' });
      setShowCreate(false);
    } catch (e: unknown) {
      notify({ type: 'error', title: e instanceof Error ? e.message : 'فشل الإنشاء' });
      throw e;
    }
  };

  return (
    <Page
      title="دليل الحسابات"
      description="إدارة الحسابات المالية"
      actions={
        canCreate && (
          <Button variant="primary" size="sm" icon={<Plus size={16} />} onClick={() => setShowCreate(true)}>
            إنشاء حساب
          </Button>
        )
      }
      toolbar={
        <FilterBar hasFilters={hasFilters} onClear={clearAll}>
          <FilterSearch
            value={search}
            onChange={setSearch}
            placeholder="بحث بالرمز أو الاسم..."
            className="flex-1 min-w-48"
          />
          <FilterSelect
            label="المجموعة"
            value={accountGroupId !== undefined ? String(accountGroupId) : ''}
            onChange={(v) => setAccountGroupId(v ? Number(v) : undefined)}
            options={groups.map((g) => ({
              value: String(g.id),
              label: g.name ?? '',
            }))}
          />
          <FilterSelect
            label="الحالة"
            value={isActive === undefined ? '' : String(isActive)}
            onChange={(v) => setIsActive(v === '' ? undefined : v === 'true')}
            options={[
              { value: 'true', label: activeStatusLabels.active },
              { value: 'false', label: activeStatusLabels.inactive },
            ]}
          />
          <FilterSelect
            label="الترحيل"
            value={isPostable === undefined ? '' : String(isPostable)}
            onChange={(v) => setIsPostable(v === '' ? undefined : v === 'true')}
            options={[
              { value: 'true', label: 'قابل للترحيل' },
              { value: 'false', label: 'غير قابل للترحيل' },
            ]}
          />
        </FilterBar>
      }
    >
      <AccountGrid
        data={filtered}
        loading={isLoading}
        error={error ? getQueryErrorMessage(error) : undefined}
        onRetry={() => refetch()}
        emptyMessage={hasFilters ? 'لا توجد نتائج مطابقة لمعايير البحث' : 'لا توجد حسابات'}
      />

      <Dialog
        open={showCreate}
        onClose={() => setShowCreate(false)}
        title="إنشاء حساب جديد"
        size="lg"
      >
        {showCreate && (
          <AccountForm
            accountGroups={groups}
            parentAccounts={accounts}
            onSubmit={handleCreate}
            onSuccess={() => setShowCreate(false)}
            onCancel={() => setShowCreate(false)}
            loading={createMut.isPending}
          />
        )}
      </Dialog>
    </Page>
  );
}
