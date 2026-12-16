import { useNavigate, useParams } from 'react-router-dom';
import { Page, Button, EmptyState, StatusBadge, Badge } from '@/components/ui';
import { usePurchaseOrderDetail, useUpdatePurchaseOrder } from '../hooks/usePurchaseOrders';
import {
  purchaseOrderStatusLabels,
  purchaseOrderStatusVariant,
  type PurchaseOrderStatus,
} from '../shared/types';
import { useItems, useUnits, useSuppliers, useWarehouses, useLocations, useCurrencies } from '../../shared/catalog-hooks';
import { getQueryErrorMessage } from '@/shared/api/query-error';
import { ProcurementPurchaseOrdersForm } from '@/components/ProcurementPurchaseOrdersForm';
import type { CreatePurchaseOrderFormData } from '../shared/schemas';

export default function PurchaseOrderEditPage() {
  const { id } = useParams<{ id: string }>();
  const numericId = Number(id);
  const navigate = useNavigate();
  const { data: detail, isLoading, error, refetch } = usePurchaseOrderDetail(numericId);
  const mutation = useUpdatePurchaseOrder();

  const suppliersQuery = useSuppliers();
  const itemsQuery = useItems();
  const unitsQuery = useUnits();
  const warehousesQuery = useWarehouses();
  const locationsQuery = useLocations();
  const currenciesQuery = useCurrencies();

  if (isLoading || suppliersQuery.isLoading || itemsQuery.isLoading) {
    return <Page title="" loading>{null}</Page>;
  }

  if (error) {
    return (
      <Page title="" error={getQueryErrorMessage(error)} onRetry={() => refetch()}>
        {null}
      </Page>
    );
  }

  if (!detail) {
    return (
      <Page title="" onBack={() => navigate('/procurement/purchase-orders')}>
        <EmptyState message="أمر الشراء غير موجود" />
      </Page>
    );
  }

  if (detail.status !== 'Draft') {
    return (
      <Page title="" onBack={() => navigate(`/procurement/purchase-orders/${numericId}`)}>
        <EmptyState message="لا يمكن تعديل أمر شراء ليس في حالة مسودة" />
      </Page>
    );
  }

  const status = detail.status as PurchaseOrderStatus;

  const supplierOptions = (suppliersQuery.data ?? []).map((s) => ({ value: String(s.id), label: s.nameAr }));
  const itemOptions = (itemsQuery.data ?? []).map((i) => ({ value: String(i.id), label: `${i.code} - ${i.name}` }));
  const unitOptions = (unitsQuery.data ?? []).map((u) => ({ value: String(u.id), label: u.name }));
  const warehouseOptions = (warehousesQuery.data ?? []).map((w) => ({ value: String(w.id), label: w.name }));
  const locationOptions = Array.isArray(locationsQuery.data) ? locationsQuery.data.map((l) => ({ value: String(l.id), label: l.name })) : [];
  const currencyOptions = (currenciesQuery.data ?? []).map((c) => ({ value: c.code, label: `${c.code} - ${c.nameAr}` }));

  const initialData: CreatePurchaseOrderFormData = {
    supplierPartyId: detail.supplierPartyId,
    purchaseRequestId: detail.purchaseRequestId ?? null,
    quotationId: detail.quotationId ?? null,
    warehouseId: null,
    deliveryLocationId: null,
    currencyCode: null,
    exchangeRate: null,
    paymentTerms: detail.paymentTerms ?? null,
    deliveryTerms: detail.deliveryTerms ?? null,
    expectedDeliveryDate: detail.expectedDeliveryDate ?? null,
    notes: detail.notes ?? null,
    lines: detail.lines.map((l) => ({
      id: l.id,
      purchaseRequestDetailId: l.purchaseRequestDetailId,
      quotationDetailId: l.quotationDetailId ?? null,
      itemId: l.itemId,
      unitId: l.unitId,
      orderedQuantity: l.orderedQuantity,
      unitPrice: l.unitPrice,
      discountPercent: l.discountPercent ?? null,
      taxPercent: l.taxPercent ?? null,
      expectedDeliveryDate: null,
      notes: null,
    })),
  };

  function handleSubmit(data: CreatePurchaseOrderFormData) {
    mutation.mutate({
      id: numericId,
      data: {
        paymentTerms: data.paymentTerms || null,
        deliveryTerms: data.deliveryTerms || null,
        expectedDeliveryDate: data.expectedDeliveryDate || null,
        notes: data.notes || null,
        lines: data.lines.map((l) => ({
          ...l,
          purchaseRequestDetailId: l.purchaseRequestDetailId || null,
          quotationDetailId: l.quotationDetailId || null,
          expectedDeliveryDate: l.expectedDeliveryDate || null,
          notes: l.notes || null,
        })),
      },
    }, {
      onSuccess: () => navigate(`/procurement/purchase-orders/${numericId}`),
    });
  }

  return (
    <Page
      title={`تعديل أمر شراء ${detail.poNumber}`}
      description={
        <span className="flex flex-wrap items-center gap-3">
          <StatusBadge variant={purchaseOrderStatusVariant[status]}>
            {purchaseOrderStatusLabels[status]}
          </StatusBadge>
          <Badge variant="outline">{detail.supplierName ?? `#${detail.supplierPartyId}`}</Badge>
        </span>
      }
      maxWidth="full"
      onBack={() => navigate(`/procurement/purchase-orders/${numericId}`)}
      actions={
        <div className="flex gap-2">
          <Button variant="ghost" type="button" onClick={() => navigate(`/procurement/purchase-orders/${numericId}`)}>
            إلغاء
          </Button>
          <Button variant="primary" type="submit" form="purchase-order-form" loading={mutation.isPending}>
            حفظ التعديلات
          </Button>
        </div>
      }
    >
      <ProcurementPurchaseOrdersForm
        constrainHeader
        formId="purchase-order-form"
        showActions={false}
        initialData={initialData}
        onSubmit={handleSubmit}
        onCancel={() => navigate(`/procurement/purchase-orders/${numericId}`)}
        isPending={mutation.isPending}
        supplierOptions={supplierOptions}
        itemOptions={itemOptions}
        unitOptions={unitOptions}
        warehouseOptions={warehouseOptions}
        locationOptions={locationOptions}
        currencyOptions={currencyOptions}
        currencies={currenciesQuery.data ?? []}
      />
    </Page>
  );
}
