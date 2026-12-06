import { useState, type FormEvent } from 'react';
import { useParams } from 'react-router-dom';
import { Button } from '@/components/ui/Button';
import { Card, CardContent, CardHeader, CardTitle } from '@/components/ui/Card';
import { DataGrid } from '@/components/ui/DataGrid';
import { Input } from '@/components/ui/Input';
import { Page } from '@/components/ui/Page';
import { Select } from '@/components/ui/Select';
import { usePermission } from '@/shared/hooks/usePermission';
import { getQueryErrorMessage } from '@/shared/api/query-error';
import { formatCurrency, formatDate } from '@/shared/utils/formatters';
import { useAssetsList } from '../../../assets/hooks/useAssets';
import { OperationDetailShell } from '../../../operations/components/OperationDetailShell';
import {
  accumulatedTreatmentLabels,
  labelFor,
  measurementBasisLabels,
} from '../../../operations/shared/enums';
import type { RevaluationLineResponse } from '../../../operations/shared/types';
import { useAddRevaluationLine, useRevaluationDetail } from '../hooks/useRevaluations';

const emptyLine = {
  assetId: '',
  newGrossAmount: '',
  newAccumulatedDepreciation: '0',
  newAccumulatedImpairment: '0',
  newBookValue: '',
  notes: '',
};

export function RevaluationDetailPage() {
  const { id } = useParams<{ id: string }>();
  const assetOperationId = Number(id);
  const [linePage, setLinePage] = useState(1);
  const { data, isLoading, error, refetch } = useRevaluationDetail(assetOperationId, linePage);
  const addLine = useAddRevaluationLine(assetOperationId);
  const prepare = usePermission('AssetRevaluations.Prepare');
  const { data: assets } = useAssetsList({ pageSize: 200 });

  const [line, setLine] = useState(emptyLine);
  const [touched, setTouched] = useState(false);

  if (isLoading && !data) return <Page title="تفاصيل إعادة التقييم" loading />;
  if (error || !data) {
    return (
      <Page
        title="تفاصيل إعادة التقييم"
        error={error ? getQueryErrorMessage(error) : 'المستند غير موجود'}
        onRetry={() => refetch()}
      >
        <span />
      </Page>
    );
  }

  const revaluation = data.revaluation;
  const editable = revaluation.status === 'Draft' && prepare.hasPermission;

  const set = (field: keyof typeof line, value: string) =>
    setLine((prev) => ({ ...prev, [field]: value }));

  const assetError = touched && !line.assetId ? 'الأصل مطلوب' : undefined;
  const grossError = touched && !line.newGrossAmount ? 'القيمة الإجمالية مطلوبة' : undefined;
  const bookError = touched && !line.newBookValue ? 'القيمة الدفترية مطلوبة' : undefined;

  const onAddLine = (event: FormEvent) => {
    event.preventDefault();
    setTouched(true);
    if (!line.assetId || !line.newGrossAmount || !line.newBookValue) return;
    addLine.mutate(
      {
        assetId: Number(line.assetId),
        newGrossAmount: Number(line.newGrossAmount),
        newAccumulatedDepreciation: line.newAccumulatedDepreciation
          ? Number(line.newAccumulatedDepreciation)
          : 0,
        newAccumulatedImpairment: line.newAccumulatedImpairment
          ? Number(line.newAccumulatedImpairment)
          : 0,
        newBookValue: Number(line.newBookValue),
        notes: line.notes || undefined,
      },
      {
        onSuccess: () => {
          setLine(emptyLine);
          setTouched(false);
        },
      },
    );
  };

  return (
    <OperationDetailShell
      type="Revaluation"
      assetOperationId={assetOperationId}
      operationNumber={revaluation.operationNumber}
      status={revaluation.status}
      operationDate={formatDate(revaluation.operationDate)}
      rowVersion={revaluation.rowVersion}
      onChanged={() => refetch()}
      disabledReason={editable ? undefined : 'لا يمكن تعديل المستند في حالته الحالية.'}
      summaryFields={[
        { label: 'مجموعة الأصول', value: `${revaluation.groupCode} — ${revaluation.groupName}` },
        {
          label: 'أساس القياس',
          value: labelFor(measurementBasisLabels, revaluation.measurementBasis),
        },
        {
          label: 'معالجة المجمعات',
          value: labelFor(accumulatedTreatmentLabels, revaluation.accumulatedAmountsTreatment),
        },
        { label: 'المُقيّم', value: revaluation.appraiserName },
        { label: 'رقم التقرير', value: revaluation.reportNumber },
        { label: 'تاريخ التقرير', value: formatDate(revaluation.reportDate) },
        {
          label: 'إجمالي إعادة التقييم',
          value: formatCurrency(revaluation.totalRevaluationAmount),
        },
        { label: 'أثر الاحتياطي', value: formatCurrency(revaluation.totalReserveImpact) },
        {
          label: 'أثر الفائض/العجز',
          value: formatCurrency(revaluation.totalSurplusDeficitImpact),
        },
      ]}
    >
      <Card padding="none">
        <CardHeader>
          <CardTitle>السطور ({data.totalLineCount})</CardTitle>
        </CardHeader>
        <CardContent className="p-0">
          <DataGrid<RevaluationLineResponse>
            data={data.lines}
            rowKey={(row) => row.lineNumber}
            loading={isLoading}
            emptyMessage="لا توجد سطور بعد"
            pagination={{ pageIndex: linePage - 1, pageSize: data.linePageSize }}
            totalItems={data.totalLineCount}
            onPageChange={(pageIndex) => setLinePage(pageIndex + 1)}
            columns={[
              {
                id: 'lineNumber',
                accessorKey: 'lineNumber',
                header: 'رقم السطر',
                width: 90,
                align: 'center',
              },
              { id: 'assetCode', accessorKey: 'assetCode', header: 'الأصل' },
              {
                id: 'oldBookValue',
                header: 'القيمة الدفترية السابقة',
                align: 'left',
                width: 170,
                cell: (row) => formatCurrency(row.oldBookValue),
              },
              {
                id: 'newGrossAmount',
                header: 'الإجمالي الجديد',
                align: 'left',
                width: 160,
                cell: (row) => formatCurrency(row.newGrossAmount),
              },
              {
                id: 'newBookValue',
                header: 'القيمة الدفترية الجديدة',
                align: 'left',
                width: 170,
                cell: (row) => formatCurrency(row.newBookValue),
              },
              {
                id: 'revaluationAmount',
                header: 'مبلغ إعادة التقييم',
                align: 'left',
                width: 170,
                cell: (row) => formatCurrency(row.revaluationAmount),
              },
            ]}
          />
        </CardContent>
      </Card>

      {editable ? (
        <Card padding="md">
          <CardHeader>
            <CardTitle>إضافة سطر</CardTitle>
          </CardHeader>
          <CardContent>
            <form onSubmit={onAddLine} noValidate className="flex flex-col gap-3">
              <div className="grid grid-cols-1 gap-3 md:grid-cols-3">
                <Select
                  label="الأصل"
                  value={line.assetId}
                  onChange={(event) => set('assetId', event.target.value)}
                  options={[
                    { value: '', label: 'اختر الأصل' },
                    ...(assets?.items ?? []).map((asset) => ({
                      value: String(asset.id),
                      label: `${asset.code} — ${asset.name}`,
                    })),
                  ]}
                  error={assetError}
                  required
                />
                <Input
                  label="القيمة الإجمالية الجديدة"
                  type="number"
                  step="0.01"
                  value={line.newGrossAmount}
                  onChange={(event) => set('newGrossAmount', event.target.value)}
                  error={grossError}
                  required
                />
                <Input
                  label="مجمع الإهلاك الجديد"
                  type="number"
                  step="0.01"
                  value={line.newAccumulatedDepreciation}
                  onChange={(event) => set('newAccumulatedDepreciation', event.target.value)}
                />
                <Input
                  label="مجمع الهبوط الجديد"
                  type="number"
                  step="0.01"
                  value={line.newAccumulatedImpairment}
                  onChange={(event) => set('newAccumulatedImpairment', event.target.value)}
                />
                <Input
                  label="القيمة الدفترية الجديدة"
                  type="number"
                  step="0.01"
                  value={line.newBookValue}
                  onChange={(event) => set('newBookValue', event.target.value)}
                  error={bookError}
                  required
                />
                <Input
                  label="ملاحظات"
                  value={line.notes}
                  onChange={(event) => set('notes', event.target.value)}
                />
              </div>
              {addLine.error ? (
                <p role="alert" className="text-body-sm text-[var(--color-error)]">
                  {getQueryErrorMessage(addLine.error)}
                </p>
              ) : null}
              <div className="flex justify-end">
                <Button type="submit" variant="primary" size="sm" loading={addLine.isPending}>
                  إضافة السطر
                </Button>
              </div>
            </form>
          </CardContent>
        </Card>
      ) : null}
    </OperationDetailShell>
  );
}
