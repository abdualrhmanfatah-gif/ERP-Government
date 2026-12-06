import { useState, type FormEvent } from 'react';
import { useNavigate } from 'react-router-dom';
import { Button } from '@/components/ui/Button';
import { Card } from '@/components/ui/Card';
import { DataGrid } from '@/components/ui/DataGrid';
import { DatePicker } from '@/components/ui/DatePicker';
import { Page } from '@/components/ui/Page';
import { Select } from '@/components/ui/Select';
import { getQueryErrorMessage } from '@/shared/api/query-error';
import { formatCurrency } from '@/shared/utils/formatters';
import { useAssetGroupsList } from '../../asset-groups/hooks/useAssetGroups';
import {
  depreciationMethodLabels,
  labelFor,
  missedPeriodsPolicyLabels,
  optionsFor,
} from '../../operations/shared/enums';
import type { DepreciationPreviewResult } from '../../operations/shared/types';
import { usePreviewDepreciation, useRunDepreciation } from '../hooks/useDepreciation';

const today = () => new Date().toISOString().slice(0, 10);
const startOfMonth = () => `${today().slice(0, 8)}01`;

export function DepreciationRunPage() {
  const navigate = useNavigate();
  const preview = usePreviewDepreciation();
  const run = useRunDepreciation();
  const { data: groups } = useAssetGroupsList({ isActive: true });

  const [form, setForm] = useState({
    periodFrom: startOfMonth(),
    periodTo: today(),
    missedPeriodsPolicy: 'CurrentPeriodOnly',
    assetGroupId: '',
  });
  const [touched, setTouched] = useState(false);
  const [result, setResult] = useState<DepreciationPreviewResult | null>(null);

  const set = (field: keyof typeof form, value: string) => {
    setForm((prev) => ({ ...prev, [field]: value }));
    setResult(null);
  };

  const fromError = touched && !form.periodFrom ? 'بداية الفترة مطلوبة' : undefined;
  const toError = touched && !form.periodTo ? 'نهاية الفترة مطلوبة' : undefined;

  const buildBody = () => ({
    periodFrom: form.periodFrom,
    periodTo: form.periodTo,
    missedPeriodsPolicy: form.missedPeriodsPolicy || undefined,
    assetGroupId: form.assetGroupId ? Number(form.assetGroupId) : undefined,
  });

  const onPreview = (event: FormEvent) => {
    event.preventDefault();
    setTouched(true);
    if (!form.periodFrom || !form.periodTo) return;
    preview.mutate(buildBody(), { onSuccess: (data) => setResult(data) });
  };

  const onRun = () => {
    run.mutate(buildBody(), {
      onSuccess: (data) => navigate(`/assets/depreciation/${data.assetOperationId}`),
    });
  };

  return (
    <Page
      title="تشغيل الإهلاك"
      description="راجع المعاينة المحسوبة على الخادم قبل إنشاء مسودة التشغيل."
      maxWidth="full"
      onBack={() => navigate('/assets/depreciation')}
    >
      <form onSubmit={onPreview} noValidate className="flex flex-col gap-4">
        <Card padding="md">
          <div className="grid grid-cols-1 gap-4 md:grid-cols-4">
            <DatePicker
              label="من فترة"
              value={form.periodFrom}
              onChange={(value) => set('periodFrom', value)}
              error={fromError}
              required
            />
            <DatePicker
              label="إلى فترة"
              value={form.periodTo}
              onChange={(value) => set('periodTo', value)}
              error={toError}
              required
            />
            <Select
              label="سياسة الفترات الفائتة"
              value={form.missedPeriodsPolicy}
              onChange={(event) => set('missedPeriodsPolicy', event.target.value)}
              options={optionsFor(missedPeriodsPolicyLabels)}
            />
            <Select
              label="مجموعة الأصول"
              value={form.assetGroupId}
              onChange={(event) => set('assetGroupId', event.target.value)}
              options={[
                { value: '', label: 'كل المجموعات' },
                ...(groups ?? []).map((group) => ({
                  value: String(group.id),
                  label: `${group.code} — ${group.name}`,
                })),
              ]}
            />
          </div>
          <div className="mt-4 flex justify-end">
            <Button type="submit" variant="outline" loading={preview.isPending}>
              معاينة الإهلاك
            </Button>
          </div>
        </Card>
      </form>

      {preview.error ? (
        <p role="alert" className="text-body-sm text-[var(--color-error)]">
          {getQueryErrorMessage(preview.error)}
        </p>
      ) : null}

      {result ? (
        <Card padding="none">
          <div className="flex flex-wrap items-center justify-between gap-3 p-4">
            <p className="text-body-sm text-[var(--color-on-surface-variant)]">
              إجمالي السطور: {result.totalCount} — المستبعدة: {result.skippedCount}
            </p>
            <Button
              variant="primary"
              size="sm"
              onClick={onRun}
              loading={run.isPending}
              disabled={result.lines.length === 0}
            >
              تشغيل الإهلاك
            </Button>
          </div>
          <DataGrid
            data={result.lines}
            rowKey={(row) => row.assetId}
            emptyMessage="لا توجد سطور قابلة للإهلاك في هذه الفترة"
            columns={[
              { id: 'assetCode', accessorKey: 'assetCode', header: 'كود الأصل', width: 130 },
              { id: 'assetName', accessorKey: 'assetName', header: 'اسم الأصل' },
              {
                id: 'method',
                accessorKey: 'method',
                header: 'طريقة الإهلاك',
                cell: (row) => labelFor(depreciationMethodLabels, row.method),
              },
              {
                id: 'calculationFrom',
                accessorKey: 'calculationFrom',
                header: 'من',
                width: 110,
                cell: (row) => row.calculationFrom,
              },
              {
                id: 'calculationTo',
                accessorKey: 'calculationTo',
                header: 'إلى',
                width: 110,
                cell: (row) => row.calculationTo,
              },
              {
                id: 'carryingAmountBefore',
                header: 'القيمة الدفترية قبل',
                align: 'left',
                width: 170,
                cell: (row) => formatCurrency(row.carryingAmountBefore),
              },
              {
                id: 'residualValue',
                header: 'القيمة المتبقية',
                align: 'left',
                width: 150,
                cell: (row) => formatCurrency(row.residualValue),
              },
              {
                id: 'amount',
                header: 'مبلغ الإهلاك',
                align: 'left',
                width: 150,
                cell: (row) => formatCurrency(row.amount),
              },
            ]}
          />
        </Card>
      ) : null}

      {run.error ? (
        <p role="alert" className="text-body-sm text-[var(--color-error)]">
          {getQueryErrorMessage(run.error)}
        </p>
      ) : null}
    </Page>
  );
}
