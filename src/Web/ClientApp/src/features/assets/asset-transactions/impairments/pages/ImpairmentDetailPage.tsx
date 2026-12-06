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
  assessmentBasisLabels,
  impairmentActionLabels,
  labelFor,
} from '../../../operations/shared/enums';
import type { ImpairmentLineResponse } from '../../../operations/shared/types';
import { useAddImpairmentLine, useImpairmentDetail } from '../hooks/useImpairments';

const emptyLine = {
  assetId: '',
  amount: '',
  recoverableAmount: '',
  recoveryCeiling: '',
  reason: '',
  notes: '',
};

export function ImpairmentDetailPage() {
  const { id } = useParams<{ id: string }>();
  const assetOperationId = Number(id);
  const [linePage, setLinePage] = useState(1);
  const { data, isLoading, error, refetch } = useImpairmentDetail(assetOperationId, linePage);
  const addLine = useAddImpairmentLine(assetOperationId);
  const prepare = usePermission('AssetImpairments.Prepare');
  const { data: assets } = useAssetsList({ pageSize: 200 });

  const [line, setLine] = useState(emptyLine);
  const [touched, setTouched] = useState(false);

  if (isLoading && !data) return <Page title="تفاصيل هبوط القيمة" loading />;
  if (error || !data) {
    return (
      <Page
        title="تفاصيل هبوط القيمة"
        error={error ? getQueryErrorMessage(error) : 'المستند غير موجود'}
        onRetry={() => refetch()}
      >
        <span />
      </Page>
    );
  }

  const impairment = data.impairment;
  const editable = impairment.status === 'Draft' && prepare.hasPermission;

  const set = (field: keyof typeof line, value: string) =>
    setLine((prev) => ({ ...prev, [field]: value }));

  const assetError = touched && !line.assetId ? 'الأصل مطلوب' : undefined;
  const amountError = touched && !line.amount ? 'مبلغ الهبوط مطلوب' : undefined;
  const recoverableError =
    touched && !line.recoverableAmount ? 'المبلغ القابل للاسترداد مطلوب' : undefined;
  const reasonError = touched && !line.reason.trim() ? 'السبب مطلوب' : undefined;

  const onAddLine = (event: FormEvent) => {
    event.preventDefault();
    setTouched(true);
    if (!line.assetId || !line.amount || !line.recoverableAmount || !line.reason.trim()) return;
    addLine.mutate(
      {
        assetId: Number(line.assetId),
        amount: Number(line.amount),
        recoverableAmount: Number(line.recoverableAmount),
        recoveryCeiling: line.recoveryCeiling ? Number(line.recoveryCeiling) : undefined,
        reason: line.reason.trim(),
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
      type="Impairment"
      assetOperationId={assetOperationId}
      operationNumber={impairment.operationNumber}
      status={impairment.status}
      operationDate={formatDate(impairment.operationDate)}
      rowVersion={impairment.rowVersion}
      onChanged={() => refetch()}
      disabledReason={editable ? undefined : 'لا يمكن تعديل المستند في حالته الحالية.'}
      summaryFields={[
        {
          label: 'الإجراء',
          value: labelFor(impairmentActionLabels, impairment.impairmentAction),
        },
        {
          label: 'أساس التقييم',
          value: labelFor(assessmentBasisLabels, impairment.assessmentBasis),
        },
        { label: 'المُقيّم', value: impairment.assessorName },
        { label: 'رقم التقرير', value: impairment.reportNumber },
        { label: 'تاريخ التقرير', value: formatDate(impairment.reportDate) },
        { label: 'إجمالي المبلغ', value: formatCurrency(impairment.totalAmount) },
        { label: 'أثر الاحتياطي', value: formatCurrency(impairment.totalReserveImpact) },
        {
          label: 'أثر الفائض/العجز',
          value: formatCurrency(impairment.totalSurplusDeficitImpact),
        },
      ]}
    >
      <Card padding="none">
        <CardHeader>
          <CardTitle>السطور ({data.totalLineCount})</CardTitle>
        </CardHeader>
        <CardContent className="p-0">
          <DataGrid<ImpairmentLineResponse>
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
                id: 'carryingAmountBefore',
                header: 'القيمة الدفترية قبل',
                align: 'left',
                width: 170,
                cell: (row) => formatCurrency(row.carryingAmountBefore),
              },
              {
                id: 'recoverableAmount',
                header: 'المبلغ القابل للاسترداد',
                align: 'left',
                width: 180,
                cell: (row) => formatCurrency(row.recoverableAmount),
              },
              {
                id: 'amount',
                header: 'مبلغ الهبوط',
                align: 'left',
                width: 150,
                cell: (row) => formatCurrency(row.amount),
              },
              {
                id: 'carryingAmountAfter',
                header: 'القيمة الدفترية بعد',
                align: 'left',
                width: 170,
                cell: (row) => formatCurrency(row.carryingAmountAfter),
              },
              { id: 'reason', accessorKey: 'reason', header: 'السبب' },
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
                  label="مبلغ الهبوط"
                  type="number"
                  step="0.01"
                  value={line.amount}
                  onChange={(event) => set('amount', event.target.value)}
                  error={amountError}
                  required
                />
                <Input
                  label="المبلغ القابل للاسترداد"
                  type="number"
                  step="0.01"
                  value={line.recoverableAmount}
                  onChange={(event) => set('recoverableAmount', event.target.value)}
                  error={recoverableError}
                  required
                />
                <Input
                  label="سقف الاسترداد"
                  type="number"
                  step="0.01"
                  value={line.recoveryCeiling}
                  onChange={(event) => set('recoveryCeiling', event.target.value)}
                />
                <Input
                  label="السبب"
                  value={line.reason}
                  onChange={(event) => set('reason', event.target.value)}
                  error={reasonError}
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
