import { useEffect } from 'react';
import { useNavigate, useSearchParams } from 'react-router-dom';
import { useForm, useFieldArray } from 'react-hook-form';
import { zodResolver } from '@hookform/resolvers/zod';
import { Page, Button, Card, Input, Textarea, Combobox, EmptyState, Alert } from '@/components/ui';
import { createGRNSchema, type CreateGRNFormData } from '../shared/schemas';
import { useCreateGRN } from '../hooks/useGRNs';
import { useWarehouses, useLocations } from '../../shared/catalog-hooks';
import { usePurchaseOrderForGRN, usePurchaseOrdersForGRN } from '../shared/catalog-hooks';
import { handleApiError } from '@/shared/api/result-to-ui';
import type { ComboboxOption } from '@/components/ui/Combobox';

export default function GRNCreatePage() {
  const navigate = useNavigate();
  const [searchParams] = useSearchParams();
  const poIdParam = parseInt(searchParams.get('purchaseOrderId') || '0');
  const createGRN = useCreateGRN();
  const { data: warehouses, isLoading: warehousesLoading } = useWarehouses();
  const { data: locations } = useLocations();
  const { data: purchaseOrdersData, isLoading: poListLoading } = usePurchaseOrdersForGRN();

  const { register, handleSubmit, formState: { errors }, setValue, setError, clearErrors, control, watch } = useForm<CreateGRNFormData>({
    resolver: zodResolver(createGRNSchema),
    defaultValues: {
      grnDate: new Date().toISOString(),
      purchaseOrderId: poIdParam || 0,
      warehouseId: 0,
      locationId: null,
      notes: '',
      lines: [],
    },
  });

  const selectedPoId = watch('purchaseOrderId');
  const { data: purchaseOrder, isLoading: poLoading } = usePurchaseOrderForGRN(selectedPoId);

  const { fields, replace } = useFieldArray({ control, name: 'lines' });

  useEffect(() => {
    if (poIdParam > 0) {
      setValue('purchaseOrderId', poIdParam);
    }
  }, [poIdParam, setValue]);

  useEffect(() => {
    if (purchaseOrder?.lines && purchaseOrder.lines.length > 0) {
      const eligibleLines = purchaseOrder.lines
        .filter((l) => l.remainingQuantity > 0)
        .map((l) => ({
          purchaseOrderDetailId: l.id,
          itemId: l.itemId,
          unitId: l.unitId,
          receivedQuantity: 0,
          acceptedQuantity: null as number | null,
          rejectedQuantity: null as number | null,
          orderedQuantity: l.orderedQuantity,
          remainingQuantity: l.remainingQuantity,
          unitCost: l.netUnitPrice ?? l.unitPrice ?? 0,
          totalCost: 0,
          batchNumber: null as string | null,
          expiryDate: null as string | null,
          notes: null as string | null,
        }));
      replace(eligibleLines);
    }
  }, [purchaseOrder, replace]);

  const submit = handleSubmit(async (data) => {
    clearErrors('root');
    try {
      const payload = {
        grnDate: data.grnDate,
        purchaseOrderId: data.purchaseOrderId,
        warehouseId: data.warehouseId,
        locationId: data.locationId ?? 0,
        notes: data.notes,
        details: data.lines.map((line) => ({
          ...line,
          totalCost: (line.unitCost ?? 0) * line.receivedQuantity,
        })),
      };
      await createGRN.mutateAsync(payload);
      navigate('/procurement/goods-receipt-notes');
    } catch (error) {
      handleApiError(error, setError);
    }
  });

  const warehouseOptions: ComboboxOption[] = (warehouses ?? []).map((w) => ({ value: String(w.id), label: `${w.code} - ${w.name}` }));
  const locationOptions: ComboboxOption[] = (locations ?? []).map((l) => ({ value: String(l.id), label: l.name }));
  const poOptions: ComboboxOption[] = (purchaseOrdersData?.items ?? []).map((po) => ({ value: String(po.id), label: `${po.purchaseOrderNumber} — ${po.supplierName ?? ''}` }));

  if (warehousesLoading || poListLoading) {
    return <Page title="" loading>{null}</Page>;
  }

  if (selectedPoId > 0 && !purchaseOrder && !poLoading) {
    return (
      <Page title="" onBack={() => navigate('/procurement/goods-receipt-notes')}>
        <EmptyState message="أمر الشراء غير موجود" />
      </Page>
    );
  }

  return (
    <Page
      title="إنشاء إشعار استلام"
      description="تسجيل استلام أصناف مقابل أمر شراء"
      maxWidth="full"
      onBack={() => navigate('/procurement/goods-receipt-notes')}
      actions={
        <div className="flex gap-2">
          <Button variant="ghost" type="button" onClick={() => navigate('/procurement/goods-receipt-notes')}>
            إلغاء
          </Button>
          <Button variant="primary" type="submit" form="grn-form" loading={createGRN.isPending}>
            إنشاء إشعار الاستلام
          </Button>
        </div>
      }
    >
      <form id="grn-form" onSubmit={submit} className="space-y-4">
        {errors.root?.message && (
          <Alert variant="error" role="alert">{errors.root.message}</Alert>
        )}

        <Card className="mb-6 mx-auto w-full max-w-6xl">
          <h2 className="text-label-md mb-4 text-[var(--color-on-surface)]">بيانات إشعار الاستلام</h2>
          <div className="grid grid-cols-2 md:grid-cols-10 gap-2">
            <Combobox
              size="compact"
              className="col-span-2 md:col-span-2"
              label="أمر الشراء"
              options={poOptions}
              value={String(watch('purchaseOrderId') || '')}
              onChange={(val) => {
                setValue('purchaseOrderId', Number(val) || 0, { shouldValidate: true });
              }}
              placeholder="اختر أمر الشراء..."
              searchPlaceholder="بحث في أوامر الشراء..."
              disabled={poIdParam > 0}
              error={errors.purchaseOrderId?.message}
            />
            <Combobox
              size="compact"
              className="col-span-2 md:col-span-2"
              label="المستودع"
              options={warehouseOptions}
              value={String(watch('warehouseId') || '')}
              onChange={(val) => setValue('warehouseId', Number(val) || 0, { shouldValidate: true })}
              placeholder="اختر المستودع..."
              searchPlaceholder="بحث..."
              error={errors.warehouseId?.message}
            />
            <Combobox
              size="compact"
              className="col-span-2 md:col-span-2"
              label="الموقع"
              options={locationOptions}
              value={String(watch('locationId') || '')}
              onChange={(val) => setValue('locationId', val ? Number(val) : null, { shouldValidate: true })}
              placeholder="اختر الموقع..."
              searchPlaceholder="بحث..."
            />
            <Textarea
              size="compact"
              className="col-span-2 md:col-span-10"
              label="ملاحظات"
              rows={1}
              error={errors.notes?.message}
              {...register('notes')}
            />
          </div>
        </Card>

        <Card className="mb-6">
          <div className="flex items-center justify-between mb-4">
            <h2 className="text-label-md text-[var(--color-on-surface)]">بنود الاستلام</h2>
            <span className="text-sm text-[var(--color-on-surface-variant)]">{fields.length} بند</span>
          </div>
          {errors.lines && (
            <p className="text-body-sm text-[var(--color-error)] mb-4" role="alert">{errors.lines.message}</p>
          )}
          {fields.length === 0 ? (
            <EmptyState message="لا توجد بنود قابلة للاستلام في أمر الشراء" />
          ) : (
            <div className="overflow-x-auto border border-[var(--color-outline-variant)] rounded-xl">
              <table className="w-full text-sm border-collapse">
                <thead>
                  <tr className="border-b-2 border-[var(--color-outline-variant)] bg-[var(--color-surface-container-low)]">
                    <th className="px-3 py-3 text-start font-semibold w-10">#</th>
                    <th className="px-3 py-3 text-start font-semibold">الصنف</th>
                    <th className="px-3 py-3 text-start font-semibold">الوحدة</th>
                    <th className="px-3 py-3 text-start font-semibold">المطلوب</th>
                    <th className="px-3 py-3 text-start font-semibold">المتبقي</th>
                    <th className="px-3 py-3 text-start font-semibold">المستلمة</th>
                    <th className="px-3 py-3 text-start font-semibold">المقبولة</th>
                    <th className="px-3 py-3 text-start font-semibold">المرفوضة</th>
                    <th className="px-3 py-3 text-start font-semibold">الدفعة</th>
                    <th className="px-3 py-3 text-start font-semibold">تاريخ الانتهاء</th>
                    <th className="px-3 py-3 text-start font-semibold">ملاحظات</th>
                  </tr>
                </thead>
                <tbody>
                  {fields.map((field, index) => {
                    const poLine = purchaseOrder?.lines?.find((l) => l.id === field.purchaseOrderDetailId);
                    return (
                      <tr key={field.id} className="border-b border-[var(--color-outline-variant)] last:border-b-0 hover:bg-[color-mix(in_srgb,var(--color-primary-container)_3%,transparent)]">
                        <td className="px-3 py-3 text-[var(--color-on-surface-variant)]">{index + 1}</td>
                        <td className="px-3 py-3">{poLine?.itemId ?? field.itemId}</td>
                        <td className="px-3 py-3">{poLine?.unitId ?? field.unitId}</td>
                        <td className="px-3 py-3 tabular-nums">{poLine?.orderedQuantity ?? '—'}</td>
                        <td className="px-3 py-3 tabular-nums">{poLine?.remainingQuantity ?? '—'}</td>
                        <td className="px-3 py-3">
                          <Input
                            aria-label={`الكمية المستلمة للبند ${index + 1}`}
                            type="number"
                            step="0.01"
                            min="0"
                            error={errors.lines?.[index]?.receivedQuantity?.message}
                            {...register(`lines.${index}.receivedQuantity`, { valueAsNumber: true })}
                          />
                        </td>
                        <td className="px-3 py-3">
                          <Input
                            aria-label={`الكمية المقبولة للبند ${index + 1}`}
                            type="number"
                            step="0.01"
                            min="0"
                            error={errors.lines?.[index]?.acceptedQuantity?.message}
                            {...register(`lines.${index}.acceptedQuantity`, { valueAsNumber: true })}
                          />
                        </td>
                        <td className="px-3 py-3">
                          <Input
                            aria-label={`الكمية المرفوضة للبند ${index + 1}`}
                            type="number"
                            step="0.01"
                            min="0"
                            error={errors.lines?.[index]?.rejectedQuantity?.message}
                            {...register(`lines.${index}.rejectedQuantity`, { valueAsNumber: true })}
                          />
                        </td>
                        <td className="px-3 py-3">
                          <Input
                            aria-label={`رقم الدفعة للبند ${index + 1}`}
                            placeholder="الدفعة"
                            error={errors.lines?.[index]?.batchNumber?.message}
                            {...register(`lines.${index}.batchNumber`)}
                          />
                        </td>
                        <td className="px-3 py-3">
                          <Input
                            aria-label={`تاريخ الانتهاء للبند ${index + 1}`}
                            type="date"
                            error={errors.lines?.[index]?.expiryDate?.message}
                            {...register(`lines.${index}.expiryDate`)}
                          />
                        </td>
                        <td className="px-3 py-3">
                          <Input
                            aria-label={`ملاحظات البند ${index + 1}`}
                            placeholder="ملاحظات"
                            error={errors.lines?.[index]?.notes?.message}
                            {...register(`lines.${index}.notes`)}
                          />
                        </td>
                      </tr>
                    );
                  })}
                </tbody>
              </table>
            </div>
          )}
        </Card>
      </form>
    </Page>
  );
}
