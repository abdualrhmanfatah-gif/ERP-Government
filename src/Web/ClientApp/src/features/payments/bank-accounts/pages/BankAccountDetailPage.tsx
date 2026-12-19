import { useState } from 'react';
import { useParams, useNavigate } from 'react-router-dom';
import { useBankAccountDetail, useActivateBankAccount, useDeactivateBankAccount } from '../hooks/useBankAccounts';
import { bankAccountStatusLabels } from '../shared/types';
import { Page, Button, ConfirmDialog, MoneyDisplay, Badge, StatusBadge, DetailSection, Grid } from '@/components/ui';
import { DetailField } from '@/components/DetailField';

export default function BankAccountDetailPage() {
  const { id } = useParams<{ id: string }>();
  const navigate = useNavigate();
  const accountId = Number(id);

  const { data: account, isLoading } = useBankAccountDetail(accountId);
  const activateMutation = useActivateBankAccount();
  const deactivateMutation = useDeactivateBankAccount();
  const [showConfirm, setShowConfirm] = useState(false);

  const handleToggleActive = async () => {
    if (!account) return;
    try {
      if (account.isActive) {
        await deactivateMutation.mutateAsync({ id: accountId, cmd: {} });
      } else {
        await activateMutation.mutateAsync({ id: accountId, cmd: {} });
      }
      navigate(0);
    } catch {
      // error handled by mutation
    } finally {
      setShowConfirm(false);
    }
  };

  if (isLoading) return <Page title="جارٍ التحميل..." loading />;
  if (!account) return <Page title="لم يتم العثور على الحساب البنكي" />;

  const isActive = account.isActive ?? false;
  const pending = activateMutation.isPending || deactivateMutation.isPending;

  return (
    <Page
      title={`حساب بنكي — ${account.name}`}
      description={
        <span className="flex flex-wrap items-center gap-2">
          <StatusBadge variant={isActive ? 'active' : 'inactive'}>
            {isActive ? bankAccountStatusLabels.active : bankAccountStatusLabels.inactive}
          </StatusBadge>
          {account.isDefault && <Badge variant="primary">افتراضي</Badge>}
        </span>
      }
      actions={
        <Button
          variant={isActive ? 'destructive' : 'primary'}
          size="sm"
          onClick={() => setShowConfirm(true)}
          disabled={pending}
          loading={pending}
        >
          {isActive ? 'تعطيل' : 'تنشيط'}
        </Button>
      }
    >
      <Grid columns={{ base: 1, xl: 2 }} gap="md" align="start">
        <DetailSection title="البيانات الأساسية">
          <DetailField label="الاسم" value={account.name} />
          <DetailField label="البنك" value={account.bankName} />
          <DetailField label="رقم الحساب" value={account.accountNumber ? <span dir="ltr" className="font-mono">{account.accountNumber}</span> : undefined} />
          <DetailField label="IBAN" value={account.iban ? <span dir="ltr" className="font-mono">{account.iban}</span> : undefined} />
        </DetailSection>

        <DetailSection title="الفرع">
          <DetailField label="اسم الفرع" value={account.branchName} />
          <DetailField label="كود الفرع" value={account.branchCode ? <span dir="ltr" className="font-mono">{account.branchCode}</span> : undefined} />
          <DetailField label="SWIFT" value={account.swiftCode ? <span dir="ltr" className="font-mono">{account.swiftCode}</span> : undefined} />
        </DetailSection>

        <DetailSection title="البيانات المالية">
          <DetailField label="العملة" value={account.currencyId} />
          <DetailField label="الرصيد الحالي" value={<MoneyDisplay value={account.currentBalance ?? 0} />} />
          <DetailField label="الرصيد الافتتاحي" value={<MoneyDisplay value={account.openingBalance ?? 0} />} />
        </DetailSection>

        <DetailSection title="ضوابط">
          <DetailField label="الحد اليومي" value={<MoneyDisplay value={account.maxDailyLimit ?? 0} />} />
          <DetailField label="حد المعاملة" value={<MoneyDisplay value={account.maxTransactionLimit ?? 0} />} />
          <DetailField label="تتطلب موافقة مزدوجة" value={account.requiresDualApproval ? 'نعم' : 'لا'} />
          <DetailField label="آخر تسوية" value={account.lastReconciliationDate ? new Date(account.lastReconciliationDate).toLocaleDateString('ar-YE') : undefined} />
        </DetailSection>
      </Grid>

      <ConfirmDialog
        open={showConfirm}
        onClose={() => setShowConfirm(false)}
        onConfirm={handleToggleActive}
        title={isActive ? 'تعطيل الحساب البنكي' : 'تنشيط الحساب البنكي'}
        message={isActive ? 'هل أنت متأكد من تعطيل هذا الحساب البنكي؟ لا يمكن استخدامه في المعاملات الجديدة بعد التعطيل.' : 'هل أنت متأكد من تنشيط هذا الحساب البنكي؟'}
        confirmLabel="تأكيد"
        destructive={isActive}
        loading={pending}
      />
    </Page>
  );
}
