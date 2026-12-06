import { useState, type FormEvent } from 'react';
import { useParams } from 'react-router-dom';
import { ClipboardCheck, Download, FileUp, Pencil, Plus, Trash2 } from 'lucide-react';
import { Badge } from '@/components/ui/Badge';
import { Button } from '@/components/ui/Button';
import { Card, CardContent, CardHeader, CardTitle } from '@/components/ui/Card';
import { ConfirmDialog } from '@/components/ui/ConfirmDialog';
import { DataGrid } from '@/components/ui/DataGrid';
import { Dialog } from '@/components/ui/Dialog';
import { FilterBar, FilterSearch, FilterSelect } from '@/components/ui';
import { Input } from '@/components/ui/Input';
import { Page } from '@/components/ui/Page';
import { Select } from '@/components/ui/Select';
import { usePermission } from '@/shared/hooks/usePermission';
import { ApiError } from '@/shared/api';
import { getQueryErrorMessage } from '@/shared/api/query-error';
import { formatDate, formatDateTime } from '@/shared/utils/formatters';
import { downloadBlobExport } from '@/shared/utils/download';
import { useActiveLocations } from '@/features/inventory/locations/hooks/useLocations';
import { useEmployees } from '@/features/organization/hooks/useEmployees';
import { useOrganizationalUnits } from '@/features/organization/hooks/useOrganizationalUnits';
import { OperationDetailShell } from '../../operations/components/OperationDetailShell';
import {
  conditionLabels,
  countTypeLabels,
  foundStateLabels,
  labelFor,
  optionsFor,
} from '../../operations/shared/enums';
import type { CountLineResponse } from '../../operations/shared/types';
import {
  useCountDetail,
  useCountLines,
  useDeleteCountLine,
  useImportCountLines,
  useRecordCountLine,
  useReviewCount,
  useUpdateCountLine,
} from '../hooks/useCounts';

const foundStateOptions = optionsFor(foundStateLabels);
const conditionOptions = optionsFor(conditionLabels);

interface LineForm {
  assetId: string;
  unregisteredDescription: string;
  observedSerialNumber: string;
  physicalLocationId: string;
  physicalEmployeeId: string;
  physicalDepartmentId: string;
  physicalCondition: string;
  foundState: string;
  discrepancyNotes: string;
}

const emptyForm: LineForm = {
  assetId: '',
  unregisteredDescription: '',
  observedSerialNumber: '',
  physicalLocationId: '',
  physicalEmployeeId: '',
  physicalDepartmentId: '',
  physicalCondition: '',
  foundState: 'Found',
  discrepancyNotes: '',
};

export function CountDetailPage() {
  const { id } = useParams<{ id: string }>();
  const assetOperationId = Number(id);

  const [filters, setFilters] = useState({
    search: '',
    foundState: '',
    isMatch: '',
    physicalLocationId: '',
    page: 1,
  });

  const detail = useCountDetail(assetOperationId);
  const lines = useCountLines(assetOperationId, {
    search: filters.search || undefined,
    foundState: filters.foundState || undefined,
    isMatch:
      filters.isMatch === '' ? undefined : filters.isMatch === 'true' ? true : false,
    physicalLocationId: filters.physicalLocationId
      ? Number(filters.physicalLocationId)
      : undefined,
    page: filters.page,
    pageSize: 20,
  });

  const removeLine = useDeleteCountLine(assetOperationId);
  const review = useReviewCount(assetOperationId);
  const importLines = useImportCountLines(assetOperationId);

  const prepare = usePermission('AssetCounts.Prepare');
  const reviewPermission = usePermission('AssetCounts.Review');

  const { data: locations } = useActiveLocations();
  const { data: employees } = useEmployees();
  const { data: departments } = useOrganizationalUnits();

  const [editing, setEditing] = useState<CountLineResponse | null>(null);
  const [lineDialogOpen, setLineDialogOpen] = useState(false);
  const [lineForm, setLineForm] = useState<LineForm>(emptyForm);
  const [lineTouched, setLineTouched] = useState(false);
  const [confirmReview, setConfirmReview] = useState(false);
  const [confirmDelete, setConfirmDelete] = useState<CountLineResponse | null>(null);
  const [importOpen, setImportOpen] = useState(false);
  const [importFile, setImportFile] = useState<File | null>(null);
  const [templateError, setTemplateError] = useState<string | undefined>();

  const recordLine = useRecordCountLine(assetOperationId);
  const updateLine = useUpdateCountLine(assetOperationId, editing?.id ?? 0);

  if (detail.isLoading && !detail.data) return <Page title="تفاصيل الجرد" loading />;
  if (detail.error || !detail.data) {
    return (
      <Page
        title="تفاصيل الجرد"
        error={detail.error ? getQueryErrorMessage(detail.error) : 'الجرد غير موجود'}
        onRetry={() => detail.refetch()}
      >
        <span />
      </Page>
    );
  }

  const count = detail.data;
  const isCompleted = count.status === 'Completed' || !!count.completedAt;
  const canEdit = !isCompleted && count.status === 'Draft' && prepare.hasPermission;
  const canReview =
    !isCompleted &&
    count.status === 'Approved' &&
    !count.reviewedAt &&
    reviewPermission.hasPermission;
  const canImport = canEdit && prepare.hasPermission;

  const set = (field: keyof LineForm, value: string) =>
    setLineForm((prev) => ({ ...prev, [field]: value }));

  const refresh = () => {
    detail.refetch();
    lines.refetch();
  };

  const openCreate = () => {
    setEditing(null);
    setLineForm(emptyForm);
    setLineTouched(false);
    setLineDialogOpen(true);
  };

  const openEdit = (line: CountLineResponse) => {
    setEditing(line);
    setLineForm({
      assetId: line.assetId ? String(line.assetId) : '',
      unregisteredDescription: line.unregisteredDescription ?? '',
      observedSerialNumber: line.observedSerialNumber ?? '',
      physicalLocationId: line.physicalLocationId ? String(line.physicalLocationId) : '',
      physicalEmployeeId: line.physicalEmployeeId ? String(line.physicalEmployeeId) : '',
      physicalDepartmentId: line.physicalDepartmentId ? String(line.physicalDepartmentId) : '',
      physicalCondition: line.physicalCondition ?? '',
      foundState: line.foundState,
      discrepancyNotes: line.discrepancyNotes ?? '',
    });
    setLineTouched(false);
    setLineDialogOpen(true);
  };

  const submitLine = (event?: FormEvent) => {
    event?.preventDefault();
    setLineTouched(true);
    const needsIdentity = !editing && !lineForm.assetId && !lineForm.unregisteredDescription.trim();
    if (needsIdentity) return;

    const body = {
      unregisteredDescription: lineForm.unregisteredDescription.trim() || undefined,
      observedSerialNumber: lineForm.observedSerialNumber || undefined,
      physicalLocationId: lineForm.physicalLocationId
        ? Number(lineForm.physicalLocationId)
        : undefined,
      physicalEmployeeId: lineForm.physicalEmployeeId
        ? Number(lineForm.physicalEmployeeId)
        : undefined,
      physicalDepartmentId: lineForm.physicalDepartmentId
        ? Number(lineForm.physicalDepartmentId)
        : undefined,
      physicalCondition: lineForm.physicalCondition || undefined,
      foundState: lineForm.foundState,
      discrepancyNotes: lineForm.discrepancyNotes || undefined,
    };

    if (editing) {
      updateLine.mutate(
        { ...body, rowVersion: editing.rowVersion },
        {
          onSuccess: () => {
            setLineDialogOpen(false);
            refresh();
          },
        },
      );
    } else {
      recordLine.mutate(
        { ...body, assetId: lineForm.assetId ? Number(lineForm.assetId) : undefined },
        {
          onSuccess: () => {
            setLineDialogOpen(false);
            refresh();
          },
        },
      );
    }
  };

  const importErrors = (() => {
    const error = importLines.error;
    if (!(error instanceof ApiError) || !error.errors) return [] as string[];
    return Object.entries(error.errors).flatMap(([field, messages]) =>
      messages.map((message) => `${field}: ${message}`),
    );
  })();

  return (
    <OperationDetailShell
      type="Count"
      assetOperationId={assetOperationId}
      operationNumber={count.operationNumber}
      status={count.status}
      operationDate={formatDate(count.operationDate)}
      rowVersion={count.rowVersion}
      reviewedAt={count.reviewedAt}
      onChanged={refresh}
      disabledReason={
        isCompleted ? 'اكتمل الجرد ويُعرض للقراءة فقط.' : undefined
      }
      extraActions={
        <>
          {canImport ? (
            <>
              <Button
                variant="outline"
                size="sm"
                icon={<FileUp size={16} />}
                onClick={() => {
                  setImportFile(null);
                  setImportOpen(true);
                }}
              >
                استيراد من ملف
              </Button>
              <Button
                variant="ghost"
                size="sm"
                icon={<Download size={16} />}
                onClick={async () => {
                  setTemplateError(undefined);
                  try {
                    await downloadBlobExport('/api/AssetCounts/lines/import-template');
                  } catch (error) {
                    setTemplateError(getQueryErrorMessage(error));
                  }
                }}
              >
                تنزيل القالب
              </Button>
              <Button
                variant="outline"
                size="sm"
                icon={<Plus size={16} />}
                onClick={openCreate}
              >
                تسجيل صنف غير مسجل
              </Button>
            </>
          ) : null}
          {canReview ? (
            <Button
              variant="primary"
              size="sm"
              icon={<ClipboardCheck size={16} />}
              onClick={() => setConfirmReview(true)}
              loading={review.isPending}
            >
              مراجعة الجرد
            </Button>
          ) : null}
        </>
      }
      summaryFields={[
        { label: 'نوع الجرد', value: labelFor(countTypeLabels, count.countType) },
        { label: 'نطاق الجرد', value: count.resolvedScopeLabel },
        { label: 'وقت اللقطة', value: formatDateTime(count.snapshotAt) },
        {
          label: 'موجود / غير موجود',
          value: `${count.foundCount} / ${count.notFoundCount}`,
        },
        {
          label: 'غير مؤكد / غير مفحوص',
          value: `${count.unverifiableCount} / ${count.notExaminedCount}`,
        },
        {
          label: 'المراجعة',
          value: (
            <Badge variant={count.reviewedAt ? 'success' : 'default'}>
              {count.reviewedAt ? 'تمت المراجعة' : 'لم تتم المراجعة'}
            </Badge>
          ),
        },
        {
          label: 'المراجع',
          value: count.reviewedByName
            ? `${count.reviewedByName} — ${count.reviewedAt ? formatDateTime(count.reviewedAt) : ''}`
            : '—',
        },
        {
          label: 'الإكمال',
          value: count.completedAt ? formatDateTime(count.completedAt) : '—',
        },
      ]}
    >
      {templateError ? (
        <p role="alert" className="text-body-sm text-[var(--color-error)]">
          {templateError}
        </p>
      ) : null}

      {review.error ? (
        <p role="alert" className="text-body-sm text-[var(--color-error)]">
          {getQueryErrorMessage(review.error)}
        </p>
      ) : null}

      <Card padding="none">
        <CardHeader>
          <CardTitle>سطور الجرد ({lines.data?.totalCount ?? count.totalLines})</CardTitle>
        </CardHeader>
        <div className="border-b border-[var(--color-outline-variant)] p-4">
          <FilterBar
            hasFilters={Boolean(
              filters.search ||
                filters.foundState ||
                filters.isMatch ||
                filters.physicalLocationId,
            )}
            onClear={() =>
              setFilters({
                search: '',
                foundState: '',
                isMatch: '',
                physicalLocationId: '',
                page: 1,
              })
            }
            className="flex-col items-stretch md:flex-row md:flex-wrap"
          >
            <FilterSearch
              value={filters.search}
              onChange={(value) => setFilters((prev) => ({ ...prev, search: value, page: 1 }))}
              placeholder="بحث في السطور…"
            />
            <FilterSelect
              label="حالة الوجود"
              value={filters.foundState}
              onChange={(value) => setFilters((prev) => ({ ...prev, foundState: value, page: 1 }))}
              options={foundStateOptions}
              placeholder="كل الحالات"
            />
            <FilterSelect
              label="المطابقة"
              value={filters.isMatch}
              onChange={(value) => setFilters((prev) => ({ ...prev, isMatch: value, page: 1 }))}
              options={[
                { value: 'true', label: 'مطابق' },
                { value: 'false', label: 'غير مطابق' },
              ]}
              placeholder="الكل"
            />
            <FilterSelect
              label="الموقع الفعلي"
              value={filters.physicalLocationId}
              onChange={(value) =>
                setFilters((prev) => ({ ...prev, physicalLocationId: value, page: 1 }))
              }
              options={(locations ?? []).map((location) => ({
                value: String(location.id),
                label: `${location.code} — ${location.name}`,
              }))}
              placeholder="كل المواقع"
            />
          </FilterBar>
        </div>
        <CardContent className="p-0">
          <DataGrid<CountLineResponse>
            data={lines.data?.items ?? []}
            rowKey={(row) => row.id}
            loading={lines.isLoading || lines.isFetching}
            error={lines.error ? getQueryErrorMessage(lines.error) : undefined}
            onRetry={() => lines.refetch()}
            emptyMessage="لا توجد سطور جرد مطابقة"
            pagination={{ pageIndex: filters.page - 1, pageSize: lines.data?.pageSize ?? 20 }}
            totalItems={lines.data?.totalCount ?? 0}
            onPageChange={(pageIndex) =>
              setFilters((prev) => ({ ...prev, page: pageIndex + 1 }))
            }
            columns={[
              {
                id: 'lineNumber',
                accessorKey: 'lineNumber',
                header: 'رقم السطر',
                width: 90,
                align: 'center',
              },
              {
                id: 'assetCode',
                accessorKey: 'assetCode',
                header: 'الأصل',
                cell: (row) =>
                  row.assetCode ? (
                    `${row.assetCode} — ${row.assetName ?? ''}`
                  ) : (
                    <span className="text-[var(--color-on-surface-variant)]">
                      {row.unregisteredDescription ?? 'صنف غير مسجل'}
                    </span>
                  ),
              },
              {
                id: 'physicalLocationName',
                accessorKey: 'physicalLocationName',
                header: 'الموقع الفعلي',
                cell: (row) => row.physicalLocationName ?? '—',
              },
              {
                id: 'foundState',
                accessorKey: 'foundState',
                header: 'الحالة',
                width: 130,
                cell: (row) => labelFor(foundStateLabels, row.foundState),
              },
              {
                id: 'isMatch',
                accessorKey: 'isMatch',
                header: 'المطابقة',
                width: 110,
                align: 'center',
                cell: (row) =>
                  row.isMatch === undefined || row.isMatch === null
                    ? '—'
                    : row.isMatch
                      ? 'مطابق'
                      : 'غير مطابق',
              },
              {
                id: 'observedSerialNumber',
                accessorKey: 'observedSerialNumber',
                header: 'الرقم التسلسلي',
                cell: (row) => row.observedSerialNumber ?? '—',
              },
              {
                id: 'discrepancyNotes',
                accessorKey: 'discrepancyNotes',
                header: 'ملاحظات الفرق',
                cell: (row) => row.discrepancyNotes ?? '—',
              },
              {
                id: 'actions',
                header: 'إجراء',
                width: 120,
                cell: (row) =>
                  canEdit ? (
                    <div className="flex gap-1">
                      <Button
                        variant="ghost"
                        size="sm"
                        aria-label="تعديل السطر"
                        icon={<Pencil size={16} />}
                        onClick={() => openEdit(row)}
                      />
                      <Button
                        variant="ghost"
                        size="sm"
                        aria-label="حذف السطر"
                        icon={<Trash2 size={16} />}
                        onClick={() => setConfirmDelete(row)}
                      />
                    </div>
                  ) : null,
              },
            ]}
          />
        </CardContent>
      </Card>

      <Dialog
        open={lineDialogOpen}
        onClose={() => setLineDialogOpen(false)}
        title={editing ? 'تعديل سطر الجرد' : 'تسجيل صنف غير مسجل'}
        className="max-w-2xl"
        footer={
          <>
            <Button variant="ghost" onClick={() => setLineDialogOpen(false)}>
              إلغاء
            </Button>
            <Button
              variant="primary"
              loading={recordLine.isPending || updateLine.isPending}
              onClick={() => submitLine()}
            >
              حفظ
            </Button>
          </>
        }
      >
        <form onSubmit={submitLine} noValidate className="flex flex-col gap-3">
          {editing ? (
            <Input
              label="الأصل"
              value={editing.assetCode ?? ''}
              readOnly
              disabled
            />
          ) : (
            <>
              <Input
                label="وصف الصنف غير المسجل"
                value={lineForm.unregisteredDescription}
                onChange={(event) => set('unregisteredDescription', event.target.value)}
                error={
                  lineTouched && !lineForm.unregisteredDescription.trim()
                    ? 'الوصف مطلوب'
                    : undefined
                }
                required
              />
            </>
          )}
          <div className="grid grid-cols-1 gap-3 md:grid-cols-2">
            <Select
              label="حالة الوجود"
              value={lineForm.foundState}
              onChange={(event) => set('foundState', event.target.value)}
              options={foundStateOptions}
              required
            />
            <Select
              label="الحالة الفعلية"
              value={lineForm.physicalCondition}
              onChange={(event) => set('physicalCondition', event.target.value)}
              options={[{ value: '', label: 'غير محددة' }, ...conditionOptions]}
            />
            <Select
              label="الموقع الفعلي"
              value={lineForm.physicalLocationId}
              onChange={(event) => set('physicalLocationId', event.target.value)}
              options={[
                { value: '', label: 'غير محدد' },
                ...(locations ?? []).map((location) => ({
                  value: String(location.id),
                  label: `${location.code} — ${location.name}`,
                })),
              ]}
            />
            <Select
              label="الموظف الفعلي"
              value={lineForm.physicalEmployeeId}
              onChange={(event) => set('physicalEmployeeId', event.target.value)}
              options={[
                { value: '', label: 'غير محدد' },
                ...(employees ?? []).map((employee) => ({
                  value: String(employee.id),
                  label: employee.name,
                })),
              ]}
            />
            <Select
              label="الإدارة الفعلية"
              value={lineForm.physicalDepartmentId}
              onChange={(event) => set('physicalDepartmentId', event.target.value)}
              options={[
                { value: '', label: 'غير محددة' },
                ...(departments ?? []).map((department) => ({
                  value: String(department.id),
                  label: department.name,
                })),
              ]}
            />
            <Input
              label="الرقم التسلسلي المرصود"
              value={lineForm.observedSerialNumber}
              onChange={(event) => set('observedSerialNumber', event.target.value)}
            />
          </div>
          <Input
            label="ملاحظات الفرق"
            value={lineForm.discrepancyNotes}
            onChange={(event) => set('discrepancyNotes', event.target.value)}
          />
          {recordLine.error || updateLine.error ? (
            <p role="alert" className="text-body-sm text-[var(--color-error)]">
              {getQueryErrorMessage(editing ? updateLine.error : recordLine.error)}
            </p>
          ) : null}
        </form>
      </Dialog>

      <Dialog
        open={importOpen}
        onClose={() => setImportOpen(false)}
        title="استيراد سطور الجرد"
        footer={
          <>
            <Button variant="ghost" onClick={() => setImportOpen(false)}>
              إلغاء
            </Button>
            <Button
              variant="primary"
              loading={importLines.isPending}
              disabled={!importFile}
              onClick={() => {
                if (!importFile) return;
                importLines.mutate(importFile, {
                  onSuccess: () => {
                    setImportOpen(false);
                    setImportFile(null);
                    refresh();
                  },
                });
              }}
            >
              استيراد
            </Button>
          </>
        }
      >
        <div className="flex flex-col gap-3">
          <p className="text-body-sm text-[var(--color-on-surface-variant)]">
            ملف xlsx بحجم أقصى 5 ميجابايت. لا تُحفظ أي سطور إذا فشل أي صف.
          </p>
          <input
            type="file"
            accept=".xlsx"
            aria-label="ملف استيراد الجرد"
            onChange={(event) => setImportFile(event.target.files?.[0] ?? null)}
          />
          {importFile ? (
            <p className="text-body-sm text-[var(--color-on-surface)]">{importFile.name}</p>
          ) : null}
          {importErrors.length > 0 ? (
            <ul className="flex flex-col gap-1 text-body-sm text-[var(--color-error)]">
              {importErrors.slice(0, 20).map((message) => (
                <li key={message} dir="ltr" className="text-start">
                  {message}
                </li>
              ))}
            </ul>
          ) : importLines.error ? (
            <p role="alert" className="text-body-sm text-[var(--color-error)]">
              {getQueryErrorMessage(importLines.error)}
            </p>
          ) : null}
        </div>
      </Dialog>

      <ConfirmDialog
        open={confirmReview}
        onClose={() => setConfirmReview(false)}
        onConfirm={() =>
          review.mutate(count.rowVersion, { onSuccess: () => setConfirmReview(false) })
        }
        title="مراجعة الجرد"
        message="بعد المراجعة يصبح الجرد جاهزاً للإكمال. هل تريد المتابعة؟"
        confirmLabel="مراجعة"
        loading={review.isPending}
      />

      <ConfirmDialog
        open={!!confirmDelete}
        onClose={() => setConfirmDelete(null)}
        onConfirm={() => {
          if (!confirmDelete) return;
          removeLine.mutate(
            { lineId: confirmDelete.id, rowVersion: confirmDelete.rowVersion },
            { onSuccess: () => setConfirmDelete(null) },
          );
        }}
        title="حذف سطر الجرد"
        message="سيُحذف هذا السطر من الجرد. لا يمكن التراجع."
        confirmLabel="حذف"
        destructive
        loading={removeLine.isPending}
      />
    </OperationDetailShell>
  );
}
