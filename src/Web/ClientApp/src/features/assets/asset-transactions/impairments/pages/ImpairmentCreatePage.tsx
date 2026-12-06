import { useState, type FormEvent } from 'react';
import { useNavigate } from 'react-router-dom';
import { Button } from '@/components/ui/Button';
import { Card } from '@/components/ui/Card';
import { DatePicker } from '@/components/ui/DatePicker';
import { Input } from '@/components/ui/Input';
import { Page } from '@/components/ui/Page';
import { Select } from '@/components/ui/Select';
import { getQueryErrorMessage } from '@/shared/api/query-error';
import {
  assessmentBasisLabels,
  impairmentActionLabels,
  optionsFor,
} from '../../../operations/shared/enums';
import { fieldErrorsFrom } from '../../../operations/shared/form-errors';
import { useCreateImpairment } from '../hooks/useImpairments';

const today = () => new Date().toISOString().slice(0, 10);

export function ImpairmentCreatePage() {
  const navigate = useNavigate();
  const create = useCreateImpairment();

  const [form, setForm] = useState({
    impairmentAction: 'Recognise',
    assessmentBasis: 'ValueInUse',
    assessorName: '',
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
      !form.assessorName ||
      !form.reportNumber ||
      !form.reportDate ||
      !form.operationDate
    ) {
      return;
    }
    create.mutate(
      {
        impairmentAction: form.impairmentAction,
        assessmentBasis: form.assessmentBasis,
        assessorName: form.assessorName,
        reportNumber: form.reportNumber,
        reportDate: form.reportDate,
        operationDate: form.operationDate,
      },
      { onSuccess: (id) => navigate(`/assets/impairments/${id}`) },
    );
  };

  return (
    <Page
      title="هبوط قيمة جديد"
      description="سجّل رأس هبوط القيمة ثم أضف سطور الأصول من شاشة التفاصيل."
      maxWidth="lg"
      onBack={() => navigate('/assets/impairments')}
    >
      <form onSubmit={onSubmit} noValidate className="flex flex-col gap-4">
        <Card padding="md">
          <div className="grid grid-cols-1 gap-4 md:grid-cols-2">
            <Select
              label="الإجراء"
              value={form.impairmentAction}
              onChange={(event) => set('impairmentAction', event.target.value)}
              options={optionsFor(impairmentActionLabels)}
              error={errors.impairmentAction}
              required
            />
            <Select
              label="أساس التقييم"
              value={form.assessmentBasis}
              onChange={(event) => set('assessmentBasis', event.target.value)}
              options={optionsFor(assessmentBasisLabels)}
              error={errors.assessmentBasis}
              required
            />
            <Input
              label="المُقيّم"
              value={form.assessorName}
              onChange={(event) => set('assessorName', event.target.value)}
              error={required(form.assessorName) ? 'المُقيّم مطلوب' : errors.assessorName}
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
          <Button type="button" variant="ghost" onClick={() => navigate('/assets/impairments')}>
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
