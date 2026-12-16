import { useForm, useFieldArray } from 'react-hook-form';
import { zodResolver } from '@hookform/resolvers/zod';
import { Button, Card, Input, Select, Textarea, Combobox, EmptyState, Alert } from '@/components/ui';
import { Plus, Trash2 } from 'lucide-react';
import { createPurchaseRequestSchema, type CreatePurchaseRequestFormData } from '../shared/schemas';
import { purchaseRequestPriorityLabels } from '../shared/types';
import { handleApiError } from '@/shared/api/result-to-ui';
import { DetailField } from '@/components/DetailField';
import type { ComboboxOption } from '@/components/ui/Combobox';

const priorityOptions = Object.entries(purchaseRequestPriorityLabels).map(([value, label]) => ({
  value,
  label,
}));

interface PurchaseRequestFormProps {
  initialData?: {
    requestDate: string;
    requiredDate?: string | null;
    departmentId?: number | null;
    costCenterId?: number | null;
    requesterName: string;
    priority: string;
    notes?: string | null;
    lines: Array<{
      itemId: number;
      unitId: number;
      requestedQuantity: number;
      unitCostEstimate?: number | null;
      notes?: string | null;
    }>;
  };
  onSubmit: (data: CreatePurchaseRequestFormData) => Promise<unknown>;
  onCancel: () => void;
  isPending?: boolean;
  readOnly?: boolean;
  constrainHeader?: boolean;
  isCreate?: boolean;
  formId?: string;
  showActions?: boolean;
  itemOptions: ComboboxOption[];
  unitOptions: ComboboxOption[];
  departmentOptions: ComboboxOption[];
  costCenterOptions: ComboboxOption[];
}

export function PurchaseRequestForm({
  initialData,
  onSubmit,
  onCancel,
  isPending = false,
  readOnly = false,
  constrainHeader = false,
  isCreate = false,
  formId = 'purchase-request-form',
  showActions = true,
  itemOptions,
  unitOptions,
  departmentOptions,
  costCenterOptions,
}: PurchaseRequestFormProps) {
  const {
    register,
    control,
    handleSubmit,
    watch,
    setValue,
    setError,
    clearErrors,
    formState: { errors },
  } = useForm<CreatePurchaseRequestFormData>({
    resolver: zodResolver(createPurchaseRequestSchema),
    defaultValues: initialData
      ? {
          requestDate: initialData.requestDate,
          requiredDate: initialData.requiredDate ?? null,
          departmentId: initialData.departmentId ?? null,
          costCenterId: initialData.costCenterId ?? null,
          requesterName: initialData.requesterName,
          priority: initialData.priority as 'Low' | 'Normal' | 'High' | 'Urgent',
          notes: initialData.notes ?? null,
          lines: initialData.lines.map((l) => ({
            itemId: l.itemId,
            unitId: l.unitId,
            requestedQuantity: l.requestedQuantity,
            unitCostEstimate: l.unitCostEstimate ?? null,
            notes: l.notes ?? null,
          })),
        }
      : {
          requestDate: new Date().toISOString().split('T')[0],
          requesterName: '',
          priority: 'Normal',
          lines: [],
        },
  });

  const { fields, append, remove } = useFieldArray({
    control,
    name: 'lines',
  });

  const watchedLines = watch('lines');
  const estimatedTotal = watchedLines.reduce(
    (sum, line) => sum + (line.unitCostEstimate ?? 0) * (line.requestedQuantity ?? 0),
    0,
  );

  function addLine() {
    append({ itemId: 0, unitId: 0, requestedQuantity: 1, unitCostEstimate: null, notes: null }, { shouldFocus: false });
  }

  const submit = handleSubmit(async (data) => {
    clearErrors('root');
    try {
      await onSubmit(data);
    } catch (error) {
      handleApiError(error, setError);
    }
  });

  if (readOnly) {
    const itemMap = new Map(itemOptions.map((o) => [o.value, o.label]));
    const unitMap = new Map(unitOptions.map((o) => [o.value, o.label]));
    const departmentLabel =
      departmentOptions.find((d) => d.value === String(initialData!.departmentId))?.label ??
      `#${initialData!.departmentId}`;
    const costCenterLabel =
      costCenterOptions.find((c) => c.value === String(initialData!.costCenterId))?.label ??
      `#${initialData!.costCenterId}`;

    return (
      <div className="space-y-4">
        <Card>
          <h2 className="text-label-md mb-4 text-[var(--color-on-surface)]">بيانات طلب الشراء</h2>
          <div className="grid grid-cols-1 gap-3 sm:grid-cols-12">
            <DetailField
              label="تاريخ الطلب"
              value={new Date(initialData!.requestDate).toLocaleDateString('ar-YE')}
              className="sm:col-span-6"
            />
            {initialData!.requiredDate ? (
              <DetailField
                label="التاريخ المطلوب"
                value={new Date(initialData!.requiredDate).toLocaleDateString('ar-YE')}
                className="sm:col-span-6"
              />
            ) : null}
            {initialData!.departmentId ? (
              <DetailField label="القسم" value={departmentLabel} className="sm:col-span-6" />
            ) : null}
            {initialData!.costCenterId ? (
              <DetailField label="مركز التكلفة" value={costCenterLabel} className="sm:col-span-6" />
            ) : null}
            <DetailField label="مقدم الطلب" value={initialData!.requesterName} className="sm:col-span-6" />
            <DetailField
              label="الأولوية"
              value={purchaseRequestPriorityLabels[initialData!.priority as keyof typeof purchaseRequestPriorityLabels]}
              className="sm:col-span-6"
            />
            {initialData!.notes ? (
              <DetailField label="ملاحظات" value={initialData!.notes} className="sm:col-span-12" />
            ) : null}
          </div>
        </Card>

        <Card>
          <div className="flex items-center justify-between mb-4">
            <h2 className="text-label-md text-[var(--color-on-surface)]">بنود الطلب</h2>
            <span className="text-sm text-[var(--color-on-surface-variant)]">{initialData!.lines.length} بند</span>
          </div>
          {initialData!.lines.length === 0 ? (
            <EmptyState message="لا توجد بنود" />
          ) : (
            <div className="overflow-x-auto border border-[var(--color-outline-variant)] rounded-xl">
              <table className="w-full text-sm border-collapse">
                <thead>
                  <tr className="border-b-2 border-[var(--color-outline-variant)] bg-[var(--color-surface-container-low)]">
                    <th className="text-start px-4 py-3 font-semibold w-10">#</th>
                    <th className="text-start px-4 py-3 font-semibold">الصنف</th>
                    <th className="text-start px-4 py-3 font-semibold">الوحدة</th>
                    <th className="text-start px-4 py-3 font-semibold">الكمية</th>
                    <th className="text-start px-4 py-3 font-semibold">سعر الوحدة</th>
                    <th className="text-start px-4 py-3 font-semibold">الإجمالي</th>
                    {initialData!.lines.some((l) => l.notes) && (
                      <th className="text-start px-4 py-3 font-semibold">ملاحظات</th>
                    )}
                  </tr>
                </thead>
                <tbody>
                  {initialData!.lines.map((line, idx) => {
                    const lineTotal = (line.unitCostEstimate ?? 0) * (line.requestedQuantity ?? 0);
                    return (
                      <tr key={idx} className="border-b border-[var(--color-outline-variant)] last:border-b-0">
                        <td className="px-4 py-3 text-[var(--color-on-surface-variant)]">{idx + 1}</td>
                        <td className="px-4 py-3">{itemMap.get(String(line.itemId)) ?? `بند #${line.itemId}`}</td>
                        <td className="px-4 py-3">{unitMap.get(String(line.unitId)) ?? `وحدة #${line.unitId}`}</td>
                        <td className="px-4 py-3 tabular-nums">{line.requestedQuantity}</td>
                        <td className="px-4 py-3 tabular-nums font-mono">
                          {line.unitCostEstimate != null ? line.unitCostEstimate.toLocaleString('ar-YE') : '-'}
                        </td>
                        <td className="px-4 py-3 tabular-nums font-mono">
                          {lineTotal > 0 ? lineTotal.toLocaleString('ar-YE') : '-'}
                        </td>
                        {initialData!.lines.some((l) => l.notes) && (
                          <td className="px-4 py-3 text-[var(--color-on-surface-variant)]">{line.notes ?? '-'}</td>
                        )}
                      </tr>
                    );
                  })}
                </tbody>
                <tfoot>
                  <tr className="bg-[var(--color-surface-container-low)] font-semibold border-t-2 border-[var(--color-outline-variant)]">
                    <td colSpan={5} className="px-4 py-3 text-start">الإجمالي التقديري</td>
                    <td className="px-4 py-3 tabular-nums font-mono font-bold">
                      {estimatedTotal > 0 ? estimatedTotal.toLocaleString('ar-YE') : '-'}
                    </td>
                    {initialData!.lines.some((l) => l.notes) && <td />}
                  </tr>
                </tfoot>
              </table>
            </div>
          )}
        </Card>
      </div>
    );
  }

  return (
    <form id={formId} onSubmit={submit} aria-label="طلب شراء">
      <Card className={constrainHeader ? 'mb-6 mx-auto w-full max-w-6xl' : 'mb-6'}>
        <h2 className="text-label-md mb-4 text-[var(--color-on-surface)]">بيانات طلب الشراء</h2>
        <div className="grid grid-cols-2 md:grid-cols-10 gap-2">
          <Input
            size="compact"
            className="col-span-2 md:col-span-2"
            label="تاريخ الطلب"
            required
            type="date"
            {...register('requestDate')}
            error={errors.requestDate?.message}
          />
          <Input
            size="compact"
            className="col-span-2 md:col-span-2"
            label="التاريخ المطلوب"
            type="date"
            {...register('requiredDate')}
            error={errors.requiredDate?.message}
          />
          <div className="col-span-2 md:col-span-2">
            <Select
              label="الأولوية"
              required
              options={priorityOptions}
              {...register('priority')}
              error={errors.priority?.message}
            />
          </div>
          <Combobox
            size="compact"
            className="col-span-2 md:col-span-2"
            label="القسم"
            options={departmentOptions}
            value={String(watch('departmentId') || '')}
            onChange={(val) => setValue('departmentId', Number(val) || null)}
            placeholder="اختر القسم..."
            searchPlaceholder="بحث..."
            error={errors.departmentId?.message}
          />
          <Combobox
            size="compact"
            className="col-span-2 md:col-span-2"
            label="مركز التكلفة"
            options={costCenterOptions}
            value={String(watch('costCenterId') || '')}
            onChange={(val) => setValue('costCenterId', Number(val) || null)}
            placeholder="اختر مركز التكلفة..."
            searchPlaceholder="بحث..."
            error={errors.costCenterId?.message}
          />
          <Input
            size="compact"
            className="col-span-2 md:col-span-5"
            label="مقدم الطلب"
            required
            {...register('requesterName')}
            error={errors.requesterName?.message}
          />
          <Textarea
            size="compact"
            className="col-span-2 md:col-span-10"
            label="ملاحظات"
            rows={1}
            {...register('notes')}
            error={errors.notes?.message}
          />
        </div>
      </Card>

      <Card className="mb-6">
        <div className="flex items-center justify-between mb-4">
          <h2 className="text-label-md text-[var(--color-on-surface)]">بنود الطلب</h2>
          <Button type="button" variant="outline" size="sm" onClick={addLine} aria-label="إضافة بند">
            <Plus className="h-4 w-4 ms-2" /> إضافة بند
          </Button>
        </div>
        {errors.lines?.message && (
          <p className="text-body-sm text-[var(--color-error)] mb-4" role="alert">{errors.lines.message}</p>
        )}
        {fields.length === 0 ? (
          <EmptyState message="لا توجد بنود. اضغط &quot;إضافة بند&quot; لإضافة بند أول." />
        ) : (
          <>
            <div className="overflow-x-auto border border-[var(--color-outline-variant)] rounded-xl">
              <table className="w-full text-sm border-collapse">
                <thead>
                  <tr className="border-b-2 border-[var(--color-outline-variant)] bg-[var(--color-surface-container-low)]">
                    <th className="text-start px-3 py-3 font-semibold w-10">#</th>
                    <th className="text-start px-3 py-3 font-semibold w-[30%]">الصنف</th>
                    <th className="text-start px-3 py-3 font-semibold w-[18%]">الوحدة</th>
                    <th className="text-start px-3 py-3 font-semibold w-[12%]">الكمية</th>
                    <th className="text-start px-3 py-3 font-semibold w-[14%]">تقدير سعر الوحدة</th>
                    <th className="text-start px-3 py-3 font-semibold w-[14%]">الإجمالي</th>
                    <th className="text-start px-3 py-3 font-semibold w-[10%]">ملاحظات</th>
                    <th className="w-12" />
                  </tr>
                </thead>
                <tbody>
                  {fields.map((field, index) => {
                    const lineTotal = (watchedLines[index]?.unitCostEstimate ?? 0) * (watchedLines[index]?.requestedQuantity ?? 0);
                    return (
                      <tr key={field.id} className="border-b border-[var(--color-outline-variant)] last:border-b-0 hover:bg-[color-mix(in_srgb,var(--color-primary-container)_3%,transparent)]">
                        <td className="px-3 py-3 text-[var(--color-on-surface-variant)]">{index + 1}</td>
                        <td className="px-3 py-3">
                          <Combobox
                            options={itemOptions}
                            value={String(field.itemId || '')}
                            onChange={(val) => setValue(`lines.${index}.itemId`, Number(val))}
                            placeholder="اختر الصنف..."
                            searchPlaceholder="بحث..."
                            error={errors.lines?.[index]?.itemId?.message}
                          />
                        </td>
                        <td className="px-3 py-3">
                          <Combobox
                            options={unitOptions}
                            value={String(field.unitId || '')}
                            onChange={(val) => setValue(`lines.${index}.unitId`, Number(val))}
                            placeholder="اختر الوحدة..."
                            searchPlaceholder="بحث..."
                            error={errors.lines?.[index]?.unitId?.message}
                          />
                        </td>
                        <td className="px-3 py-3">
                          <Input
                            type="number"
                            min="0.01"
                            step="0.01"
                            {...register(`lines.${index}.requestedQuantity`, { valueAsNumber: true })}
                            error={errors.lines?.[index]?.requestedQuantity?.message}
                          />
                        </td>
                        <td className="px-3 py-3">
                          <Input
                            type="number"
                            min="0"
                            step="0.01"
                            {...register(`lines.${index}.unitCostEstimate`, { valueAsNumber: true })}
                            error={errors.lines?.[index]?.unitCostEstimate?.message}
                          />
                        </td>
                        <td className="px-3 py-3 tabular-nums font-mono text-[var(--color-on-surface-variant)]">
                          {lineTotal > 0 ? lineTotal.toLocaleString('ar-YE') : '-'}
                        </td>
                        <td className="px-3 py-3">
                          <Input
                            {...register(`lines.${index}.notes`)}
                            error={errors.lines?.[index]?.notes?.message}
                          />
                        </td>
                        <td className="px-3 py-3">
                          <Button
                            type="button"
                            variant="ghost"
                            size="icon"
                            onClick={() => remove(index)}
                            aria-label="حذف البند"
                          >
                            <Trash2 className="h-4 w-4 text-[var(--color-error)]" />
                          </Button>
                        </td>
                      </tr>
                    );
                  })}
                </tbody>
                <tfoot>
                  <tr className="bg-[var(--color-surface-container-low)] font-semibold border-t-2 border-[var(--color-outline-variant)]">
                    <td colSpan={5} className="px-3 py-3 text-start">الإجمالي التقديري</td>
                    <td className="px-3 py-3 tabular-nums font-mono font-bold">
                      {estimatedTotal > 0 ? estimatedTotal.toLocaleString('ar-YE') : '-'}
                    </td>
                    <td colSpan={2} />
                  </tr>
                </tfoot>
              </table>
            </div>
            <p className="text-xs text-[var(--color-on-surface-variant)] mt-2">
              * الحقول المطلوبة — يجب اختيار الصنف والوحدة والكمية لكل صنف
            </p>
          </>
        )}
      </Card>

      {errors.root?.message && (
        <Alert variant="error" role="alert" className="mb-4">{errors.root.message}</Alert>
      )}

      {showActions && (
        <div className="flex justify-end gap-2">
          <Button variant="ghost" type="button" onClick={onCancel}>
            إلغاء
          </Button>
          <Button
            variant="primary"
            type="submit"
            loading={isPending}
          >
            {isCreate ? 'إنشاء طلب' : 'حفظ'}
          </Button>
        </div>
      )}
    </form>
  );
}
