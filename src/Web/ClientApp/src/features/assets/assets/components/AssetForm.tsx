import { useEffect, useMemo, useState } from 'react';
import { useForm, useWatch, Controller } from 'react-hook-form';
import { zodResolver } from '@hookform/resolvers/zod';
import { ClipboardList, History, Images, X } from 'lucide-react';
import { Alert, Badge, Button, Card, EmptyState, Input, MoneyDisplay, Select, StatusBadge, Tabs, Textarea } from '@/components/ui';
import { DatePicker } from '@/components/ui/DatePicker';
import { AttachmentsPanel } from '@/components/DocumentsAttachmentsPanel';
import { FileUploadZone } from '@/components/FileUploadZone';
import { notify } from '@/features/notifications/notify';
import { formatFileSize } from '@/shared/utils/file-utils';
import { createAssetSchema, updateAssetSchema, type UpdateAssetInput } from '../shared/schemas';
import { type AssetAttributeValueInput, type AssetDetail } from '../shared/types';
import { getAssetStatusBadge } from '../../shared/status';
import { handleApiError } from '@/shared/api/result-to-ui';
import { getQueryErrorMessage } from '@/shared/api/query-error';
import { useAssetGroupDetail } from '../../asset-groups/hooks/useAssetGroups';
import {
  AssetAttributeInputs,
  buildAttributeValues,
  findMissingRequiredAttributes,
  sortAttributeBindings,
  stateFromExistingValues,
  type AssetAttributeInputState,
} from './AssetAttributeInputs';
import { AssetDepreciationTable } from './AssetDepreciationTable';
import { AssetTransactionsTable } from './AssetTransactionsTable';

export type AssetFormValues = UpdateAssetInput;
export type AssetFormMode = 'create' | 'edit' | 'detail';

interface NumberOption {
  value: number;
  label: string;
}

interface AssetFormProps {
  mode?: AssetFormMode;
  initialData?: AssetDetail;
  onSubmit?: (data: AssetFormValues, attributeValues: AssetAttributeValueInput[], files: File[]) => Promise<unknown>;
  onSuccess?: () => void;
  onCancel?: () => void;
  isPending?: boolean;
  categoryOptions?: NumberOption[];
  locationOptions?: NumberOption[];
  employeeOptions?: NumberOption[];
  formId?: string;
  showActions?: boolean;
}

const LOCKED_STATUSES = ['Active', 'UnderMaintenance', 'Disposed', 'WrittenOff'];

const toOptionalNumber = (value: unknown) =>
  value === '' || value === null || value === undefined ? undefined : Number(value);

function toOptions(options: NumberOption[]) {
  return options.map((option) => ({ value: String(option.value), label: option.label }));
}

function DetailField({
  label,
  value,
  ltr,
  className,
}: {
  label: string;
  value: string | number | null | undefined;
  ltr?: boolean;
  className?: string;
}) {
  const text = value === null || value === undefined || value === '' ? '—' : String(value);
  return (
    <div className={['flex flex-col gap-1', className ?? ''].filter(Boolean).join(' ')}>
      <span className="text-label-md text-[var(--color-on-surface)]">{label}</span>
      <div
        dir={ltr ? 'ltr' : undefined}
        title={text}
        className={[
          'flex h-[var(--density-compact-control-height)] items-center rounded-lg border-2 border-[var(--color-container-border)] bg-[var(--color-surface-container-low)] px-3 text-sm text-[var(--color-on-surface)]',
          ltr ? 'tabular-nums font-mono' : '',
        ].filter(Boolean).join(' ')}
      >
        <span className="truncate">{text}</span>
      </div>
    </div>
  );
}

function Field({
  detail,
  label,
  value,
  ltr,
  className,
  children,
}: {
  detail: boolean;
  label: string;
  value?: string | number | null;
  ltr?: boolean;
  className?: string;
  children: React.ReactNode;
}) {
  if (detail) return <DetailField label={label} value={value} ltr={ltr} className={className} />;
  return <div className={className}>{children}</div>;
}

export function AssetForm({
  mode = 'create',
  initialData,
  onSubmit,
  onSuccess,
  onCancel,
  isPending,
  categoryOptions = [],
  locationOptions = [],
  employeeOptions = [],
  formId = 'asset-form',
  showActions = true,
}: AssetFormProps) {
  const isDetail = mode === 'detail';
  const isEdit = !!initialData;
  const [activeTab, setActiveTab] = useState('main');
  const [submitting, setSubmitting] = useState(false);
  const isLocked = isEdit && LOCKED_STATUSES.includes(initialData!.status);
  const statusBadge = initialData ? getAssetStatusBadge(initialData.status) : null;

  const {
    register,
    handleSubmit,
    setError,
    clearErrors,
    control,
    setValue,
    getValues,
    formState: { errors },
  } = useForm<AssetFormValues>({
    resolver: zodResolver(
      isEdit ? updateAssetSchema : (createAssetSchema as unknown as typeof updateAssetSchema)
    ),
    defaultValues: initialData
      ? {
          name: initialData.name,
          description: initialData.description ?? '',
          assetGroupId: initialData.assetGroupId,
          locationId: initialData.locationId ?? undefined,
          employeeId: initialData.employeeId ?? undefined,
          assetTag: initialData.assetTag ?? '',
          barcode: initialData.barcode ?? '',
          serialNumber: initialData.serialNumber ?? '',
          notes: initialData.notes ?? '',
          condition: (initialData.condition as UpdateAssetInput['condition']) ?? undefined,
          availableForUseDate: initialData.availableForUseDate ?? undefined,
          usefulLifeYears: initialData.usefulLifeYears ?? undefined,
          quantity: initialData.quantity ?? 1,
          rowVersion: initialData.rowVersion,
        }
      : {
          name: '',
          description: '',
          assetTag: '',
          barcode: '',
          serialNumber: '',
          notes: '',
          quantity: 1,
        },
  });
  const selectedGroupId = Number(useWatch({ control, name: 'assetGroupId' })) || 0;
  const { data: groupDetail, isLoading: groupLoading, error: groupError } = useAssetGroupDetail(selectedGroupId);
  const attributeBindings = useMemo(
    () => sortAttributeBindings(groupDetail?.attributeBindings ?? []),
    [groupDetail]
  );

  // Q13: the group's default useful life prefills the field on creation, still editable.
  useEffect(() => {
    if (isEdit) return;
    if (!selectedGroupId) return;
    const current = getValues('usefulLifeYears');
    if (current !== undefined && current !== null) return;
    const candidate = groupDetail?.defaultUsefulLifeYears;
    if (candidate) setValue('usefulLifeYears', candidate, { shouldDirty: false });
  }, [selectedGroupId, groupDetail, isEdit, getValues, setValue]);

  const [attributeSeed, setAttributeSeed] = useState<{ key: string; values: AssetAttributeInputState }>({
    key: 'none',
    values: {},
  });
  const [pendingFiles, setPendingFiles] = useState<File[]>([]);

  const attributesSeedKey =
    initialData && groupDetail && groupDetail.id === initialData.assetGroupId
      ? `asset-${initialData.id}-group-${groupDetail.id}`
      : `group-${selectedGroupId}`;

  if (attributeSeed.key !== attributesSeedKey) {
    const values =
      initialData && groupDetail && groupDetail.id === initialData.assetGroupId
        ? stateFromExistingValues(attributeBindings, initialData.attributeValues ?? [])
        : {};
    setAttributeSeed({ key: attributesSeedKey, values });
  }

  const updateAttributeValue = (definitionId: number, value: AssetAttributeInputState[number]) =>
    setAttributeSeed((previous) => ({
      ...previous,
      values: { ...previous.values, [definitionId]: value },
    }));

  const updateValueNumbers = { setValueAs: toOptionalNumber };

  const submit = async (data: AssetFormValues) => {
    if (!onSubmit) return;
    clearErrors('root');
    const missingAttributes = findMissingRequiredAttributes(attributeBindings, attributeSeed.values);
    if (missingAttributes.length > 0) {
      setError('root', { message: `المواصفات المطلوبة: ${missingAttributes.join('، ')}` });
      setActiveTab('attributes');
      return;
    }
    setSubmitting(true);
    try {
      await onSubmit(data, buildAttributeValues(attributeBindings, attributeSeed.values), pendingFiles);
      onSuccess?.();
    } catch (err) {
      handleApiError(err, setError);
    } finally {
      setSubmitting(false);
    }
  };

  const groupLabel =
    initialData?.assetGroupName ?? categoryOptions.find((option) => option.value === initialData?.assetGroupId)?.label;
  const locationLabel =
    initialData?.locationName ?? locationOptions.find((option) => option.value === initialData?.locationId)?.label;
  const employeeLabel =
    initialData?.employeeName ?? employeeOptions.find((option) => option.value === initialData?.employeeId)?.label;

  const mainCard = (
    <Card>

      <div className="grid grid-cols-1 gap-3 sm:grid-cols-12">
        {(isEdit || isDetail) && (
          <Field detail={isDetail} label="الكود" value={initialData?.code} ltr className="sm:col-span-2">
            <Input label="الكود" value={initialData?.code ?? ''} disabled readOnly dir="ltr" className="tabular-nums font-mono" />
          </Field>
        )}
        <Field detail={isDetail} label="اسم الأصل" value={initialData?.name} className="sm:col-span-2">
          <Input label="اسم الأصل" {...register('name')} error={errors.name?.message} required disabled={isDetail} />
        </Field>
        <Field detail={isDetail} label="الكمية" value={initialData?.quantity} className="sm:col-span-1">
          <Input
            label="الكمية"
            type="number"
            min={1}
            step={1}
            {...register('quantity')}
            error={errors.quantity?.message}
            required
            disabled={isDetail || isLocked}
            title={isLocked && !isDetail ? 'لا يمكن تعديل كمية أصل مسجَّل' : undefined}
          />
        </Field>
        <Field detail={isDetail} label="المجموعة" value={groupLabel} className="sm:col-span-3">
          <Select
            label="المجموعة"
            {...register('assetGroupId', updateValueNumbers)}
            options={[{ value: '', label: 'اختر المجموعة' }, ...toOptions(categoryOptions)]}
            error={errors.assetGroupId?.message}
            required
            disabled={isLocked || isDetail}
          />
        </Field>
        <Field detail={isDetail} label="الموقع" value={locationLabel} className={isEdit || isDetail ? 'sm:col-span-2' : 'sm:col-span-3'}>
          <Select
            label="الموقع"
            {...register('locationId', updateValueNumbers)}
            options={[{ value: '', label: 'اختر الموقع' }, ...toOptions(locationOptions)]}
            disabled={isDetail || isLocked}
          />
        </Field>
        <Field detail={isDetail} label="الحارس" value={employeeLabel} className={isEdit || isDetail ? 'sm:col-span-2' : 'sm:col-span-3'}>
          <Select
            label="الحارس"
            {...register('employeeId', updateValueNumbers)}
            options={[{ value: '', label: 'اختر الحارس' }, ...toOptions(employeeOptions)]}
            disabled={isDetail || isLocked}
          />
        </Field>
        <Field detail={isDetail} label="الوصف" value={initialData?.description} className="sm:col-span-6">
          <Textarea
            label="الوصف"
            {...register('description')}
            error={errors.description?.message}
            rows={1}
            disabled={isDetail}
            className="!min-h-0 h-[var(--density-comfortable-control-height)] resize-none"
          />
        </Field>
        <Field detail={isDetail} label="ملاحظات" value={initialData?.notes} className="sm:col-span-6">
          <Textarea
            label="ملاحظات"
            {...register('notes')}
            error={errors.notes?.message}
            rows={1}
            disabled={isDetail}
            className="!min-h-0 h-[var(--density-comfortable-control-height)] resize-none"
          />
        </Field>
        <Field detail={isDetail} label="الوسم" value={initialData?.assetTag} className={isEdit || isDetail ? 'sm:col-span-3' : 'sm:col-span-4'}>
          <Input label="الوسم" {...register('assetTag')} disabled={isDetail} />
        </Field>
        <Field detail={isDetail} label="الباركود" value={initialData?.barcode} ltr className={isEdit || isDetail ? 'sm:col-span-3' : 'sm:col-span-4'}>
          <Input label="الباركود" {...register('barcode')} dir="ltr" className="tabular-nums font-mono" disabled={isDetail} />
        </Field>
        <Field detail={isDetail} label="الرقم التسلسلي" value={initialData?.serialNumber} ltr className={isEdit || isDetail ? 'sm:col-span-3' : 'sm:col-span-4'}>
          <Input label="الرقم التسلسلي" {...register('serialNumber')} dir="ltr" className="tabular-nums font-mono" disabled={isDetail} />
        </Field>
        <Field detail={isDetail} label="الحالة الفنية" value={initialData?.condition} className="sm:col-span-3">
          <Select
            label="الحالة الفنية"
            {...register('condition')}
            options={[
              { value: '', label: 'اختر الحالة' },
              { value: 'Serviceable', label: 'صالح للخدمة' },
              { value: 'NeedsRepair', label: 'يحتاج إصلاح' },
              { value: 'OutOfService', label: 'خارج الخدمة' },
              { value: 'Defective', label: 'معيب' },
            ]}
            disabled={isDetail || isLocked}
          />
        </Field>
        <Field detail={isDetail} label="تاريخ الجاهزية للاستخدام" value={initialData?.availableForUseDate} className="sm:col-span-3">
          <Controller
            control={control}
            name="availableForUseDate"
            render={({ field }) => (
              <DatePicker
                label="تاريخ الجاهزية للاستخدام"
                value={field.value ?? ''}
                onChange={(value) => field.onChange(value || undefined)}
                disabled={isDetail || isLocked}
              />
            )}
          />
        </Field>
        <Field detail={isDetail} label="العمر الإنتاجي (سنوات)" value={initialData?.usefulLifeYears} className="sm:col-span-3">
          <Input
            type="number"
            min={1}
            label="العمر الإنتاجي"
            {...register('usefulLifeYears', { setValueAs: (v: unknown) => (v === '' || v === null || v === undefined ? undefined : Number(v)) })}
            error={errors.usefulLifeYears?.message}
            disabled={isDetail || isLocked}
          />
        </Field>
        {isEdit && statusBadge && (
          <div className="flex flex-col gap-1 sm:col-span-3">
            <span className="text-label-md text-[var(--color-on-surface)]">الحالة</span>
            <div className="flex min-h-[var(--density-comfortable-control-height)] items-center">
              <StatusBadge variant={statusBadge.variant}>{statusBadge.label}</StatusBadge>
            </div>
          </div>
        )}
        {isDetail && (
          <DetailField label="القسم الحالي" value={initialData?.currentDepartment} className="sm:col-span-3" />
        )}
      </div>
      {isDetail && (
        <div className="mt-3 grid grid-cols-1 gap-3 border-t border-[var(--color-container-border)] pt-3 sm:grid-cols-4">
          <DetailField label="تاريخ الإنشاء" value={initialData?.created ? new Date(initialData.created).toLocaleDateString('ar') : undefined} />
          <DetailField label="أنشئ بواسطة" value={initialData?.createdBy} />
          <DetailField label="آخر تعديل" value={initialData?.lastModified ? new Date(initialData.lastModified).toLocaleDateString('ar') : undefined} />
          <DetailField label="عدّل بواسطة" value={initialData?.lastModifiedBy} />
        </div>
      )}
    </Card>
  );

  const depreciationCard = (
    <Card>
      <h3 className="mb-3 text-base font-semibold text-[var(--color-on-surface)]">الإهلاك</h3>
      {(isEdit || isDetail) ? (
        <div className="grid grid-cols-1 gap-3 sm:grid-cols-12">
          <div className="flex flex-col gap-1 sm:col-span-3">
            <span className="text-label-md text-[var(--color-on-surface)]">الإهلاك المتراكم</span>
            <div className="flex min-h-[var(--density-comfortable-control-height)] items-center text-sm text-[var(--color-on-surface)]">
              <MoneyDisplay value={initialData?.valuation?.accumulatedDepreciation ?? 0} />
            </div>
          </div>
          <div className="flex flex-col gap-1 sm:col-span-3">
            <span className="text-label-md text-[var(--color-on-surface)]">إضافات التكلفة</span>
            <div className="flex min-h-[var(--density-comfortable-control-height)] items-center text-sm text-[var(--color-on-surface)]">
              <MoneyDisplay value={initialData?.valuation?.netCostAddition ?? 0} />
            </div>
          </div>
          <div className="flex flex-col gap-1 sm:col-span-3">
            <span className="text-label-md text-[var(--color-on-surface)]">القيمة الحالية</span>
            <div className="flex min-h-[var(--density-comfortable-control-height)] items-center text-sm text-[var(--color-on-surface)]">
              <MoneyDisplay value={initialData?.valuation?.currentValue ?? 0} />
            </div>
          </div>
          <DetailField label="تاريخ آخر إهلاك" value={initialData?.valuation?.lastDepreciationDate} className="sm:col-span-3" />
          <div className="flex flex-col gap-1 sm:col-span-3">
            <span className="text-label-md text-[var(--color-on-surface)]">مُهلاك بالكامل</span>
            <div className="flex min-h-[var(--density-comfortable-control-height)] items-center">
              <Badge variant={initialData?.valuation?.isFullyDepreciated ? 'success' : 'default'}>
                {initialData?.valuation?.isFullyDepreciated ? 'نعم' : 'لا'}
              </Badge>
            </div>
          </div>
        </div>
      ) : (
        <EmptyState message="تظهر معلومات الإهلاك بعد إنشاء الأصل" />
      )}
      {(isEdit || isDetail) && (
        <div className="mt-4 border-t border-[var(--color-container-border)] pt-3">
          <AssetDepreciationTable assetId={initialData!.id} />
        </div>
      )}
    </Card>
  );

  const movementsCard = (
    <Card>
      <h3 className="mb-3 text-base font-semibold text-[var(--color-on-surface)]">حركة الأصل</h3>
      {isEdit || isDetail ? (
        <AssetTransactionsTable assetId={initialData!.id} />
      ) : (
        <EmptyState message="تُسجَّل حركات الأصل بعد إنشائه" />
      )}
    </Card>
  );

  const attributesCard = (
    <Card>
      <h3 className="mb-3 text-base font-semibold text-[var(--color-on-surface)]">المواصفات</h3>
      {selectedGroupId === 0 ? (
        <EmptyState message="اختر المجموعة أولاً لعرض المواصفات" />
      ) : groupLoading ? (
        <div className="p-4 text-sm text-[var(--color-on-surface-variant)]">جاري تحميل المواصفات...</div>
      ) : groupError ? (
        <Alert variant="error" role="alert">{getQueryErrorMessage(groupError)}</Alert>
      ) : (
        <AssetAttributeInputs
          bindings={attributeBindings}
          values={attributeSeed.values}
          onChange={updateAttributeValue}
          disabled={isDetail || isLocked}
        />
      )}
    </Card>
  );

  const attachmentsCard =
    isEdit || isDetail ? (
      <AttachmentsPanel documentType="Asset" documentId={initialData!.id} />
    ) : (
      <Card>
        <div className="space-y-3">
          <p className="text-sm text-[var(--color-on-surface-variant)]">
            ستُرفع الملفات تلقائياً بعد إنشاء الأصل.
          </p>
          <FileUploadZone
            onUpload={async (file) => {
              setPendingFiles((previous) => [...previous, file]);
              notify({ type: 'info', title: 'سيتم رفع الملف بعد إنشاء الأصل' });
            }}
          />
          {pendingFiles.length > 0 && (
            <ul className="space-y-2">
              {pendingFiles.map((file, index) => (
                <li
                  key={`${file.name}-${index}`}
                  className="space-y-2 rounded-lg bg-[var(--color-surface-container)] p-3"
                >
                  <div className="min-w-0 flex-1">
                    <p className="truncate text-sm font-medium">{file.name}</p>
                    <p className="text-xs text-[var(--color-on-surface-variant)]">{formatFileSize(file.size)}</p>
                  </div>
                  <Button
                    type="button"
                    variant="ghost"
                    size="icon"
                    title="إزالة"
                    onClick={() => setPendingFiles((files) => files.filter((_, fileIndex) => fileIndex !== index))}
                  >
                    <X size={14} className="text-[var(--color-error)]" />
                  </Button>
                </li>
              ))}
            </ul>
          )}
        </div>
      </Card>
    );

  return (
    <form id={formId} onSubmit={handleSubmit(submit)} className="flex flex-col gap-4" aria-label="نموذج الأصل">
      {errors.root && (
        <Alert variant="error" role="alert">{errors.root.message}</Alert>
      )}

      {mainCard}

      <Tabs
        value={activeTab}
        onChange={setActiveTab}
        tabs={[
          {
            key: 'depreciation',
            label: 'الإهلاك',
            content: depreciationCard,
          },
          {
            key: 'movements',
            label: 'حركة الأصل',
            icon: <History size={15} />,
            content: movementsCard,
          },
          {
            key: 'attributes',
            label: `المواصفات (${attributeBindings.length})`,
            icon: <ClipboardList size={15} />,
            content: attributesCard,
          },
          {
            key: 'attachments',
            label: 'الصور والمرفقات',
            icon: <Images size={15} />,
            content: attachmentsCard,
          },
        ]}
      />

      {!isDetail && showActions && (
        <div className="flex justify-end gap-2">
          {onCancel && (
            <Button type="button" variant="ghost" onClick={onCancel}>إلغاء</Button>
          )}
          <Button type="submit" variant="primary" loading={isPending || submitting}>
            {isEdit ? 'حفظ التعديلات' : 'إنشاء الأصل'}
          </Button>
        </div>
      )}
    </form>
  );
}
