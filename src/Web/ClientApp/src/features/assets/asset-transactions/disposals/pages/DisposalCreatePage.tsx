import { useState, type FormEvent } from 'react';
import { useNavigate } from 'react-router-dom';
import { Plus, Trash2 } from 'lucide-react';
import { Button } from '@/components/ui/Button';
import { Card } from '@/components/ui/Card';
import { DatePicker } from '@/components/ui/DatePicker';
import { Input } from '@/components/ui/Input';
import { Page } from '@/components/ui/Page';
import { Select } from '@/components/ui/Select';
import { Textarea } from '@/components/ui/Textarea';
import { getQueryErrorMessage } from '@/shared/api/query-error';
import { useCurrenciesList } from '@/features/accounting/hooks/useCurrenciesList';
import { usePartiesList } from '@/features/parties/hooks/useParties';
import { useAssetsList } from '../../../assets/hooks/useAssets';
import { fieldErrorsFrom } from '../../../operations/shared/form-errors';
import { disposalMethodLabels, optionsFor } from '../../../operations/shared/enums';
import { useCreateDisposal } from '../hooks/useDisposals';

interface LineRow {
  assetId: string;
  disposalMethod: string;
  saleProceeds: string;
  saleCurrencyId: string;
  exchangeRateToBase: string;
  disposalCostBase: string;
  recipientPartyId: string;
  exclusionDocumentReference: string;
  notes: string;
}

const emptyRow = (): LineRow => ({
  assetId: '',
  disposalMethod: 'Sale',
  saleProceeds: '',
  saleCurrencyId: '',
  exchangeRateToBase: '',
  disposalCostBase: '0',
  recipientPartyId: '',
  exclusionDocumentReference: '',
  notes: '',
});

const today = () => new Date().toISOString().slice(0, 10);

export function DisposalCreatePage() {
  const navigate = useNavigate();
  const create = useCreateDisposal();
  const { data: assets } = useAssetsList({ pageSize: 200 });
  const { data: currencies } = useCurrenciesList(true);
  const { data: parties } = usePartiesList({ isActive: true });

  const [form, setForm] = useState({
    decisionReference: '',
    operationDate: today(),
    reason: '',
    notes: '',
  });
  const [rows, setRows] = useState<LineRow[]>([emptyRow()]);
  const [touched, setTouched] = useState(false);
  const errors = fieldErrorsFrom(create.error);

  const set = (field: keyof typeof form, value: string) =>
    setForm((prev) => ({ ...prev, [field]: value }));

  const setRow = (index: number, patch: Partial<LineRow>) =>
    setRows((prev) => prev.map((row, i) => (i === index ? { ...row, ...patch } : row)));

  const decisionError =
    touched && !form.decisionReference ? 'مرجع القرار مطلوب' : undefined;
  const dateError = touched && !form.operationDate ? 'تاريخ العملية مطلوب' : undefined;
  const missingAsset = touched && rows.some((row) => !row.assetId);

  const onSubmit = (event: FormEvent) => {
    event.preventDefault();
    setTouched(true);
    if (!form.decisionReference || !form.operationDate || rows.some((row) => !row.assetId)) {
      return;
    }
    create.mutate(
      {
        decisionReference: form.decisionReference,
        operationDate: form.operationDate,
        reason: form.reason || undefined,
        notes: form.notes || undefined,
        lines: rows.map((row) => ({
          assetId: Number(row.assetId),
          disposalMethod: row.disposalMethod,
          saleProceeds: row.saleProceeds ? Number(row.saleProceeds) : undefined,
          saleCurrencyId: row.saleCurrencyId ? Number(row.saleCurrencyId) : undefined,
          exchangeRateToBase: row.exchangeRateToBase ? Number(row.exchangeRateToBase) : undefined,
          disposalCostBase: row.disposalCostBase ? Number(row.disposalCostBase) : 0,
          recipientPartyId: row.recipientPartyId ? Number(row.recipientPartyId) : undefined,
          exclusionDocumentReference: row.exclusionDocumentReference || undefined,
          notes: row.notes || undefined,
        })),
      },
      { onSuccess: (id) => navigate(`/assets/disposals/${id}`) },
    );
  };

  return (
    <Page
      title="استبعاد أصول جديد"
      description="سجّل قرار الاستبعاد وسطور الأصول المستبعدة."
      maxWidth="full"
      onBack={() => navigate('/assets/disposals')}
    >
      <form onSubmit={onSubmit} noValidate className="flex flex-col gap-4">
        <Card padding="md">
          <div className="grid grid-cols-1 gap-4 md:grid-cols-2">
            <Input
              label="مرجع القرار"
              value={form.decisionReference}
              onChange={(event) => set('decisionReference', event.target.value)}
              error={decisionError ?? errors.decisionReference}
              required
            />
            <DatePicker
              label="تاريخ العملية"
              value={form.operationDate}
              onChange={(value) => set('operationDate', value)}
              error={dateError ?? errors.operationDate}
              required
            />
            <Input
              label="السبب"
              value={form.reason}
              onChange={(event) => set('reason', event.target.value)}
              error={errors.reason}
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

        <Card padding="md">
          <div className="mb-3 flex items-center justify-between">
            <h2 className="text-title-sm text-[var(--color-on-surface)]">سطور الاستبعاد</h2>
            <Button
              type="button"
              variant="outline"
              size="sm"
              icon={<Plus size={16} />}
              onClick={() => setRows((prev) => [...prev, emptyRow()])}
            >
              إضافة سطر
            </Button>
          </div>
          <div className="flex flex-col gap-4">
            {rows.map((row, index) => (
              <div
                key={index}
                className="grid grid-cols-1 gap-3 border-b border-[var(--color-outline-variant)] pb-4 last:border-b-0 md:grid-cols-4"
              >
                <Select
                  label="الأصل"
                  value={row.assetId}
                  onChange={(event) => setRow(index, { assetId: event.target.value })}
                  options={[
                    { value: '', label: 'اختر الأصل' },
                    ...(assets?.items ?? []).map((asset) => ({
                      value: String(asset.id),
                      label: `${asset.code} — ${asset.name}`,
                    })),
                  ]}
                  error={touched && !row.assetId ? 'الأصل مطلوب' : undefined}
                  required
                />
                <Select
                  label="طريقة الاستبعاد"
                  value={row.disposalMethod}
                  onChange={(event) => setRow(index, { disposalMethod: event.target.value })}
                  options={optionsFor(disposalMethodLabels)}
                  required
                />
                <Input
                  label="متحصلات البيع"
                  type="number"
                  step="0.01"
                  value={row.saleProceeds}
                  onChange={(event) => setRow(index, { saleProceeds: event.target.value })}
                />
                <Select
                  label="عملة البيع"
                  value={row.saleCurrencyId}
                  onChange={(event) => setRow(index, { saleCurrencyId: event.target.value })}
                  options={[
                    { value: '', label: 'بدون عملة' },
                    ...(currencies ?? []).map((currency) => ({
                      value: String(currency.id),
                      label: `${currency.code} — ${currency.name}`,
                    })),
                  ]}
                />
                <Input
                  label="سعر الصرف"
                  type="number"
                  step="0.000001"
                  value={row.exchangeRateToBase}
                  onChange={(event) => setRow(index, { exchangeRateToBase: event.target.value })}
                />
                <Input
                  label="تكلفة الاستبعاد"
                  type="number"
                  step="0.01"
                  value={row.disposalCostBase}
                  onChange={(event) => setRow(index, { disposalCostBase: event.target.value })}
                />
                <Select
                  label="الجهة المستلمة"
                  value={row.recipientPartyId}
                  onChange={(event) => setRow(index, { recipientPartyId: event.target.value })}
                  options={[
                    { value: '', label: 'بدون جهة' },
                    ...(parties ?? []).map((party) => ({
                      value: String(party.id),
                      label: `${party.partyCode} — ${party.nameAr}`,
                    })),
                  ]}
                />
                <Input
                  label="مستند الإخراج"
                  value={row.exclusionDocumentReference}
                  onChange={(event) =>
                    setRow(index, { exclusionDocumentReference: event.target.value })
                  }
                />
                <div className="flex items-end gap-2 md:col-span-2">
                  <Input
                    label="ملاحظات السطر"
                    value={row.notes}
                    onChange={(event) => setRow(index, { notes: event.target.value })}
                    className="flex-1"
                  />
                  <Button
                    type="button"
                    variant="ghost"
                    size="sm"
                    aria-label="حذف السطر"
                    icon={<Trash2 size={16} />}
                    disabled={rows.length === 1}
                    onClick={() => setRows((prev) => prev.filter((_, i) => i !== index))}
                  />
                </div>
              </div>
            ))}
          </div>
          {missingAsset ? (
            <p role="alert" className="mt-2 text-body-sm text-[var(--color-error)]">
              كل سطر يحتاج أصلاً.
            </p>
          ) : null}
        </Card>

        {create.error ? (
          <p role="alert" className="text-body-sm text-[var(--color-error)]">
            {getQueryErrorMessage(create.error)}
          </p>
        ) : null}

        <div className="flex justify-end gap-2">
          <Button type="button" variant="ghost" onClick={() => navigate('/assets/disposals')}>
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
