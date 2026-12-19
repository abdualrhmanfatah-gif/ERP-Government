import { useState } from 'react';
import { useParams, useNavigate, Link } from 'react-router-dom';
import {
  usePurchaseOrderDetail,
  useSubmitPurchaseOrder,
  useApprovePurchaseOrder,
  useIssuePurchaseOrder,
  useCancelPurchaseOrder,
  useClosePurchaseOrder,
  useCreatePurchaseOrderAccrual,
} from '../hooks/usePurchaseOrders';
import {
  purchaseOrderStatusLabels,
  purchaseOrderStatusVariant,
  type PurchaseOrderStatus,
} from '../shared/types';
import { useItems, useUnits, useSuppliers, useWarehouses, useLocations, useCurrencies } from '../../shared/catalog-hooks';
import { useAccountsList } from '@/features/accounting/hooks/useAccountsList';
import { Page, Button, Card, Dialog, Textarea, EmptyState, StatusBadge, Badge, MoneyDisplay } from '@/components/ui';
import { Combobox } from '@/components/ui/Combobox';
import { StatusLogPanel } from '@/components/DocumentsStatusLogPanel';
import { AttachmentsPanel } from '@/components/DocumentsAttachmentsPanel';
import { ProcurementPurchaseOrdersForm } from '@/components/ProcurementPurchaseOrdersForm';
import type { CreatePurchaseOrderFormData } from '../shared/schemas';
import { Pencil, Send, CheckCircle, Zap, Lock, Ban, FileText, PackageCheck, BookOpen } from 'lucide-react';
import { getQueryErrorMessage } from '@/shared/api/query-error';
import { notify } from '@/features/notifications/notify';
import { usePermission } from '@/shared/hooks/usePermission';
import { PROCUREMENT_PERMISSIONS } from '@/shared/constants/permissions';

export default function PurchaseOrderDetailPage() {
  const { id } = useParams<{ id: string }>();
  const numericId = Number(id);
  const navigate = useNavigate();
  const { data: detail, isLoading, error, refetch } = usePurchaseOrderDetail(numericId);

  const submitMutation = useSubmitPurchaseOrder();
  const approveMutation = useApprovePurchaseOrder();
  const issueMutation = useIssuePurchaseOrder();
  const cancelMutation = useCancelPurchaseOrder();
  const closeMutation = useClosePurchaseOrder();
  const createAccrualMutation = useCreatePurchaseOrderAccrual();

  const [cancelOpen, setCancelOpen] = useState(false);
  const [accrualOpen, setAccrualOpen] = useState(false);
  const [accrualExpenseAccountId, setAccrualExpenseAccountId] = useState(0);
  const [accrualLiabilityAccountId, setAccrualLiabilityAccountId] = useState(0);
  const [accrualAmount, setAccrualAmount] = useState(0);
  const [accrualNarration, setAccrualNarration] = useState('');
  const [cancelReason, setCancelReason] = useState('');
  const [closeOpen, setCloseOpen] = useState(false);
  const [closeReason, setCloseReason] = useState('');

  const { data: items = [] } = useItems();
  const { data: units = [] } = useUnits();
  const { data: suppliers = [] } = useSuppliers();
  const { data: warehouses = [] } = useWarehouses();
  const { data: locations = [] } = useLocations();
  const { data: currencies = [] } = useCurrencies();
  const { data: accounts = [] } = useAccountsList({ isActive: true, isPostable: true });

  const { hasPermission: canCreateInvoice } = usePermission(PROCUREMENT_PERMISSIONS.SupplierInvoices.Create);
  const { hasPermission: canCreateGoodsReceipt } = usePermission(PROCUREMENT_PERMISSIONS.GoodsReceipts.Create);
  const { hasPermission: canCreateAccrualPermission } = usePermission(PROCUREMENT_PERMISSIONS.PurchaseOrders.CreateAccrual);

  if (isLoading) {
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

  const status = detail.status as PurchaseOrderStatus;
  const lines = detail.lines ?? [];
  const totalOrdered = lines.reduce((s, l) => s + l.orderedQuantity, 0);
  const totalReceived = lines.reduce((s, l) => s + l.receivedQuantity, 0);
  const deliveryProgress = totalOrdered > 0 ? Math.round((totalReceived / totalOrdered) * 100) : 0;

  const canEdit = status === 'Draft';
  const canSubmit = status === 'Draft';
  const canApprove = status === 'Submitted';
  const canIssue = status === 'Approved';
  const canClose = status === 'PartiallyReceived' || status === 'Received';
  const canCancel = status !== 'Cancelled' && status !== 'Closed';
  const canCreateSupplierInvoice = canCreateInvoice && (status === 'Issued' || status === 'PartiallyReceived' || status === 'Received');
  const canCreateGrn = canCreateGoodsReceipt && (status === 'Issued' || status === 'PartiallyReceived');
  const canCreateAccrual = canCreateAccrualPermission && (status === 'Approved' || status === 'Issued') && !detail.accrualJournalEntryId;

  function handleSubmit() {
    submitMutation.mutate(numericId, {
      onSuccess: () => { notify({ type: 'success', title: 'تم تقديم أمر الشراء' }); refetch(); },
    });
  }

  function handleApprove() {
    approveMutation.mutate(numericId, {
      onSuccess: () => { notify({ type: 'success', title: 'تم اعتماد أمر الشراء' }); refetch(); },
    });
  }

  function handleIssue() {
    issueMutation.mutate(numericId, {
      onSuccess: () => { notify({ type: 'success', title: 'تم إصدار أمر الشراء' }); refetch(); },
    });
  }

  async function handleCreateAccrual() {
    if (!accrualExpenseAccountId || !accrualLiabilityAccountId || !accrualAmount) {
      notify({ type: 'error', title: 'جميع الحقول مطلوبة' });
      return;
    }
    if (accrualExpenseAccountId === accrualLiabilityAccountId) {
      notify({ type: 'error', title: 'يجب أن يكون الحسابان مختلفين' });
      return;
    }
    try {
      await createAccrualMutation.mutateAsync({
        id: numericId,
        cmd: {
          expenseAccountId: accrualExpenseAccountId,
          liabilityAccountId: accrualLiabilityAccountId,
          amount: accrualAmount,
          costCenterId: null,
          narration: accrualNarration || undefined,
        },
      });
      notify({ type: 'success', title: 'تم إنشاء قيد الاستحقاق' });
      setAccrualOpen(false);
      setAccrualExpenseAccountId(0);
      setAccrualLiabilityAccountId(0);
      setAccrualAmount(0);
      setAccrualNarration('');
      refetch();
    } catch {
      notify({ type: 'error', title: 'فشل إنشاء قيد الاستحقاق' });
    }
  }

  function handleCancel() {
    cancelMutation.mutate(
      { id: numericId, reason: cancelReason || undefined },
      {
        onSuccess: () => { notify({ type: 'success', title: 'تم إلغاء أمر الشراء' }); setCancelOpen(false); setCancelReason(''); refetch(); },
      },
    );
  }

  function handleClose() {
    closeMutation.mutate(
      { id: numericId, reason: closeReason || undefined },
      {
        onSuccess: () => { notify({ type: 'success', title: 'تم إغلاق أمر الشراء' }); setCloseOpen(false); setCloseReason(''); refetch(); },
      },
    );
  }

  const formData: CreatePurchaseOrderFormData = {
    supplierPartyId: detail.supplierPartyId,
    warehouseId: null,
    deliveryLocationId: null,
    currencyCode: null,
    exchangeRate: null,
    paymentTerms: detail.paymentTerms ?? null,
    deliveryTerms: detail.deliveryTerms ?? null,
    expectedDeliveryDate: detail.expectedDeliveryDate ?? null,
    notes: detail.notes ?? null,
    lines: lines.map((l) => ({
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
      notes: l.notes ?? null,
    })),
  };

  return (
    <Page
      title={`أمر شراء ${detail.purchaseOrderNumber || detail.poNumber}`}
      description={
        <span className="flex flex-wrap items-center gap-3">
          <StatusBadge variant={purchaseOrderStatusVariant[status]}>
            {purchaseOrderStatusLabels[status]}
          </StatusBadge>
          <Badge variant="outline">{detail.supplierName ?? `#${detail.supplierPartyId}`}</Badge>
          <Badge variant="outline">{detail.poDate}</Badge>
        </span>
      }
      onBack={() => navigate('/procurement/purchase-orders')}
      maxWidth="full"
      actions={
        <div className="flex gap-2">
          {canEdit && (
            <Button
              variant="outline"
              icon={<Pencil size={14} />}
              onClick={() => navigate(`/procurement/purchase-orders/${detail.id}/edit`)}
            >
              تعديل
            </Button>
          )}
          {canSubmit && (
            <Button variant="primary" icon={<Send size={14} />} onClick={handleSubmit} loading={submitMutation.isPending}>
              تقديم
            </Button>
          )}
          {canApprove && (
            <Button variant="primary" icon={<CheckCircle size={14} />} onClick={handleApprove} loading={approveMutation.isPending}>
              اعتماد
            </Button>
          )}
          {canIssue && (
            <Button variant="primary" icon={<Zap size={14} />} onClick={handleIssue} loading={issueMutation.isPending}>
              إصدار
            </Button>
          )}
          {canCreateAccrual && (
            <Button variant="outline" icon={<BookOpen size={14} />} onClick={() => { setAccrualAmount(detail.grandTotal ?? 0); setAccrualOpen(true); }} loading={createAccrualMutation.isPending}>
              إنشاء قيد استحقاق
            </Button>
          )}
          {canClose && (
            <Button variant="outline" icon={<Lock size={14} />} onClick={() => setCloseOpen(true)}>
              إغلاق
            </Button>
          )}
          {canCancel && (
            <Button variant="destructive" icon={<Ban size={14} />} onClick={() => setCancelOpen(true)}>
              إلغاء
            </Button>
          )}
          {canCreateGrn && (
            <Button
              variant="outline"
              icon={<PackageCheck size={14} />}
              onClick={() => navigate(`/procurement/goods-receipt-notes/create?purchaseOrderId=${numericId}`)}
            >
              إشعار استلام جديد
            </Button>
          )}
          {canCreateSupplierInvoice && (
            <Button
              variant="outline"
              icon={<FileText size={14} />}
              onClick={() => navigate(`/procurement/supplier-invoices/create?purchaseOrderId=${numericId}`)}
            >
              فاتورة مورد جديدة
            </Button>
          )}
        </div>
      }
    >
      {/* التخطيط الرئيسي: عمودان على سطح المكتب */}
      <div className="grid grid-cols-1 lg:grid-cols-12 gap-6">
        {/* العمود الأيسر: النموذج + تقدم الاستلام */}
        <div className="lg:col-span-8 space-y-6">
          <ProcurementPurchaseOrdersForm
            initialData={formData}
            readOnly
            onSubmit={() => {}}
            onCancel={() => navigate('/procurement/purchase-orders')}
            supplierOptions={suppliers.map((s) => ({ value: String(s.id), label: s.nameAr }))}
            itemOptions={items.map((i) => ({ value: String(i.id), label: `${i.code} - ${i.name}` }))}
            unitOptions={units.map((u) => ({ value: String(u.id), label: u.name }))}
            warehouseOptions={warehouses.map((w) => ({ value: String(w.id), label: `${w.code} - ${w.name}` }))}
            locationOptions={locations.map((l) => ({ value: String(l.id), label: l.name }))}
            currencyOptions={currencies.map((c) => ({ value: c.code, label: `${c.code} - ${c.nameAr}` }))}
            currencies={currencies}
          />

          {/* تقدم الاستلام */}
          {totalOrdered > 0 && (
            <Card>
              <div className="flex items-center justify-between mb-4">
                <h2 className="text-label-md text-[var(--color-on-surface)]">تقدم الاستلام</h2>
                <span className="text-sm tabular-nums text-[var(--color-on-surface-variant)]">{deliveryProgress}%</span>
              </div>
              <div className="h-3 w-full bg-[var(--color-surface-container)] rounded-full overflow-hidden mb-3">
                <div
                  className="h-full bg-[var(--color-primary)] rounded-full transition-all"
                  style={{ width: `${deliveryProgress}%` }}
                />
              </div>
              <div className="flex justify-between text-sm text-[var(--color-on-surface-variant)]">
                <span>المستلم: {totalReceived}</span>
                <span>المتبقي: {totalOrdered - totalReceived}</span>
                <span>الإجمالي: {totalOrdered}</span>
              </div>
            </Card>
          )}

          {/* سجل الحالات */}
          <StatusLogPanel documentType="PurchaseOrder" documentId={numericId} />
        </div>

        {/* العمود الأيمن: المرفقات + الملخص المالي */}
        <div className="lg:col-span-4 space-y-6">
          <AttachmentsPanel documentType="PurchaseOrder" documentId={numericId} showGate={canSubmit || canApprove} />

          {/* الملخص المالي */}
          <Card>
            <h2 className="text-label-md mb-4 text-[var(--color-on-surface)]">الملخص المالي</h2>
            <div className="space-y-2 text-sm">
              <div className="flex justify-between">
                <span className="text-[var(--color-on-surface-variant)]">المجموع الفرعي</span>
                <MoneyDisplay value={detail.subTotal ?? 0} />
              </div>
              <div className="flex justify-between">
                <span className="text-[var(--color-on-surface-variant)]">الخصم</span>
                <span className="text-[var(--color-error)]">-<MoneyDisplay value={detail.discountAmount ?? 0} /></span>
              </div>
              <div className="flex justify-between">
                <span className="text-[var(--color-on-surface-variant)]">الضريبة</span>
                <span>+<MoneyDisplay value={detail.taxAmount ?? 0} /></span>
              </div>
              {detail.shippingCost ? (
                <div className="flex justify-between">
                  <span className="text-[var(--color-on-surface-variant)]">الشحن</span>
                  <span>+<MoneyDisplay value={detail.shippingCost} /></span>
                </div>
              ) : null}
              {detail.otherCharges ? (
                <div className="flex justify-between">
                  <span className="text-[var(--color-on-surface-variant)]">رسوم أخرى</span>
                  <span>+<MoneyDisplay value={detail.otherCharges} /></span>
                </div>
              ) : null}
              <div className="flex justify-between border-t border-[var(--color-outline-variant)] pt-2 text-label-md">
                <span>الإجمالي</span>
                <MoneyDisplay value={detail.grandTotal ?? 0} />
              </div>
            </div>
          </Card>

          {/* روابط مصدرية */}
          {(detail.purchaseRequestId || detail.quotationId) && (
            <Card>
              <h2 className="text-label-md mb-4 text-[var(--color-on-surface)]">المستندات المصدرية</h2>
              <div className="space-y-2 text-sm">
                {detail.purchaseRequestId && (
                  <div>
                    <span className="text-[var(--color-on-surface-variant)]">طلب الشراء: </span>
                    <Link
                      to={`/procurement/purchase-requests/${detail.purchaseRequestId}`}
                      className="text-[var(--color-primary)] hover:underline font-mono"
                    >
                      #{detail.purchaseRequestId}
                    </Link>
                  </div>
                )}
                {detail.quotationId && (
                  <div>
                    <span className="text-[var(--color-on-surface-variant)]">عرض السعر: </span>
                    <Link
                      to={`/procurement/quotations/${detail.quotationId}`}
                      className="text-[var(--color-primary)] hover:underline font-mono"
                    >
                      #{detail.quotationId}
                    </Link>
                  </div>
                )}
              </div>
            </Card>
          )}
        </div>
      </div>

      {/* نافذة الإلغاء */}
      <Dialog
        open={cancelOpen}
        onClose={() => setCancelOpen(false)}
        title="إلغاء أمر الشراء"
        footer={
          <>
            <Button variant="ghost" onClick={() => setCancelOpen(false)}>تراجع</Button>
            <Button variant="destructive" onClick={handleCancel} disabled={!cancelReason.trim() || cancelMutation.isPending} loading={cancelMutation.isPending}>
              تأكيد الإلغاء
            </Button>
          </>
        }
      >
        <Textarea
          label="سبب الإلغاء"
          required
          value={cancelReason}
          onChange={(e) => setCancelReason(e.target.value)}
          rows={3}
          placeholder="اذكر سبب الإلغاء..."
        />
      </Dialog>

      {/* نافذة إنشاء قيد استحقاق */}
      <Dialog
        open={accrualOpen}
        onClose={() => setAccrualOpen(false)}
        title="إنشاء قيد استحقاق"
        footer={
          <>
            <Button variant="ghost" onClick={() => setAccrualOpen(false)}>إلغاء</Button>
            <Button variant="primary" onClick={handleCreateAccrual} loading={createAccrualMutation.isPending}>
              إنشاء
            </Button>
          </>
        }
      >
        <div className="space-y-4">
          <div>
            <Combobox
              label="حساب المصاريف"
              value={accrualExpenseAccountId ? String(accrualExpenseAccountId) : ''}
              onChange={(value) => setAccrualExpenseAccountId(Number(value) || 0)}
              placeholder="اختر حساب المصاريف..."
              searchPlaceholder="بحث برقم أو اسم الحساب..."
              options={accounts.map((account) => ({ value: String(account.id), label: `${account.code} - ${account.name}` }))}
            />
          </div>
          <div>
            <Combobox
              label="حساب الالتزام"
              value={accrualLiabilityAccountId ? String(accrualLiabilityAccountId) : ''}
              onChange={(value) => setAccrualLiabilityAccountId(Number(value) || 0)}
              placeholder="اختر حساب الالتزام..."
              searchPlaceholder="بحث برقم أو اسم الحساب..."
              options={accounts.map((account) => ({ value: String(account.id), label: `${account.code} - ${account.name}` }))}
            />
          </div>
          <div>
            <label className="text-sm">المبلغ</label>
            <input
              type="number"
              className="w-full border rounded p-2"
              value={accrualAmount}
              onChange={(e) => setAccrualAmount(Number(e.target.value))}
            />
          </div>
          <div>
            <label className="text-sm">ملاحظات</label>
            <textarea
              className="w-full border rounded p-2"
              value={accrualNarration}
              onChange={(e) => setAccrualNarration(e.target.value)}
            />
          </div>
        </div>
      </Dialog>

      {/* نافذة الإغلاق */}
      <Dialog
        open={closeOpen}
        onClose={() => setCloseOpen(false)}
        title="إغلاق أمر الشراء"
        footer={
          <>
            <Button variant="ghost" onClick={() => setCloseOpen(false)}>تراجع</Button>
            <Button variant="primary" onClick={handleClose} disabled={closeMutation.isPending} loading={closeMutation.isPending}>
              تأكيد الإغلاق
            </Button>
          </>
        }
      >
        <div className="space-y-4">
          <p className="text-sm text-[var(--color-on-surface-variant)]">سيتم تحرير الكميات والالتزامات المتبقية.</p>
          <Textarea
            label="سبب الإغلاق"
            value={closeReason}
            onChange={(e) => setCloseReason(e.target.value)}
            rows={3}
            placeholder="سبب الإغلاق (اختياري)..."
          />
        </div>
      </Dialog>
    </Page>
  );
}
