import { useState, type FormEvent } from 'react';
import { useNavigate, useParams } from 'react-router-dom';
import { Check, X } from 'lucide-react';
import { Button } from '@/components/ui/Button';
import { Card, CardContent, CardHeader, CardTitle } from '@/components/ui/Card';
import { DataGrid } from '@/components/ui/DataGrid';
import { DatePicker } from '@/components/ui/DatePicker';
import { Input } from '@/components/ui/Input';
import { Page } from '@/components/ui/Page';
import { Select } from '@/components/ui/Select';
import { Textarea } from '@/components/ui/Textarea';
import { getQueryErrorMessage } from '@/shared/api/query-error';
import { usePermission } from '@/shared/hooks/usePermission';
import { formatDate, formatDateTime } from '@/shared/utils/formatters';
import { useActiveLocations } from '@/features/inventory/locations/hooks/useLocations';
import { useEmployees } from '@/features/organization/hooks/useEmployees';
import { usePartiesList } from '@/features/parties/hooks/useParties';
import { OperationDetailShell } from '../../operations/components/OperationDetailShell';
import { ReasonDialog } from '../../operations/components/OperationDialogs';
import { fieldErrorsFrom } from '../../operations/shared/form-errors';
import {
  conditionLabels,
  inspectionStatusLabels,
  labelFor,
  optionsFor,
  receiptSourceLabels,
} from '../../operations/shared/enums';
import type { AssetReceiptLineResponse } from '../../operations/shared/types';
import {
  useAddReceiptLine,
  useCreateReceipt,
  useReceiptDetail,
  useRecordReceiptInspection,
} from '../hooks/useReceipts';

const today = () => new Date().toISOString().slice(0, 10);

export function ReceiptPage() {
  const { id } = useParams<{ id: string }>();
  const assetOperationId = id ? Number(id) : undefined;
  const isNew = assetOperationId === undefined || Number.isNaN(assetOperationId);

  if (isNew) return <CreateReceiptForm />;
  return <ReceiptDetail assetOperationId={assetOperationId} />;
}

function CreateReceiptForm() {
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
    receivedByEmployeeId: touched && !form.receivedByEmployeeId ? 'المستلم مطلوب' : undefined,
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
        onSuccess: (newId) => navigate(`/assets/receipts/${newId}`, { replace: true }),
      },
    );
  };

  return (
    <Page
      title="إيصال استلام جديد"
      description="سجّل بيانات الاستلام ثم أضف بنود الأصناف في نفس الصفحة بعد الحفظ."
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
              label="نوع المصدر"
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
                  label: `${location.code} - ${location.name}`,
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
              label="الجهة"
              value={form.sourcePartyId}
              onChange={(event) => set('sourcePartyId', event.target.value)}
              options={[
                { value: '', label: 'بدون جهة' },
                ...(parties ?? []).map((party) => ({
                  value: String(party.id),
                  label: `${party.partyCode} - ${party.nameAr}`,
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
            حفظ ومتابعة
          </Button>
        </div>
      </form>
    </Page>
  );
}

function ReceiptDetail({ assetOperationId }: { assetOperationId: number }) {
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
        error={error ? getQueryErrorMessage(error) : 'تعذر تحميل الإيصال'}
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
      disabledReason={editable ? undefined : 'لا يمكن تعديل السطور إلا في حالة المسودة.'}
      summaryFields={[
        { label: 'نوع المصدر', value: labelFor(receiptSourceLabels, receipt.sourceType) },
        { label: 'الموقع', value: receipt.locationName ?? '—' },
        { label: 'المستلم', value: receipt.receivedByEmployeeName ?? '—' },
        { label: 'الجهة', value: receipt.sourcePartyName ?? '—' },
        { label: 'أمر الشراء', value: receipt.sourcePurchaseOrderNumber ?? '—' },
        { label: 'مرجع التسليم', value: receipt.handoverReference ?? '—' },
        { label: 'وقت الاستلام', value: receipt.receivedAt ? formatDateTime(receipt.receivedAt) : '—' },
        { label: 'ملاحظات', value: receipt.notes ?? '—' },
      ]}
    >
      <Card padding="none">
        <CardHeader>
          <CardTitle>البنود ({data.totalLineCount})</CardTitle>
        </CardHeader>
        <CardContent className="p-0">
          <DataGrid<AssetReceiptLineResponse>
            data={data.lines}
            rowKey={(row) => row.id}
            loading={isLoading}
            emptyMessage="لا توجد بنود"
            pagination={{ pageIndex: linePage - 1, pageSize: data.linePageSize }}
            totalItems={data.totalLineCount}
            onPageChange={(pageIndex) => setLinePage(pageIndex + 1)}
            columns={[
              { id: 'lineNumber', accessorKey: 'lineNumber', header: 'رقم السطر', width: 90, align: 'center' },
              { id: 'assetCode', accessorKey: 'assetCode', header: 'رمز الأصل', cell: (row) => row.assetCode ?? '—' },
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
                        aria-label="قبول البند"
                        loading={inspect.isPending}
                        onClick={() => inspect.mutate({ lineId: row.id, isAccepted: true })}
                      />
                      <Button
                        variant="ghost"
                        size="sm"
                        icon={<X size={16} />}
                        aria-label="رفض البند"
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
        title="رفض البند"
        description={`سجّل سبب رفض البند: ${rejecting?.description ?? ''}`}
        confirmLabel="تأكيد الرفض"
        reasonLabel="سبب الرفض"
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
