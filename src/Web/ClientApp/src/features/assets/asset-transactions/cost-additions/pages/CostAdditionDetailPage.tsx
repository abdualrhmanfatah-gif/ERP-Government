import { useState, type FormEvent } from 'react';
import { useParams } from 'react-router-dom';
import { Button } from '@/components/ui/Button';
import { Card, CardContent, CardHeader, CardTitle } from '@/components/ui/Card';
import { DatePicker } from '@/components/ui/DatePicker';
import { Input } from '@/components/ui/Input';
import { Page } from '@/components/ui/Page';
import { Select } from '@/components/ui/Select';
import { Combobox } from '@/components/ui/Combobox';
import { Textarea } from '@/components/ui/Textarea';
import { usePermission } from '@/shared/hooks/usePermission';
import { getQueryErrorMessage } from '@/shared/api/query-error';
import { formatCurrency, formatDate, formatNumber } from '@/shared/utils/formatters';
import { useAccountsList } from '@/features/accounting/hooks/useAccountsList';
import { useCurrenciesList } from '@/features/financial-settings/hooks/useCurrencies';
import { useAssetsList } from '../../../assets/hooks/useAssets';
import { OperationDetailShell } from '../../../operations/components/OperationDetailShell';
import { fieldErrorsFrom } from '../../../operations/shared/form-errors';
import type { CostAdditionDetailResponse } from '../../../operations/shared/types';
import { useCostAdditionDetail, useUpdateCostAddition } from '../hooks/useCostAdditions';

/** A draft header may be edited in place: one asset, one amount, one counter account. */
function CostAdditionEditCard({
  detail,
  onSaved,
}: {
  detail: CostAdditionDetailResponse;
  onSaved: () => void;
}) {
  const update = useUpdateCostAddition(detail.assetOperationId);
  const { data: assets } = useAssetsList({ status: 'Active', pageSize: 200 });
  const { data: currencies } = useCurrenciesList(true);
  const { data: accounts } = useAccountsList({ isActive: true, isPostable: true });

  const [form, setForm] = useState({
    assetId: String(detail.assetId),
    amount: String(detail.amount),
    currencyId: String(detail.currencyId),
    counterAccountId: String(detail.counterAccountId),
    documentNumber: detail.documentNumber ?? '',
    documentDate: detail.documentDate ?? '',
    operationDate: detail.operationDate,
    notes: detail.notes ?? '',
  });
  const [touched, setTouched] = useState(false);
  const errors = fieldErrorsFrom(update.error);

  const set = (field: keyof typeof form, value: string) =>
    setForm((prev) => ({ ...prev, [field]: value }));

  const required = (value: string) => touched && !value;
  const amountInvalid = touched && (!form.amount || Number(form.amount) <= 0);

  const onSubmit = (event: FormEvent) => {
    event.preventDefault();
    setTouched(true);
    if (
      !form.assetId ||
      !form.currencyId ||
      !form.counterAccountId ||
      !form.operationDate ||
      !form.amount ||
      Number(form.amount) <= 0
    ) {
      return;
    }
    update.mutate(
      {
        assetId: Number(form.assetId),
        amount: Number(form.amount),
        currencyId: Number(form.currencyId),
        counterAccountId: Number(form.counterAccountId),
        operationDate: form.operationDate,
        documentNumber: form.documentNumber.trim() || undefined,
        documentDate: form.documentDate || undefined,
        notes: form.notes.trim() || undefined,
        rowVersion: detail.rowVersion,
      },
      { onSuccess: onSaved },
    );
  };

  return (
    <Card padding="md">
      <CardHeader>
        <CardTitle>تعديل المسودة</CardTitle>
      </CardHeader>
      <CardContent>
        <form onSubmit={onSubmit} noValidate className="flex flex-col gap-3">
          <div className="grid grid-cols-1 gap-3 md:grid-cols-3">
            <Select
              label="الأصل"
              value={form.assetId}
              onChange={(event) => set('assetId', event.target.value)}
              options={[
                { value: '', label: 'اختر الأصل' },
                ...(assets?.items ?? []).map((asset) => ({
                  value: String(asset.id),
                  label: `${asset.code} — ${asset.name}`,
                })),
              ]}
              error={required(form.assetId) ? 'الأصل مطلوب' : errors.assetId}
              required
              className="md:col-span-2"
            />
            <Input
              label="المبلغ"
              type="number"
              min={0.01}
              step="0.01"
              value={form.amount}
              onChange={(event) => set('amount', event.target.value)}
              error={amountInvalid ? 'المبلغ مطلوب ويجب أن يكون أكبر من صفر' : errors.amount}
              required
              dir="ltr"
              className="tabular-nums"
            />
            <Select
              label="العملة"
              value={form.currencyId}
              onChange={(event) => set('currencyId', event.target.value)}
              options={[
                { value: '', label: 'اختر العملة' },
                ...(currencies ?? []).map((currency) => ({
                  value: String(currency.id),
                  label: `${currency.code} — ${currency.name}`,
                })),
              ]}
              error={required(form.currencyId) ? 'العملة مطلوبة' : errors.currencyId}
              required
            />
            <Combobox
              label="الحساب المقابل (دائن)"
              value={form.counterAccountId}
              onChange={(value) => set('counterAccountId', value)}
              placeholder="اختر الحساب"
              searchPlaceholder="بحث برقم أو اسم الحساب..."
              options={(accounts ?? []).map((account) => ({
                  value: String(account.id),
                  label: `${account.code} — ${account.name}`,
              }))}
              error={
                required(form.counterAccountId) ? 'الحساب المقابل مطلوب' : errors.counterAccountId
              }
              required
              className="md:col-span-2"
            />
            <Input
              label="رقم المستند"
              value={form.documentNumber}
              onChange={(event) => set('documentNumber', event.target.value)}
              error={errors.documentNumber}
              dir="ltr"
              className="tabular-nums"
            />
            <DatePicker
              label="تاريخ المستند"
              value={form.documentDate}
              onChange={(value) => set('documentDate', value)}
              error={errors.documentDate}
            />
            <DatePicker
              label="تاريخ العملية"
              value={form.operationDate}
              onChange={(value) => set('operationDate', value)}
              error={required(form.operationDate) ? 'تاريخ العملية مطلوب' : errors.operationDate}
              required
            />
            <div className="md:col-span-3">
              <Textarea
                label="ملاحظات"
                value={form.notes}
                onChange={(event) => set('notes', event.target.value)}
                error={errors.notes}
                rows={2}
              />
            </div>
          </div>
          {update.error ? (
            <p role="alert" className="text-body-sm text-[var(--color-error)]">
              {getQueryErrorMessage(update.error)}
            </p>
          ) : null}
          <div className="flex justify-end">
            <Button type="submit" variant="primary" size="sm" loading={update.isPending}>
              حفظ التعديلات
            </Button>
          </div>
        </form>
      </CardContent>
    </Card>
  );
}

export function CostAdditionDetailPage() {
  const { id } = useParams<{ id: string }>();
  const assetOperationId = Number(id);
  const { data, isLoading, error, refetch } = useCostAdditionDetail(assetOperationId);
  const prepare = usePermission('AssetCostAdditions.Prepare');

  if (isLoading && !data) return <Page title="تفاصيل إضافة التكلفة" loading>{null}</Page>;
  if (error || !data) {
    return (
      <Page
        title="تفاصيل إضافة التكلفة"
        error={error ? getQueryErrorMessage(error) : 'المستند غير موجود'}
        onRetry={() => refetch()}
      >
        <span />
      </Page>
    );
  }

  const editable = data.status === 'Draft' && prepare.hasPermission;

  return (
    <OperationDetailShell
      type="CostAddition"
      assetOperationId={assetOperationId}
      operationNumber={data.operationNumber}
      status={data.status}
      operationDate={formatDate(data.operationDate)}
      rowVersion={data.rowVersion}
      onChanged={() => refetch()}
      disabledReason={editable ? undefined : 'لا يمكن تعديل المستند في حالته الحالية.'}
      summaryFields={[
        { label: 'الأصل', value: `${data.assetCode} — ${data.assetName}` },
        { label: 'المجموعة', value: data.assetGroupName || '—' },
        {
          label: 'مبلغ الإضافة',
          value: `${formatCurrency(data.amount)} (${data.currencyName})`,
        },
        {
          label: 'المبلغ بالعملة الأساسية',
          value: data.amountBase != null ? formatCurrency(data.amountBase) : '—',
        },
        { label: 'سعر الصرف', value: data.exchangeRate != null ? formatNumber(data.exchangeRate) : '—' },
        {
          label: 'تاريخ سعر الصرف',
          value: data.exchangeRateDate ? formatDate(data.exchangeRateDate) : '—',
        },
        {
          label: 'الحساب المقابل',
          value: `${data.counterAccountCode} — ${data.counterAccountName}`,
        },
        { label: 'رقم المستند', value: data.documentNumber || '—' },
        { label: 'تاريخ المستند', value: data.documentDate ? formatDate(data.documentDate) : '—' },
        { label: 'ملاحظات', value: data.notes || '—', span: 'full' },
      ]}
    >
      {editable ? (
        <CostAdditionEditCard detail={data} onSaved={() => refetch()} />
      ) : (
        <Card padding="md">
          <p className="text-body-sm text-[var(--color-on-surface-variant)]">
            لا يمكن تعديل مستند أُرسل للمراجعة. يمكنك متابعة دورة حياته من أزرار الإجراءات أعلاه.
          </p>
        </Card>
      )}
    </OperationDetailShell>
  );
}
