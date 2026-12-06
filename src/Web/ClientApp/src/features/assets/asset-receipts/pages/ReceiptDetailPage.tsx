import { useState, type FormEvent } from 'react';
import { useParams } from 'react-router-dom';
import { Check, X } from 'lucide-react';
import { Button } from '@/components/ui/Button';
import { Card, CardContent, CardHeader, CardTitle } from '@/components/ui/Card';
import { DataGrid } from '@/components/ui/DataGrid';
import { Input } from '@/components/ui/Input';
import { Page } from '@/components/ui/Page';
import { usePermission } from '@/shared/hooks/usePermission';
import { getQueryErrorMessage } from '@/shared/api/query-error';
import { formatDate, formatDateTime } from '@/shared/utils/formatters';
import { OperationDetailShell } from '../../operations/components/OperationDetailShell';
import { ReasonDialog } from '../../operations/components/OperationDialogs';
import { labelFor, conditionLabels, inspectionStatusLabels, receiptSourceLabels } from '../../operations/shared/enums';
import type { AssetReceiptLineResponse } from '../../operations/shared/types';
import { useAddReceiptLine, useReceiptDetail, useRecordReceiptInspection } from '../hooks/useReceipts';

export function ReceiptDetailPage() {
  const { id } = useParams<{ id: string }>();
  const assetOperationId = Number(id);
  const [linePage, setLinePage] = useState(1);
  const { data, isLoading, error, refetch } = useReceiptDetail(assetOperationId, linePage);
  const addLine = useAddReceiptLine(assetOperationId);
  const inspect = useRecordReceiptInspection(assetOperationId);
  const prepare = usePermission('AssetReceipts.Prepare');
  const inspectPermission = usePermission('AssetReceipts.Inspect');

  const [line, setLine] = useState({ description: '', serialNumber: '', notes: '' });
  const [rejecting, setRejecting] = useState<AssetReceiptLineResponse | null>(null);

  if (isLoading && !data) return <Page title="تفاصيل إيصال الاستلام" loading />;
  if (error || !data) {
    return (
      <Page
        title="تفاصيل إيصال الاستلام"
        error={error ? getQueryErrorMessage(error) : 'الإيصال غير موجود'}
        onRetry={() => refetch()}
      >
        <span />
      </Page>
    );
  }

  const receipt = data.receipt;
  const editable = receipt.status === 'Draft' && prepare.hasPermission;
  const canInspect = editable && inspectPermission.hasPermission;

  const onAddLine = (event: FormEvent) => {
    event.preventDefault();
    if (!line.description.trim()) return;
    addLine.mutate(
      {
        description: line.description.trim(),
        serialNumber: line.serialNumber || undefined,
        notes: line.notes || undefined,
      },
      { onSuccess: () => setLine({ description: '', serialNumber: '', notes: '' }) },
    );
  };

  return (
    <OperationDetailShell
      type="Receipt"
      assetOperationId={assetOperationId}
      operationNumber={receipt.operationNumber}
      status={receipt.status}
      operationDate={formatDate(receipt.operationDate)}
      rowVersion={receipt.rowVersion}
      onChanged={() => refetch()}
      disabledReason={editable ? undefined : 'لا يمكن تعديل الإيصال في حالته الحالية.'}
      summaryFields={[
        { label: 'المصدر', value: labelFor(receiptSourceLabels, receipt.sourceType) },
        { label: 'الموقع', value: receipt.locationName ?? '—' },
        { label: 'المستلم', value: receipt.receivedByEmployeeName ?? '—' },
        { label: 'المورد', value: receipt.sourcePartyName ?? '—' },
        { label: 'أمر الشراء', value: receipt.sourcePurchaseOrderNumber ?? '—' },
        { label: 'مرجع التسليم', value: receipt.handoverReference ?? '—' },
        { label: 'تاريخ الاستلام', value: receipt.receivedAt ? formatDateTime(receipt.receivedAt) : '—' },
        { label: 'ملاحظات', value: receipt.notes ?? '—' },
      ]}
    >
      <Card padding="none">
        <CardHeader>
          <CardTitle>السطور ({data.totalLineCount})</CardTitle>
        </CardHeader>
        <CardContent className="p-0">
          <DataGrid<AssetReceiptLineResponse>
            data={data.lines}
            rowKey={(row) => row.id}
            loading={isLoading}
            emptyMessage="لا توجد سطور بعد"
            pagination={{ pageIndex: linePage - 1, pageSize: data.linePageSize }}
            totalItems={data.totalLineCount}
            onPageChange={(pageIndex) => setLinePage(pageIndex + 1)}
            columns={[
              { id: 'lineNumber', accessorKey: 'lineNumber', header: 'رقم السطر', width: 90, align: 'center' },
              { id: 'assetCode', accessorKey: 'assetCode', header: 'الأصل', cell: (row) => row.assetCode ?? '—' },
              { id: 'description', accessorKey: 'description', header: 'الوصف' },
              { id: 'serialNumber', accessorKey: 'serialNumber', header: 'الرقم التسلسلي', cell: (row) => row.serialNumber ?? '—' },
              {
                id: 'condition',
                accessorKey: 'condition',
                header: 'الحالة',
                cell: (row) => labelFor(conditionLabels, row.condition),
              },
              {
                id: 'inspectionStatus',
                accessorKey: 'inspectionStatus',
                header: 'الفحص',
                cell: (row) => labelFor(inspectionStatusLabels, row.inspectionStatus),
              },
              { id: 'rejectionReason', accessorKey: 'rejectionReason', header: 'سبب الرفض', cell: (row) => row.rejectionReason ?? '—' },
              {
                id: 'actions',
                header: 'إجراء',
                width: 150,
                cell: (row) =>
                  canInspect && row.inspectionStatus === 'PendingInspection' ? (
                    <div className="flex gap-1">
                      <Button
                        variant="ghost"
                        size="sm"
                        icon={<Check size={16} />}
                        aria-label="قبول السطر"
                        loading={inspect.isPending}
                        onClick={() => inspect.mutate({ lineId: row.id, isAccepted: true })}
                      />
                      <Button
                        variant="ghost"
                        size="sm"
                        icon={<X size={16} />}
                        aria-label="رفض السطر"
                        onClick={() => setRejecting(row)}
                      />
                    </div>
                  ) : null,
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
            <form onSubmit={onAddLine} className="flex flex-col gap-3">
              <div className="grid grid-cols-1 gap-3 md:grid-cols-3">
                <Input
                  label="الوصف"
                  value={line.description}
                  onChange={(event) => setLine((prev) => ({ ...prev, description: event.target.value }))}
                  required
                />
                <Input
                  label="الرقم التسلسلي"
                  value={line.serialNumber}
                  onChange={(event) => setLine((prev) => ({ ...prev, serialNumber: event.target.value }))}
                />
                <Input
                  label="ملاحظات"
                  value={line.notes}
                  onChange={(event) => setLine((prev) => ({ ...prev, notes: event.target.value }))}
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

      {inspect.error ? (
        <p role="alert" className="text-body-sm text-[var(--color-error)]">
          {getQueryErrorMessage(inspect.error)}
        </p>
      ) : null}

      <ReasonDialog
        open={!!rejecting}
        title="رفض سطر الاستلام"
        description="سيُسجل سبب الرفض على السطر ولا يمكن اعتماده لاحقاً."
        confirmLabel="رفض"
        label="سبب الرفض"
        destructive
        loading={inspect.isPending}
        onClose={() => setRejecting(null)}
        onConfirm={(reason) => {
          if (!rejecting) return;
          inspect.mutate(
            { lineId: rejecting.id, isAccepted: false, rejectionReason: reason },
            { onSuccess: () => setRejecting(null) },
          );
        }}
      />
    </OperationDetailShell>
  );
}
