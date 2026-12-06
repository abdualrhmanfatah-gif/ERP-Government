import { useState, type FormEvent } from 'react';
import { useNavigate } from 'react-router-dom';
import { Button } from '@/components/ui/Button';
import { Card } from '@/components/ui/Card';
import { DatePicker } from '@/components/ui/DatePicker';
import { Page } from '@/components/ui/Page';
import { Select } from '@/components/ui/Select';
import { Textarea } from '@/components/ui/Textarea';
import { getQueryErrorMessage } from '@/shared/api/query-error';
import { useActiveLocations } from '@/features/inventory/locations/hooks/useLocations';
import { useOrganizationalUnits } from '@/features/organization/hooks/useOrganizationalUnits';
import { fieldErrorsFrom } from '../../operations/shared/form-errors';
import { countTypeLabels, optionsFor } from '../../operations/shared/enums';
import { useStartCount } from '../hooks/useCounts';

const today = () => new Date().toISOString().slice(0, 10);

export function CountCreatePage() {
  const navigate = useNavigate();
  const start = useStartCount();
  const { data: locations } = useActiveLocations();
  const { data: departments } = useOrganizationalUnits();

  const [form, setForm] = useState({
    operationDate: today(),
    countType: 'Comprehensive',
    locationId: '',
    departmentId: '',
    notes: '',
  });
  const [touched, setTouched] = useState(false);
  const errors = fieldErrorsFrom(start.error);

  const set = (field: keyof typeof form, value: string) =>
    setForm((prev) => ({ ...prev, [field]: value }));

  const dateError = touched && !form.operationDate ? 'تاريخ العملية مطلوب' : undefined;

  const onSubmit = (event: FormEvent) => {
    event.preventDefault();
    setTouched(true);
    if (!form.operationDate) return;
    start.mutate(
      {
        operationDate: form.operationDate,
        countType: form.countType,
        locationId: form.locationId ? Number(form.locationId) : undefined,
        departmentId: form.departmentId ? Number(form.departmentId) : undefined,
        notes: form.notes || undefined,
      },
      { onSuccess: (id) => navigate(`/assets/counts/${id}`) },
    );
  };

  return (
    <Page
      title="جرد فعلي جديد"
      description="ابدأ الجرد لتوليد سطور الأصول المسجلة في النطاق المحدد."
      maxWidth="lg"
      onBack={() => navigate('/assets/counts')}
    >
      <form onSubmit={onSubmit} noValidate className="flex flex-col gap-4">
        <Card padding="md">
          <div className="grid grid-cols-1 gap-4 md:grid-cols-2">
            <DatePicker
              label="تاريخ العملية"
              value={form.operationDate}
              onChange={(value) => set('operationDate', value)}
              error={dateError ?? errors.operationDate}
              required
            />
            <Select
              label="نوع الجرد"
              value={form.countType}
              onChange={(event) => set('countType', event.target.value)}
              options={optionsFor(countTypeLabels)}
              error={errors.countType}
              required
            />
            <Select
              label="الموقع"
              value={form.locationId}
              onChange={(event) => set('locationId', event.target.value)}
              options={[
                { value: '', label: 'كل المواقع' },
                ...(locations ?? []).map((location) => ({
                  value: String(location.id),
                  label: `${location.code} — ${location.name}`,
                })),
              ]}
            />
            <Select
              label="الإدارة"
              value={form.departmentId}
              onChange={(event) => set('departmentId', event.target.value)}
              options={[
                { value: '', label: 'كل الإدارات' },
                ...(departments ?? []).map((department) => ({
                  value: String(department.id),
                  label: department.name,
                })),
              ]}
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

        {start.error ? (
          <p role="alert" className="text-body-sm text-[var(--color-error)]">
            {getQueryErrorMessage(start.error)}
          </p>
        ) : null}

        <div className="flex justify-end gap-2">
          <Button type="button" variant="ghost" onClick={() => navigate('/assets/counts')}>
            إلغاء
          </Button>
          <Button type="submit" variant="primary" loading={start.isPending}>
            بدء الجرد
          </Button>
        </div>
      </form>
    </Page>
  );
}
