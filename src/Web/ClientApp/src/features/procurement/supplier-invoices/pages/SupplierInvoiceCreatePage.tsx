import { useEffect, useState } from 'react';
import { useNavigate, useSearchParams } from 'react-router-dom';
import { useForm, useFieldArray } from 'react-hook-form';
import { zodResolver } from '@hookform/resolvers/zod';
import { Page, Button, Card, Input, Textarea, EmptyState, Alert } from '@/components/ui';
import { createSupplierInvoiceSchema, type CreateSupplierInvoiceFormData } from '../shared/schemas';
import { useCreateSupplierInvoice } from '../hooks/useSupplierInvoices';
import { useItems } from '../../shared/catalog-hooks';
import { api } from '@/shared/api';
import { handleApiError } from '@/shared/api/result-to-ui';
import { getQueryErrorMessage } from '@/shared/api/query-error';

interface PurchaseOrderLine {
  id: number;
  itemId: number;
  itemName?: string;
  unitId: number;
  unitName?: string;
  orderedQuantity: number;
  receivedQuantity: number;
  remainingQuantity: number;
  unitCost?: number;
}

interface PurchaseOrderForInvoice {
  id: number;
  poNumber: string;
  supplierPartyId: number;
  supplierName?: string;
  status: string;
  currencyCode?: string;
  exchangeRate?: number;
  lines: PurchaseOrderLine[];
}

export default function SupplierInvoiceCreatePage() {
  const navigate = useNavigate();
  const [searchParams] = useSearchParams();
  const poIdParam = parseInt(searchParams.get('purchaseOrderId') || '0');
  const createInvoice = useCreateSupplierInvoice();
  const { data: items } = useItems();
  const [purchaseOrder, setPurchaseOrder] = useState<PurchaseOrderForInvoice | null>(null);
  const [poLoading, setPoLoading] = useState(true);
  const [poError, setPoError] = useState<unknown>(null);

  useEffect(() => {
    if (poIdParam <= 0) {
      setPoLoading(false);
      return;
    }
    let cancelled = false;
    async function load() {
      try {
        const data = await api.get<PurchaseOrderForInvoice>(`/api/PurchaseOrders/${poIdParam}`);
        if (!cancelled) setPurchaseOrder(data);
      } catch (error) {
        if (!cancelled) setPoError(error);
      } finally {
        if (!cancelled) setPoLoading(false);
      }
    }
    load();
    return () => { cancelled = true; };
  }, [poIdParam]);

  const { register, handleSubmit, formState: { errors }, setValue, setError, clearErrors, control } = useForm<CreateSupplierInvoiceFormData>({
    resolver: zodResolver(createSupplierInvoiceSchema),
    defaultValues: {
      purchaseOrderId: poIdParam || 0,
      supplierInvoiceNumber: '',
      invoiceDate: new Date().toISOString().split('T')[0],
      currencyCode: null,
      exchangeRate: null,
      dueDate: null,
      notes: '',
      lines: [],
    },
  });

  const { fields, replace } = useFieldArray({ control, name: 'lines' });

  useEffect(() => {
    if (poIdParam > 0) {
      setValue('purchaseOrderId', poIdParam);
    }
  }, [poIdParam, setValue]);

  useEffect(() => {
    if (purchaseOrder) {
      if (purchaseOrder.currencyCode) setValue('currencyCode', purchaseOrder.currencyCode);
      if (purchaseOrder.exchangeRate) setValue('exchangeRate', purchaseOrder.exchangeRate);
    }
  }, [purchaseOrder, setValue]);

  useEffect(() => {
    if (purchaseOrder?.lines && purchaseOrder.lines.length > 0) {
      const eligibleLines = purchaseOrder.lines
        .filter((l) => l.receivedQuantity > 0)
        .map((l) => ({
          purchaseOrderDetailId: l.id,
          itemId: l.itemId,
          quantity: 0,
          unitPrice: l.unitCost ?? 0,
          discountAmount: null as number | null,
          taxAmount: null as number | null,
          notes: null as string | null,
        }));
      replace(eligibleLines);
    }
  }, [purchaseOrder, replace]);

  const submit = handleSubmit(async (data) => {
    clearErrors('root');
    try {
      const payload = {
       ...data,
       details: data.lines.map((line) => ({
         purchaseOrderDetailId: line.purchaseOrderDetailId,
         goodsReceiptNoteDetailId: null,
         itemId: line.itemId,
         quantity: line.quantity,
         unitPrice: line.unitPrice,
         discountAmount: line.discountAmount,
         taxAmount: line.taxAmount,
         lineTotal: (line.unitPrice ?? 0) * line.quantity,
         notes: line.notes,
       })),
     };
     const newId = await createInvoice.mutateAsync(payload);
      navigate(`/procurement/supplier-invoices/${newId}`);
    } catch (error) {
      handleApiError(error, setError);
    }
  });

  if (poIdParam <= 0) {
    return (
      <Page title="" onBack={() => navigate('/procurement/supplier-invoices')}>
        <EmptyState message="يجب الإنشاء من صفحة أمر الشراء لتحديد أمر الشراء المرتبط بالفاتورة" />
      </Page>
    );
  }

  if (poLoading) return <Page title="" loading>{null}</Page>;

  if (poError) {
    return (
      <Page title="" error={getQueryErrorMessage(poError)} onBack={() => navigate('/procurement/supplier-invoices')}>
        {null}
      </Page>
    );
  }

  if (!purchaseOrder) {
    return (
      <Page title="" onBack={() => navigate('/procurement/supplier-invoices')}>
        <EmptyState message="أمر الشراء غير موجود" />
      </Page>
    );
  }

  return (
    <Page
      title="إنشاء فاتورة مورد"
      description={`فاتورة مقابل أمر الشراء ${purchaseOrder.poNumber}`}
      maxWidth="full"
      onBack={() => navigate('/procurement/supplier-invoices')}
      actions={
        <div className="flex gap-2">
          <Button variant="ghost" type="button" onClick={() => navigate('/procurement/supplier-invoices')}>
            إلغاء
          </Button>
          <Button variant="primary" type="submit" form="supplier-invoice-form" loading={createInvoice.isPending}>
            إنشاء فاتورة المورد
          </Button>
        </div>
      }
    >
      <form id="supplier-invoice-form" onSubmit={submit} className="space-y-4">
        {errors.root?.message && (
          <Alert variant="error" role="alert">{errors.root.message}</Alert>
        )}

        <Card className="mb-6 mx-auto w-full max-w-6xl">
          <h2 className="text-label-md mb-4 text-[var(--color-on-surface)]">بيانات الفاتورة</h2>
          <div className="grid grid-cols-2 md:grid-cols-10 gap-2">
            <Input
              size="compact"
              className="col-span-2 md:col-span-2"
              label="رقم أمر الشراء"
              value={purchaseOrder.poNumber}
              disabled
            />
            <Input
              size="compact"
              className="col-span-2 md:col-span-2"
              label="المورد"
              value={purchaseOrder.supplierName ?? `#${purchaseOrder.supplierPartyId}`}
              disabled
            />
            <Input
              size="compact"
              className="col-span-2 md:col-span-2"
              label="رقم فاتورة المورد"
              required
              placeholder="أدخل رقم فاتورة المورد"
              error={errors.supplierInvoiceNumber?.message}
              {...register('supplierInvoiceNumber')}
            />
            <Input
              size="compact"
              className="col-span-2 md:col-span-2"
              label="تاريخ الفاتورة"
              required
              type="date"
              error={errors.invoiceDate?.message}
              {...register('invoiceDate')}
            />
            <Input
              size="compact"
              className="col-span-2 md:col-span-2"
              label="العملة"
              placeholder="أدخل كود العملة"
              error={errors.currencyCode?.message}
              {...register('currencyCode')}
            />
            <Input
              size="compact"
              className="col-span-2 md:col-span-2"
              label="سعر الصرف"
              type="number"
              step="0.0001"
              min="0"
              error={errors.exchangeRate?.message}
              {...register('exchangeRate', { valueAsNumber: true })}
            />
            <Input
              size="compact"
              className="col-span-2 md:col-span-2"
              label="تاريخ الاستحقاق"
              type="date"
              error={errors.dueDate?.message}
              {...register('dueDate')}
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
            <h2 className="text-label-md text-[var(--color-on-surface)]">بنود الفاتورة</h2>
            <span className="text-sm text-[var(--color-on-surface-variant)]">{fields.length} بند</span>
          </div>
          {errors.lines && (
            <p className="text-body-sm text-[var(--color-error)] mb-4" role="alert">{errors.lines.message}</p>
          )}
          {fields.length === 0 ? (
            <EmptyState message="لا توجد بنود قابلة للفوترة في أمر الشراء" />
          ) : (
            <div className="overflow-x-auto border border-[var(--color-outline-variant)] rounded-xl">
              <table className="w-full text-sm border-collapse">
                <thead>
                  <tr className="border-b-2 border-[var(--color-outline-variant)] bg-[var(--color-surface-container-low)]">
                    <th className="px-3 py-3 text-start font-semibold w-10">#</th>
                    <th className="px-3 py-3 text-start font-semibold">الصنف</th>
                    <th className="px-3 py-3 text-start font-semibold">الكمية المطلوبة</th>
                    <th className="px-3 py-3 text-start font-semibold">المتبقي</th>
                    <th className="px-3 py-3 text-start font-semibold">الكمية</th>
                    <th className="px-3 py-3 text-start font-semibold">سعر الوحدة</th>
                    <th className="px-3 py-3 text-start font-semibold">الخصم</th>
                    <th className="px-3 py-3 text-start font-semibold">الضريبة</th>
                    <th className="px-3 py-3 text-start font-semibold">ملاحظات</th>
                  </tr>
                </thead>
                <tbody>
                  {fields.map((field, index) => {
                    const poLine = purchaseOrder.lines?.find((l) => l.id === field.purchaseOrderDetailId);
                    const item = items?.find((i) => i.id === field.itemId);
                    return (
                      <tr key={field.id} className="border-b border-[var(--color-outline-variant)] last:border-b-0 hover:bg-[color-mix(in_srgb,var(--color-primary-container)_3%,transparent)]">
                        <td className="px-3 py-3 text-[var(--color-on-surface-variant)]">{index + 1}</td>
                        <td className="px-3 py-3">{item?.name ?? field.itemId}</td>
                        <td className="px-3 py-3 tabular-nums">{poLine?.orderedQuantity ?? '—'}</td>
                        <td className="px-3 py-3 tabular-nums">{poLine?.remainingQuantity ?? '—'}</td>
                        <td className="px-3 py-3">
                          <Input
                            aria-label={`الكمية للبند ${index + 1}`}
                            type="number"
                            step="0.01"
                            min="0"
                            error={errors.lines?.[index]?.quantity?.message}
                            {...register(`lines.${index}.quantity`, { valueAsNumber: true })}
                          />
                        </td>
                        <td className="px-3 py-3">
                          <Input
                            aria-label={`سعر الوحدة للبند ${index + 1}`}
                            type="number"
                            step="0.01"
                            min="0"
                            error={errors.lines?.[index]?.unitPrice?.message}
                            {...register(`lines.${index}.unitPrice`, { valueAsNumber: true })}
                          />
                        </td>
                        <td className="px-3 py-3">
                          <Input
                            aria-label={`الخصم للبند ${index + 1}`}
                            type="number"
                            step="0.01"
                            min="0"
                            error={errors.lines?.[index]?.discountAmount?.message}
                            {...register(`lines.${index}.discountAmount`, { valueAsNumber: true })}
                          />
                        </td>
                        <td className="px-3 py-3">
                          <Input
                            aria-label={`الضريبة للبند ${index + 1}`}
                            type="number"
                            step="0.01"
                            min="0"
                            error={errors.lines?.[index]?.taxAmount?.message}
                            {...register(`lines.${index}.taxAmount`, { valueAsNumber: true })}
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
