import { useMemo, useState, type FormEvent } from 'react';
import { useNavigate, useParams } from 'react-router-dom';
import { Plus, Trash2 } from 'lucide-react';
import { Button } from '@/components/ui/Button';
import { Card } from '@/components/ui/Card';
import { DatePicker } from '@/components/ui/DatePicker';
import { Input } from '@/components/ui/Input';
import { Page } from '@/components/ui/Page';
import { Select } from '@/components/ui/Select';
import { getQueryErrorMessage } from '@/shared/api/query-error';
import { useActiveLocations } from '@/features/inventory/locations/hooks/useLocations';
import { useEmployees } from '@/features/organization/hooks/useEmployees';
import { useOrganizationalUnits } from '@/features/organization/hooks/useOrganizationalUnits';
import { useAssetsList } from '../../../assets/hooks/useAssets';
import { fieldErrorsFrom } from '../../../operations/shared/form-errors';
import type { PagedTransferDetail, TransferDestinationRequest } from '../../../operations/shared/types';
import { useCreateTransfer, useTransferDetail, useUpdateTransfer } from '../hooks/useTransfers';

interface LineRow {
  assetId: string;
  location: string;
  employee: string;
  department: string;
  notes: string;
}

interface FormState {
  operationDate: string;
  reason: string;
  notes: string;
}

const KEEP = 'keep';
const CLEAR = 'clear';

const emptyRow = (): LineRow => ({
  assetId: '',
  location: KEEP,
  employee: KEEP,
  department: KEEP,
  notes: '',
});

const today = () => new Date().toISOString().slice(0, 10);

function destination(mode: string): TransferDestinationRequest {
  if (mode === KEEP) return { isSpecified: false };
  if (mode === CLEAR) return { isSpecified: true };
  return { isSpecified: true, value: Number(mode) };
}

function rowsFromDetail(detail: PagedTransferDetail): LineRow[] {
  return detail.lines.map((line) => ({
    assetId: String(line.assetId),
    location: line.toLocationId ? String(line.toLocationId) : KEEP,
    employee: line.toEmployeeId ? String(line.toEmployeeId) : KEEP,
    department: line.toDepartmentId ? String(line.toDepartmentId) : KEEP,
    notes: line.notes ?? '',
  }));
}

export function TransferFormPage({ mode }: { mode: 'create' | 'edit' }) {
  const { id } = useParams<{ id: string }>();
  const assetOperationId = Number(id);
  const isEdit = mode === 'edit';
  const detail = useTransferDetail(isEdit ? assetOperationId : 0, 1);

  if (isEdit && detail.isLoading && !detail.data) {
    return <Page title="تعديل التحويل" loading />;
  }
  if (isEdit && (detail.error || !detail.data)) {
    return (
      <Page
        title="تعديل التحويل"
        error={detail.error ? getQueryErrorMessage(detail.error) : 'التحويل غير موجود'}
        onRetry={() => detail.refetch()}
      >
        <span />
      </Page>
    );
  }

  return (
    <TransferFormBody
      mode={mode}
      assetOperationId={assetOperationId}
      initialForm={
        isEdit && detail.data
          ? {
              operationDate: detail.data.transfer.operationDate,
              reason: detail.data.transfer.reason ?? '',
              notes: detail.data.transfer.notes ?? '',
            }
          : undefined
      }
      initialRows={isEdit && detail.data ? rowsFromDetail(detail.data) : undefined}
      rowVersion={detail.data?.transfer.rowVersion}
    />
  );
}

interface TransferFormBodyProps {
  mode: 'create' | 'edit';
  assetOperationId: number;
  initialForm?: FormState;
  initialRows?: LineRow[];
  rowVersion?: string;
}

function TransferFormBody({
  mode,
  assetOperationId,
  initialForm,
  initialRows,
  rowVersion,
}: TransferFormBodyProps) {
  const navigate = useNavigate();
  const isEdit = mode === 'edit';

  const create = useCreateTransfer();
  const update = useUpdateTransfer(isEdit ? assetOperationId : 0);
  const mutation = isEdit ? update : create;

  const { data: assets } = useAssetsList({ pageSize: 200 });
  const { data: locations } = useActiveLocations();
  const { data: employees } = useEmployees();
  const { data: departments } = useOrganizationalUnits();

  const [form, setForm] = useState<FormState>(
    initialForm ?? { operationDate: today(), reason: '', notes: '' },
  );
  const [rows, setRows] = useState<LineRow[]>(
    initialRows && initialRows.length > 0 ? initialRows : [emptyRow()],
  );
  const [touched, setTouched] = useState(false);

  const errors = fieldErrorsFrom(mutation.error);

  const set = (field: keyof FormState, value: string) =>
    setForm((prev) => ({ ...prev, [field]: value }));

  const setRow = (index: number, patch: Partial<LineRow>) =>
    setRows((prev) => prev.map((row, i) => (i === index ? { ...row, ...patch } : row)));

  const locationOptions = useMemo(
    () => [
      { value: KEEP, label: 'إبقاء' },
      { value: CLEAR, label: 'إفراغ' },
      ...(locations ?? []).map((location) => ({
        value: String(location.id),
        label: `${location.code} — ${location.name}`,
      })),
    ],
    [locations],
  );

  const employeeOptions = useMemo(
    () => [
      { value: KEEP, label: 'إبقاء' },
      { value: CLEAR, label: 'إفراغ' },
      ...(employees ?? []).map((employee) => ({
        value: String(employee.id),
        label: employee.name,
      })),
    ],
    [employees],
  );

  const departmentOptions = useMemo(
    () => [
      { value: KEEP, label: 'إبقاء' },
      { value: CLEAR, label: 'إفراغ' },
      ...(departments ?? []).map((department) => ({
        value: String(department.id),
        label: department.name,
      })),
    ],
    [departments],
  );

  const dateError = touched && !form.operationDate ? 'تاريخ العملية مطلوب' : undefined;
  const hasMissingAsset = touched && rows.some((row) => !row.assetId);

  const onSubmit = (event: FormEvent) => {
    event.preventDefault();
    setTouched(true);
    if (!form.operationDate || rows.some((row) => !row.assetId)) return;
    const body = {
      operationDate: form.operationDate,
      reason: form.reason || undefined,
      notes: form.notes || undefined,
      lines: rows.map((row) => ({
        assetId: Number(row.assetId),
        toLocation: destination(row.location),
        toEmployee: destination(row.employee),
        toDepartment: destination(row.department),
        notes: row.notes || undefined,
      })),
      ...(isEdit ? { rowVersion } : {}),
    };
    mutation.mutate(body, {
      onSuccess: (createdId) =>
        navigate(`/assets/transfers/${isEdit ? assetOperationId : (createdId as number)}`),
    });
  };

  return (
    <Page
      title={isEdit ? 'تعديل التحويل' : 'تحويل أصول جديد'}
      description="حدّد الوجهة لكل سطر: إبقاء القيمة الحالية أو إفراغها أو تعيين وجهة جديدة."
      maxWidth="full"
      onBack={() => navigate(isEdit ? `/assets/transfers/${assetOperationId}` : '/assets/transfers')}
    >
      <form onSubmit={onSubmit} noValidate className="flex flex-col gap-4">
        <Card padding="md">
          <div className="grid grid-cols-1 gap-4 md:grid-cols-3">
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
            <Input
              label="ملاحظات"
              value={form.notes}
              onChange={(event) => set('notes', event.target.value)}
              error={errors.notes}
            />
          </div>
        </Card>

        <Card padding="md">
          <div className="mb-3 flex items-center justify-between">
            <h2 className="text-title-sm text-[var(--color-on-surface)]">السطور</h2>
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
                className="grid grid-cols-1 gap-3 border-b border-[var(--color-outline-variant)] pb-4 last:border-b-0 md:grid-cols-5"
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
                  label="الموقع الوجهة"
                  value={row.location}
                  onChange={(event) => setRow(index, { location: event.target.value })}
                  options={locationOptions}
                />
                <Select
                  label="الموظف الوجهة"
                  value={row.employee}
                  onChange={(event) => setRow(index, { employee: event.target.value })}
                  options={employeeOptions}
                />
                <Select
                  label="الإدارة الوجهة"
                  value={row.department}
                  onChange={(event) => setRow(index, { department: event.target.value })}
                  options={departmentOptions}
                />
                <div className="flex items-end gap-2">
                  <Input
                    label="ملاحظات"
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
          {hasMissingAsset ? (
            <p role="alert" className="mt-2 text-body-sm text-[var(--color-error)]">
              كل سطر يحتاج أصلاً.
            </p>
          ) : null}
        </Card>

        {mutation.error ? (
          <p role="alert" className="text-body-sm text-[var(--color-error)]">
            {getQueryErrorMessage(mutation.error)}
          </p>
        ) : null}

        <div className="flex justify-end gap-2">
          <Button
            type="button"
            variant="ghost"
            onClick={() =>
              navigate(isEdit ? `/assets/transfers/${assetOperationId}` : '/assets/transfers')
            }
          >
            إلغاء
          </Button>
          <Button type="submit" variant="primary" loading={mutation.isPending}>
            {isEdit ? 'حفظ التعديلات' : 'حفظ المسودة'}
          </Button>
        </div>
      </form>
    </Page>
  );
}
