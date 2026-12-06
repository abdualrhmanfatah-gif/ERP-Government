import { useState, type FormEvent } from 'react';
import { useNavigate } from 'react-router-dom';
import { Button } from '@/components/ui/Button';
import { Card } from '@/components/ui/Card';
import { DatePicker } from '@/components/ui/DatePicker';
import { Input } from '@/components/ui/Input';
import { Page } from '@/components/ui/Page';
import { Select } from '@/components/ui/Select';
import { getQueryErrorMessage } from '@/shared/api/query-error';
import { useAssetGroupsList } from '../../../asset-groups/hooks/useAssetGroups';
import {
  accumulatedTreatmentLabels,
  measurementBasisLabels,
  optionsFor,
} from '../../../operations/shared/enums';
import { fieldErrorsFrom } from '../../../operations/shared/form-errors';
import { useCreateRevaluation } from '../hooks/useRevaluations';

const today = () => new Date().toISOString().slice(0, 10);

export function RevaluationCreatePage() {
  const navigate = useNavigate();
  const create = useCreateRevaluation();
  const { data: groups } = useAssetGroupsList({ isActive: true });

  const [form, setForm] = useState({
    assetGroupId: '',
    measurementBasis: 'FairValue',
    accumulatedAmountsTreatment: 'RestateGross',
    appraiserName: '',
    reportNumber: '',
    reportDate: today(),
    operationDate: today(),
  });
  const [touched, setTouched] = useState(false);
  const errors = fieldErrorsFrom(create.error);

  const set = (field: keyof typeof form, value: string) =>
    setForm((prev) => ({ ...prev, [field]: value }));

  const required = (value: string) => touched && !value;

  const onSubmit = (event: FormEvent) => {
    event.preventDefault();
    setTouched(true);
    if (
      !form.assetGroupId ||
      !form.appraiserName ||
      !form.reportNumber ||
      !form.reportDate ||
      !form.operationDate
    ) {
      return;
    }
    create.mutate(
      {
        assetGroupId: Number(form.assetGroupId),
        measurementBasis: form.measurementBasis,
        accumulatedAmountsTreatment: form.accumulatedAmountsTreatment,
        appraiserName: form.appraiserName,
        reportNumber: form.reportNumber,
        reportDate: form.reportDate,
        operationDate: form.operationDate,
      },
      { onSuccess: (id) => navigate(`/assets/revaluations/${id}`) },
    );
  };

  return (
    <Page
      title="إعادة تقييم جديدة"
      description="سجّل رأس إعادة التقييم ثم أضف سطور الأصول من شاشة التفاصيل."
      maxWidth="lg"
      onBack={() => navigate('/assets/revaluations')}
    >
      <form onSubmit={onSubmit} noValidate className="flex flex-col gap-4">
        <Card padding="md">
          <div className="grid grid-cols-1 gap-4 md:grid-cols-2">
            <Select
              label="مجموعة الأصول"
              value={form.assetGroupId}
              onChange={(event) => set('assetGroupId', event.target.value)}
              options={[
                { value: '', label: 'اختر المجموعة' },
                ...(groups ?? []).map((group) => ({
                  value: String(group.id),
                  label: `${group.code} — ${group.name}`,
                })),
              ]}
              error={required(form.assetGroupId) ? 'المجموعة مطلوبة' : errors.assetGroupId}
              required
            />
            <Select
              label="أساس القياس"
              value={form.measurementBasis}
              onChange={(event) => set('measurementBasis', event.target.value)}
              options={optionsFor(measurementBasisLabels)}
              error={errors.measurementBasis}
              required
            />
            <Select
              label="معالجة المجمعات"
              value={form.accumulatedAmountsTreatment}
              onChange={(event) => set('accumulatedAmountsTreatment', event.target.value)}
              options={optionsFor(accumulatedTreatmentLabels)}
              error={errors.accumulatedAmountsTreatment}
              required
            />
            <Input
              label="المُقيّم"
              value={form.appraiserName}
              onChange={(event) => set('appraiserName', event.target.value)}
              error={required(form.appraiserName) ? 'المُقيّم مطلوب' : errors.appraiserName}
              required
            />
            <Input
              label="رقم التقرير"
              value={form.reportNumber}
              onChange={(event) => set('reportNumber', event.target.value)}
              error={required(form.reportNumber) ? 'رقم التقرير مطلوب' : errors.reportNumber}
              required
            />
            <DatePicker
              label="تاريخ التقرير"
              value={form.reportDate}
              onChange={(value) => set('reportDate', value)}
              error={required(form.reportDate) ? 'تاريخ التقرير مطلوب' : errors.reportDate}
              required
            />
            <DatePicker
              label="تاريخ العملية"
              value={form.operationDate}
              onChange={(value) => set('operationDate', value)}
              error={required(form.operationDate) ? 'تاريخ العملية مطلوب' : errors.operationDate}
              required
            />
          </div>
        </Card>

        {create.error ? (
          <p role="alert" className="text-body-sm text-[var(--color-error)]">
            {getQueryErrorMessage(create.error)}
          </p>
        ) : null}

        <div className="flex justify-end gap-2">
          <Button type="button" variant="ghost" onClick={() => navigate('/assets/revaluations')}>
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
