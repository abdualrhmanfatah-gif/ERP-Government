import { useState, type FormEvent } from 'react';
import { useNavigate, useSearchParams } from 'react-router-dom';
import { Button } from '@/components/ui/Button';
import { Card } from '@/components/ui/Card';
import { DatePicker } from '@/components/ui/DatePicker';
import { Input } from '@/components/ui/Input';
import { Page } from '@/components/ui/Page';
import { Select } from '@/components/ui/Select';
import { Combobox } from '@/components/ui/Combobox';
import { Textarea } from '@/components/ui/Textarea';
import { getQueryErrorMessage } from '@/shared/api/query-error';
import { ACCOUNT_CODES } from '@/shared/constants/accounts';
import { useAccountsList } from '@/features/accounting/hooks/useAccountsList';
import {
  optionsFor,
  registrationSourceSelectionLabels,
} from '../../operations/shared/enums';
import { fieldErrorsFrom } from '../../operations/shared/form-errors';
import { useCreateRegistration } from '../hooks/useRegistrations';

const today = () => new Date().toISOString().slice(0, 10);

export function RegistrationCreatePage() {
  const navigate = useNavigate();
  const [searchParams] = useSearchParams();
  const presetAssetId = searchParams.get('assetId');
  const create = useCreateRegistration();
  const { data: accounts } = useAccountsList({ isActive: true, isPostable: true });
  const openingAccount = (accounts ?? []).find((account) => account.code === ACCOUNT_CODES.GOVERNMENT_CONTRIBUTION);

  const [form, setForm] = useState({
    operationDate: today(),
    sourceType: 'Direct',
    counterAccountId: '',
    documentNumber: '',
    notes: '',
  });
  const [touched, setTouched] = useState(false);
  const errors = fieldErrorsFrom(create.error);

  const set = (field: keyof typeof form, value: string) =>
    setForm((prev) => ({ ...prev, [field]: value }));

  const operationDateError = touched && !form.operationDate ? 'تاريخ العملية مطلوب' : undefined;
  const counterAccountError =
    touched && !form.counterAccountId
      ? 'الحساب المقابل مطلوب لعملية التسجيل'
      : undefined;
  const documentNumberError =
    touched && form.sourceType === 'Direct' && !form.documentNumber
      ? 'التسجيل المباشر يتطلب مرجع مستند مبرِّر'
      : undefined;

  const onSubmit = (event: FormEvent) => {
    event.preventDefault();
    setTouched(true);
    if (!form.operationDate) return;
    if (!form.counterAccountId) return;
    if (form.sourceType === 'Direct' && !form.documentNumber) return;
    create.mutate(
      {
        operationDate: form.operationDate,
        sourceType: form.sourceType,
        counterAccountId: Number(form.counterAccountId),
        documentNumber: form.documentNumber || undefined,
        notes: form.notes || undefined,
      },
      {
        onSuccess: (id) =>
          navigate(presetAssetId ? `/assets/registrations/${id}?assetId=${presetAssetId}` : `/assets/registrations/${id}`),
      },
    );
  };

  return (
    <Page
      title="تسجيل أصول جديد"
      description="سجّل رأس المستند ثم أضف سطور الأصول من شاشة التفاصيل."
      maxWidth="lg"
      onBack={() => navigate('/assets/registrations')}
    >
      <form onSubmit={onSubmit} noValidate className="flex flex-col gap-4">
        <Card padding="md">
          <div className="grid grid-cols-1 gap-4 md:grid-cols-2">
            <DatePicker
              label="تاريخ العملية"
              value={form.operationDate}
              onChange={(value) => set('operationDate', value)}
              error={operationDateError ?? errors.operationDate}
              required
            />
            <Select
              label="المصدر"
              value={form.sourceType}
              onChange={(event) => {
                const next = event.target.value;
                set('sourceType', next);
                if (next === 'OpeningBalance' && openingAccount) {
                  set('counterAccountId', String(openingAccount.id));
                } else if (next !== 'OpeningBalance') {
                  set('counterAccountId', '');
                }
              }}
              options={optionsFor(registrationSourceSelectionLabels)}
              error={errors.sourceType}
              required
            />
            <Combobox
              label="الحساب المقابل"
              value={form.counterAccountId}
              onChange={(value) => set('counterAccountId', value)}
              placeholder="اختر الحساب..."
              searchPlaceholder="بحث برقم أو اسم الحساب..."
              options={(accounts ?? []).map((account) => ({
                value: String(account.id),
                label: `${account.code} — ${account.nameAr ?? account.name ?? ''}`,
              }))}
              error={errors.counterAccountId ?? counterAccountError}
              required
            />
            <Input
              label="رقم المستند"
              value={form.documentNumber}
              onChange={(event) => set('documentNumber', event.target.value)}
              error={errors.documentNumber ?? documentNumberError}
              required={form.sourceType === 'Direct'}
            />
          </div>
          <div className="mt-4">
            <Textarea
              label="ملاحظات"
              value={form.notes}
              onChange={(event) => set('notes', event.target.value)}
              error={errors.notes}
            />
          </div>
        </Card>

        {create.error ? (
          <p role="alert" className="text-body-sm text-[var(--color-error)]">
            {getQueryErrorMessage(create.error)}
          </p>
        ) : null}

        <div className="flex justify-end gap-2">
          <Button type="button" variant="ghost" onClick={() => navigate('/assets/registrations')}>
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
