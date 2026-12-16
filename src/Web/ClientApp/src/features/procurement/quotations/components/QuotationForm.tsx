import { useEffect } from 'react';
import { useForm, useFieldArray } from 'react-hook-form';
import { zodResolver } from '@hookform/resolvers/zod';
import { Plus, Trash2 } from 'lucide-react';
import {
  Button,
  Card,
  Input,
  Textarea,
  Select,
  Combobox,
  Alert,
  EmptyState,
} from '@/components/ui';
import { createQuotationSchema, type CreateQuotationFormData } from '../shared/schemas';
import type { QuotationDetail } from '../shared/types';
import { handleApiError } from '@/shared/api/result-to-ui';
import { DetailField } from '@/components/DetailField';

interface SelectOption {
  value: string;
  label: string;
}

interface QuotationFormProps {
  initialData?: QuotationDetail;
  readOnly?: boolean;
  constrainHeader?: boolean;
  onSubmit?: (data: CreateQuotationFormData) => Promise<unknown>;
  onCancel?: () => void;
  isPending?: boolean;
  formId?: string;
  showActions?: boolean;
  supplierOptions: SelectOption[];
  currencyOptions: SelectOption[];
  itemOptions: SelectOption[];
  unitOptions: SelectOption[];
}

export function QuotationForm({
  initialData,
  readOnly = false,
  constrainHeader = false,
  onSubmit,
  onCancel,
  isPending = false,
  formId = 'quotation-form',
  showActions = true,
  supplierOptions,
  currencyOptions,
  itemOptions,
  unitOptions,
}: QuotationFormProps) {
  const {
    register,
    handleSubmit,
    control,
    watch,
    reset,
    setValue,
    setError,
    clearErrors,
    formState: { errors },
  } = useForm<CreateQuotationFormData>({
    resolver: zodResolver(createQuotationSchema),
    defaultValues: initialData
      ? {
          supplierPartyId: initialData.supplierPartyId,
          quotationDate: initialData.quotationDate?.slice(0, 10) ?? '',
          validUntil: initialData.validUntil?.slice(0, 10) ?? '',
          currencyCode: initialData.currencyCode ?? '',
          exchangeRate: initialData.exchangeRate ?? undefined,
          shippingCost: initialData.shippingCost ?? undefined,
          otherCharges: initialData.otherCharges ?? undefined,
          paymentTerms: initialData.paymentTerms ?? '',
          deliveryTerms: initialData.deliveryTerms ?? '',
          leadTimeDays: initialData.leadTimeDays ?? undefined,
          warrantyPeriodMonths: initialData.warrantyPeriodMonths ?? undefined,
          notes: initialData.notes ?? '',
          lines:
            initialData.lines?.map((l) => ({
              purchaseRequestDetailId: l.purchaseRequestDetailId,
              itemId: l.itemId,
              unitId: l.unitId,
              quantity: l.quantity,
              unitPrice: l.unitPrice ?? 0,
              discountPercent: l.discountPercent ?? undefined,
              taxPercent: l.taxPercent ?? undefined,
              notes: l.notes ?? '',
            })) ?? [],
        }
      : {
          supplierPartyId: 0,
          quotationDate: '',
          validUntil: '',
          currencyCode: '',
          exchangeRate: undefined,
          shippingCost: undefined,
          otherCharges: undefined,
          paymentTerms: '',
          deliveryTerms: '',
          leadTimeDays: undefined,
          warrantyPeriodMonths: undefined,
          notes: '',
          lines: [
            {
              purchaseRequestDetailId: 0,
              itemId: 0,
              unitId: 0,
              quantity: 1,
              unitPrice: 0,
              discountPercent: undefined,
              taxPercent: undefined,
              notes: '',
            },
          ],
        },
  });

  const { fields, append, remove } = useFieldArray({ control, name: 'lines' });
  const lines = watch('lines');

  useEffect(() => {
    if (initialData) {
      reset({
        supplierPartyId: initialData.supplierPartyId,
        quotationDate: initialData.quotationDate?.slice(0, 10) ?? '',
        validUntil: initialData.validUntil?.slice(0, 10) ?? '',
        currencyCode: initialData.currencyCode ?? '',
        exchangeRate: initialData.exchangeRate ?? undefined,
        shippingCost: initialData.shippingCost ?? undefined,
        otherCharges: initialData.otherCharges ?? undefined,
        paymentTerms: initialData.paymentTerms ?? '',
        deliveryTerms: initialData.deliveryTerms ?? '',
        leadTimeDays: initialData.leadTimeDays ?? undefined,
        warrantyPeriodMonths: initialData.warrantyPeriodMonths ?? undefined,
        notes: initialData.notes ?? '',
        lines:
          initialData.lines?.map((l) => ({
            purchaseRequestDetailId: l.purchaseRequestDetailId,
            itemId: l.itemId,
            unitId: l.unitId,
            quantity: l.quantity,
            unitPrice: l.unitPrice ?? 0,
            discountPercent: l.discountPercent ?? undefined,
            taxPercent: l.taxPercent ?? undefined,
            notes: l.notes ?? '',
          })) ?? [],
      });
    }
  }, [initialData, reset]);

  const computedTotals = (lines || []).reduce(
    (acc, line) => {
      const qty = line?.quantity || 0;
      const price = line?.unitPrice || 0;
      const disc = line?.discountPercent ? (qty * price * line.discountPercent) / 100 : 0;
      const net = qty * price - disc;
      const tax = line?.taxPercent ? (net * line.taxPercent) / 100 : 0;
      return {
        subTotal: acc.subTotal + net,
        discountAmount: acc.discountAmount + disc,
        taxAmount: acc.taxAmount + tax,
      };
    },
    { subTotal: 0, discountAmount: 0, taxAmount: 0 }
  );
  const grandTotal = computedTotals.subTotal - computedTotals.discountAmount + computedTotals.taxAmount;

  const submit = handleSubmit(async (data) => {
    if (!onSubmit) return;
    clearErrors('root');
    try {
      await onSubmit(data);
    } catch (error) {
      handleApiError(error, setError);
    }
  });

  if (readOnly) {
    const supplierLabel =
      supplierOptions.find((o) => o.value === String(initialData!.supplierPartyId))?.label ??
      `#${initialData!.supplierPartyId}`;
    const currencyLabel =
      currencyOptions.find((o) => o.value === initialData!.currencyCode)?.label ??
      initialData!.currencyCode;
    const quotationLines = initialData!.lines ?? [];

    return (
      <div className="space-y-4">
        <Card>
          <h2 className="text-label-md mb-4 text-[var(--color-on-surface)]">بيانات عرض السعر</h2>
          <div className="grid grid-cols-1 gap-3 sm:grid-cols-12">
            <DetailField label="المورد" value={supplierLabel} className="sm:col-span-6" />
            <DetailField
              label="تاريخ العرض"
              value={new Date(initialData!.quotationDate).toLocaleDateString('ar-YE')}
              className="sm:col-span-6"
            />
            {initialData!.validUntil ? (
              <DetailField
                label="صالح حتى"
                value={new Date(initialData!.validUntil).toLocaleDateString('ar-YE')}
                className="sm:col-span-6"
              />
            ) : null}
            {initialData!.currencyCode ? (
              <DetailField label="العملة" value={currencyLabel} className="sm:col-span-6" />
            ) : null}
            {initialData!.paymentTerms ? (
              <DetailField label="شروط الدفع" value={initialData!.paymentTerms} className="sm:col-span-6" />
            ) : null}
            {initialData!.deliveryTerms ? (
              <DetailField label="شروط التسليم" value={initialData!.deliveryTerms} className="sm:col-span-6" />
            ) : null}
            {initialData!.leadTimeDays != null ? (
              <DetailField label="مدة التوريد (يوم)" value={initialData!.leadTimeDays} className="sm:col-span-6" />
            ) : null}
            {initialData!.notes ? (
              <DetailField label="ملاحظات" value={initialData!.notes} className="sm:col-span-12" />
            ) : null}
          </div>
        </Card>

        <Card>
          <div className="flex items-center justify-between mb-4">
            <h2 className="text-label-md text-[var(--color-on-surface)]">بنود العرض</h2>
            <span className="text-sm text-[var(--color-on-surface-variant)]">{quotationLines.length} بند</span>
          </div>
          {quotationLines.length === 0 ? (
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
                    <th className="text-start px-4 py-3 font-semibold">خصم %</th>
                    <th className="text-start px-4 py-3 font-semibold">ضريبة %</th>
                    <th className="text-start px-4 py-3 font-semibold">الإجمالي</th>
                  </tr>
                </thead>
                <tbody>
                  {quotationLines.map((line, idx) => {
                    const qty = line.quantity || 0;
                    const price = line.unitPrice || 0;
                    const disc = line.discountPercent ? (qty * price * line.discountPercent) / 100 : 0;
                    const net = qty * price - disc;
                    const tax = line.taxPercent ? (net * line.taxPercent) / 100 : 0;
                    return (
                      <tr key={idx} className="border-b border-[var(--color-outline-variant)] last:border-b-0">
                        <td className="px-4 py-3 text-[var(--color-on-surface-variant)]">{idx + 1}</td>
                        <td className="px-4 py-3">
                          {itemOptions.find((o) => o.value === String(line.itemId))?.label ?? `بند #${line.itemId}`}
                        </td>
                        <td className="px-4 py-3">
                          {unitOptions.find((o) => o.value === String(line.unitId))?.label ?? `وحدة #${line.unitId}`}
                        </td>
                        <td className="px-4 py-3 tabular-nums">{line.quantity}</td>
                        <td className="px-4 py-3 tabular-nums font-mono">{(line.unitPrice ?? 0).toLocaleString('ar-YE')}</td>
                        <td className="px-4 py-3 tabular-nums">{line.discountPercent ?? '-'}</td>
                        <td className="px-4 py-3 tabular-nums">{line.taxPercent ?? '-'}</td>
                        <td className="px-4 py-3 tabular-nums font-mono">{(net + tax).toLocaleString('ar-YE')}</td>
                      </tr>
                    );
                  })}
                </tbody>
                <tfoot>
                  <tr className="bg-[var(--color-surface-container-low)] font-semibold border-t-2 border-[var(--color-outline-variant)]">
                    <td colSpan={7} className="px-4 py-3 text-start">الإجمالي</td>
                    <td className="px-4 py-3 tabular-nums font-mono font-bold">{grandTotal.toLocaleString('ar-YE')}</td>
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
    <form id={formId} onSubmit={submit} aria-label="عرض سعر">
      <Card className={constrainHeader ? 'mb-6 mx-auto w-full max-w-6xl' : 'mb-6'}>
        <h2 className="text-label-md mb-4 text-[var(--color-on-surface)]">بيانات عرض السعر</h2>
        <div className="grid grid-cols-2 md:grid-cols-10 gap-2">
          <div className="col-span-2 md:col-span-2">
            <Select
              label="المورد"
              required
              options={supplierOptions}
              error={errors.supplierPartyId?.message}
              {...register('supplierPartyId', { valueAsNumber: true })}
            />
          </div>
          <Input
            size="compact"
            className="col-span-2 md:col-span-2"
            label="تاريخ العرض"
            required
            type="date"
            error={errors.quotationDate?.message}
            {...register('quotationDate')}
          />
          <Input
            size="compact"
            className="col-span-2 md:col-span-2"
            label="صالح حتى"
            type="date"
            error={errors.validUntil?.message}
            {...register('validUntil')}
          />
          <div className="col-span-2 md:col-span-2">
            <Select
              label="العملة"
              options={currencyOptions}
              error={errors.currencyCode?.message}
              {...register('currencyCode')}
            />
          </div>
          <Input
            size="compact"
            className="col-span-2 md:col-span-2"
            label="مدة التوريد (يوم)"
            type="number"
            error={errors.leadTimeDays?.message}
            {...register('leadTimeDays', { valueAsNumber: true })}
          />
          <Input
            size="compact"
            className="col-span-2 md:col-span-5"
            label="شروط الدفع"
            error={errors.paymentTerms?.message}
            {...register('paymentTerms')}
          />
          <Input
            size="compact"
            className="col-span-2 md:col-span-5"
            label="شروط التسليم"
            error={errors.deliveryTerms?.message}
            {...register('deliveryTerms')}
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
          <h2 className="text-label-md text-[var(--color-on-surface)]">بنود العرض</h2>
          <Button
            type="button"
            size="sm"
            variant="outline"
            onClick={() =>
              append({
                purchaseRequestDetailId: 0,
                itemId: 0,
                unitId: 0,
                quantity: 1,
                unitPrice: 0,
                discountPercent: undefined,
                taxPercent: undefined,
                notes: '',
              })
            }
          >
            <Plus className="h-4 w-4 ms-1" />
            إضافة بند
          </Button>
        </div>

        {errors.lines && (
          <p className="text-body-sm text-[var(--color-error)] mb-4" role="alert">{errors.lines.message}</p>
        )}

        {fields.length === 0 ? (
          <EmptyState message="لا توجد بنود. اضغط &quot;إضافة بند&quot; لإضافة بند أول." />
        ) : (
          <div className="overflow-x-auto border border-[var(--color-outline-variant)] rounded-xl">
            <table className="w-full text-sm border-collapse">
              <thead>
                <tr className="border-b-2 border-[var(--color-outline-variant)] bg-[var(--color-surface-container-low)]">
                  <th className="text-start px-3 py-3 font-semibold w-[24%]">الصنف</th>
                  <th className="text-start px-3 py-3 font-semibold w-[16%]">الوحدة</th>
                  <th className="text-start px-3 py-3 font-semibold w-[10%]">الكمية</th>
                  <th className="text-start px-3 py-3 font-semibold w-[12%]">سعر الوحدة</th>
                  <th className="text-start px-3 py-3 font-semibold w-[9%]">خصم %</th>
                  <th className="text-start px-3 py-3 font-semibold w-[9%]">ضريبة %</th>
                  <th className="text-start px-3 py-3 font-semibold w-[12%]">الإجمالي</th>
                  <th className="w-10" />
                </tr>
              </thead>
              <tbody>
                {fields.map((field, index) => {
                  const line = lines?.[index];
                  const qty = line?.quantity || 0;
                  const price = line?.unitPrice || 0;
                  const disc = line?.discountPercent ? (qty * price * line.discountPercent) / 100 : 0;
                  const net = qty * price - disc;
                  const tax = line?.taxPercent ? (net * line.taxPercent) / 100 : 0;
                  const total = net + tax;

                  return (
                    <tr key={field.id} className="border-b border-[var(--color-outline-variant)] last:border-b-0 hover:bg-[color-mix(in_srgb,var(--color-primary-container)_3%,transparent)]">
                      <td className="px-3 py-3">
                        <Combobox
                          options={itemOptions}
                          value={String(line?.itemId || '')}
                          onChange={(val) => setValue(`lines.${index}.itemId`, Number(val), { shouldValidate: true })}
                          placeholder="اختر..."
                          searchPlaceholder="بحث..."
                          error={errors.lines?.[index]?.itemId?.message}
                        />
                      </td>
                      <td className="px-3 py-3">
                        <Combobox
                          options={unitOptions}
                          value={String(line?.unitId || '')}
                          onChange={(val) => setValue(`lines.${index}.unitId`, Number(val), { shouldValidate: true })}
                          placeholder="اختر..."
                          searchPlaceholder="بحث..."
                          error={errors.lines?.[index]?.unitId?.message}
                        />
                      </td>
                      <td className="px-3 py-3">
                        <Input
                          type="number"
                          step="0.01"
                          error={errors.lines?.[index]?.quantity?.message}
                          {...register(`lines.${index}.quantity`, { valueAsNumber: true })}
                        />
                      </td>
                      <td className="px-3 py-3">
                        <Input
                          type="number"
                          step="0.01"
                          error={errors.lines?.[index]?.unitPrice?.message}
                          {...register(`lines.${index}.unitPrice`, { valueAsNumber: true })}
                        />
                      </td>
                      <td className="px-3 py-3">
                        <Input
                          type="number"
                          step="0.01"
                          error={errors.lines?.[index]?.discountPercent?.message}
                          {...register(`lines.${index}.discountPercent`, { valueAsNumber: true })}
                        />
                      </td>
                      <td className="px-3 py-3">
                        <Input
                          type="number"
                          step="0.01"
                          error={errors.lines?.[index]?.taxPercent?.message}
                          {...register(`lines.${index}.taxPercent`, { valueAsNumber: true })}
                        />
                      </td>
                      <td className="px-3 py-3 tabular-nums font-mono text-[var(--color-on-surface-variant)]">
                        {total.toLocaleString('ar-YE')}
                      </td>
                      <td className="px-3 py-3">
                        {fields.length > 1 && (
                          <Button
                            type="button"
                            variant="ghost"
                            size="icon"
                            onClick={() => remove(index)}
                            aria-label="حذف البند"
                          >
                            <Trash2 className="h-4 w-4 text-[var(--color-error)]" />
                          </Button>
                        )}
                      </td>
                    </tr>
                  );
                })}
              </tbody>
              <tfoot>
                <tr className="bg-[var(--color-surface-container-low)] font-semibold border-t-2 border-[var(--color-outline-variant)]">
                  <td colSpan={6} className="px-3 py-3 text-start">الإجمالي</td>
                  <td className="px-3 py-3 tabular-nums font-mono font-bold">{grandTotal.toLocaleString('ar-YE')}</td>
                  <td />
                </tr>
              </tfoot>
            </table>
          </div>
        )}
      </Card>

      {errors.root?.message && (
        <Alert variant="error" role="alert" className="mb-4">{errors.root.message}</Alert>
      )}

      {showActions && (
        <div className="flex justify-end gap-2">
          <Button type="button" variant="ghost" onClick={onCancel}>
            إلغاء
          </Button>
          <Button type="submit" variant="primary" loading={isPending}>
            حفظ
          </Button>
        </div>
      )}
    </form>
  );
}
