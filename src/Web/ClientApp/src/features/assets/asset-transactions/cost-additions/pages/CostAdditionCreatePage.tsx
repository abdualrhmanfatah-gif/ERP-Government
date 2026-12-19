import { useState, type FormEvent } from 'react';
import { useNavigate } from 'react-router-dom';
import { Button } from '@/components/ui/Button';
import { Card } from '@/components/ui/Card';
import { DatePicker } from '@/components/ui/DatePicker';
import { Input } from '@/components/ui/Input';
import { Page } from '@/components/ui/Page';
import { Select } from '@/components/ui/Select';
import { Combobox } from '@/components/ui/Combobox';
import { Textarea } from '@/components/ui/Textarea';
import { getQueryErrorMessage } from '@/shared/api/query-error';
import { useAccountsList } from '@/features/accounting/hooks/useAccountsList';
import { useCurrenciesList } from '@/features/financial-settings/hooks/useCurrencies';
import { useAssetsList } from '../../../assets/hooks/useAssets';
import { fieldErrorsFrom } from '../../../operations/shared/form-errors';
import { useCreateCostAddition } from '../hooks/useCostAdditions';

const today = () => new Date().toISOString().slice(0, 10);

export function CostAdditionCreatePage() {
  const navigate = useNavigate();
  const create = useCreateCostAddition();
  const { data: assets } = useAssetsList({ status: 'Active', pageSize: 200 });
  const { data: currencies } = useCurrenciesList(true);
  const { data: accounts } = useAccountsList({ isActive: true, isPostable: true });

  const [form, setForm] = useState({
    assetId: '',
    amount: '',
    currencyId: '',
    counterAccountId: '',
    documentNumber: '',
    documentDate: '',
    operationDate: today(),
    notes: '',
  });
  const [touched, setTouched] = useState(false);
  const errors = fieldErrorsFrom(create.error);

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
    create.mutate(
      {
        assetId: Number(form.assetId),
        amount: Number(form.amount),
        currencyId: Number(form.currencyId),
        counterAccountId: Number(form.counterAccountId),
        documentNumber: form.documentNumber.trim() || undefined,
        documentDate: form.documentDate || undefined,
        operationDate: form.operationDate,
        notes: form.notes.trim() || undefined,
      },
      { onSuccess: (id) => navigate(`/assets/cost-additions/${id}`) },
    );
  };

  return (
    <Page
      title="إضافة تكلفة جديدة"
      description="أضف مبلغاً إلى تكلفة أصل واحد، ثم أتمم دورة الاعتماد والتنفيذ من شاشة التفاصيل."
      maxWidth="lg"
      onBack={() => navigate('/assets/cost-additions')}
    >
      <form onSubmit={onSubmit} noValidate className="flex flex-col gap-4">
        <Card padding="md">
          <div className="grid grid-cols-1 gap-4 md:grid-cols-2 lg:grid-cols-3">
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
              className="lg:col-span-2"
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
            <div className="md:col-span-2 lg:col-span-3">
              <Textarea
                label="ملاحظات"
                value={form.notes}
                onChange={(event) => set('notes', event.target.value)}
                error={errors.notes}
                rows={2}
              />
            </div>
          </div>
        </Card>

        {create.error ? (
          <p role="alert" className="text-body-sm text-[var(--color-error)]">
            {getQueryErrorMessage(create.error)}
          </p>
        ) : null}

        <div className="flex justify-end gap-2">
          <Button
            type="button"
            variant="ghost"
            onClick={() => navigate('/assets/cost-additions')}
          >
            إلغاء
          </Button>
          <Button type="submit" variant="primary" loading={create.isPending}>
            حفظ المسودة
          </Button>
        </div>
      </form>
    </Page>
  );
}
