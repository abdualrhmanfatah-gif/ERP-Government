import { useState, type FormEvent } from 'react';
import { useNavigate } from 'react-router-dom';
import { Button } from '@/components/ui/Button';
import { Card } from '@/components/ui/Card';
import { DatePicker } from '@/components/ui/DatePicker';
import { Input } from '@/components/ui/Input';
import { Page } from '@/components/ui/Page';
import { Select } from '@/components/ui/Select';
import { Textarea } from '@/components/ui/Textarea';
import { getQueryErrorMessage } from '@/shared/api/query-error';
import { useActiveLocations } from '@/features/inventory/locations/hooks/useLocations';
import { useEmployees } from '@/features/organization/hooks/useEmployees';
import { usePartiesList } from '@/features/parties/hooks/useParties';
import { fieldErrorsFrom } from '../../operations/shared/form-errors';
import { optionsFor, receiptSourceLabels } from '../../operations/shared/enums';
import { useCreateReceipt } from '../hooks/useReceipts';

const today = () => new Date().toISOString().slice(0, 10);

export function ReceiptCreatePage() {
  const navigate = useNavigate();
  const create = useCreateReceipt();
  const { data: locations } = useActiveLocations();
  const { data: employees } = useEmployees();
  const { data: parties } = usePartiesList({ isActive: true });

  const [form, setForm] = useState({
    operationDate: today(),
    sourceType: 'DirectAcquisition',
    locationId: '',
    receivedByEmployeeId: '',
    sourcePartyId: '',
    handoverReference: '',
    notes: '',
  });
  const [touched, setTouched] = useState(false);
  const errors = fieldErrorsFrom(create.error);

  const set = (field: keyof typeof form, value: string) =>
    setForm((prev) => ({ ...prev, [field]: value }));

  const localErrors = {
    locationId: touched && !form.locationId ? 'الموقع مطلوب' : undefined,
    receivedByEmployeeId:
      touched && !form.receivedByEmployeeId ? 'المستلم مطلوب' : undefined,
    operationDate: touched && !form.operationDate ? 'تاريخ العملية مطلوب' : undefined,
  };

  const onSubmit = (event: FormEvent) => {
    event.preventDefault();
    setTouched(true);
    if (!form.operationDate || !form.locationId || !form.receivedByEmployeeId) return;
    create.mutate(
      {
        operationDate: form.operationDate,
        sourceType: form.sourceType,
        locationId: Number(form.locationId),
        receivedByEmployeeId: Number(form.receivedByEmployeeId),
        sourcePartyId: form.sourcePartyId ? Number(form.sourcePartyId) : undefined,
        handoverReference: form.handoverReference || undefined,
        notes: form.notes || undefined,
      },
      {
        onSuccess: (id) => navigate(`/assets/receipts/${id}`),
      },
    );
  };

  return (
    <Page
      title="إيصال استلام جديد"
      description="سجّل رأس الإيصال ثم أضف السطور من شاشة التفاصيل."
      maxWidth="lg"
      onBack={() => navigate('/assets/receipts')}
    >
      <form onSubmit={onSubmit} noValidate className="flex flex-col gap-4">
        <Card padding="md">
          <div className="grid grid-cols-1 gap-4 md:grid-cols-2">
            <DatePicker
              label="تاريخ العملية"
              value={form.operationDate}
              onChange={(value) => set('operationDate', value)}
              error={localErrors.operationDate ?? errors.operationDate}
              required
            />
            <Select
              label="المصدر"
              value={form.sourceType}
              onChange={(event) => set('sourceType', event.target.value)}
              options={optionsFor(receiptSourceLabels)}
              error={errors.sourceType}
              required
            />
            <Select
              label="الموقع"
              value={form.locationId}
              onChange={(event) => set('locationId', event.target.value)}
              options={[
                { value: '', label: 'اختر الموقع' },
                ...(locations ?? []).map((location) => ({
                  value: String(location.id),
                  label: `${location.code} — ${location.name}`,
                })),
              ]}
              error={localErrors.locationId ?? errors.locationId}
              required
            />
            <Select
              label="المستلم"
              value={form.receivedByEmployeeId}
              onChange={(event) => set('receivedByEmployeeId', event.target.value)}
              options={[
                { value: '', label: 'اختر المستلم' },
                ...(employees ?? []).map((employee) => ({
                  value: String(employee.id),
                  label: employee.name,
                })),
              ]}
              error={localErrors.receivedByEmployeeId ?? errors.receivedByEmployeeId}
              required
            />
            <Select
              label="المورد"
              value={form.sourcePartyId}
              onChange={(event) => set('sourcePartyId', event.target.value)}
              options={[
                { value: '', label: 'بدون مورد' },
                ...(parties ?? []).map((party) => ({
                  value: String(party.id),
                  label: `${party.partyCode} — ${party.nameAr}`,
                })),
              ]}
              error={errors.sourcePartyId}
            />
            <Input
              label="مرجع التسليم"
              value={form.handoverReference}
              onChange={(event) => set('handoverReference', event.target.value)}
              error={errors.handoverReference}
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
          <Button type="button" variant="ghost" onClick={() => navigate('/assets/receipts')}>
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
