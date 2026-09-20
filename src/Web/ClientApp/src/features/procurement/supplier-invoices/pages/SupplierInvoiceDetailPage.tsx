import { useState } from 'react';
import { useParams, useNavigate, Link } from 'react-router-dom';
import { Page, Button, Card, Badge, Dialog, Textarea, EmptyState, MoneyDisplay } from '@/components/ui';
import { StatusBadge } from '@/components/ui/StatusBadge';
import { DetailField } from '@/components/DetailField';
import { CheckCircle, Send, XCircle } from 'lucide-react';
import { useSupplierInvoiceDetail, useSubmitSupplierInvoice, useMatchSupplierInvoice, useCancelSupplierInvoice } from '../hooks/useSupplierInvoices';
import { supplierInvoiceStatusLabels, supplierInvoiceStatusVariant, type SupplierInvoiceStatus } from '../shared/types';
import { getQueryErrorMessage } from '@/shared/api/query-error';

export default function SupplierInvoiceDetailPage() {
  const { id } = useParams<{ id: string }>();
  const navigate = useNavigate();
  const invoiceId = parseInt(id || '0');
  const { data: invoice, isLoading, error, refetch } = useSupplierInvoiceDetail(invoiceId);
  const submitMutation = useSubmitSupplierInvoice();
  const matchMutation = useMatchSupplierInvoice();
  const cancelMutation = useCancelSupplierInvoice();
  const [cancelOpen, setCancelOpen] = useState(false);
  const [cancelNotes, setCancelNotes] = useState('');

  if (isLoading) return <Page title="" loading>{null}</Page>;
  if (error) return <Page title="" error={getQueryErrorMessage(error)} onRetry={() => refetch()}>{null}</Page>;
  if (!invoice) {
    return (
      <Page title="" onBack={() => navigate('/procurement/supplier-invoices')}>
        <EmptyState message="فاتورة المورد غير موجودة" />
      </Page>
    );
  }

  const status = invoice.status as SupplierInvoiceStatus;

  const handleSubmit = async () => {
    try {
      await submitMutation.mutateAsync(invoiceId);
      navigate('/procurement/supplier-invoices');
    } catch {
      // Error handled by mutation
    }
  };

  const handleMatch = async () => {
    try {
      await matchMutation.mutateAsync(invoiceId);
      navigate('/procurement/supplier-invoices');
    } catch {
      // Error handled by mutation
    }
  };

  const handleCancel = async () => {
    try {
      await cancelMutation.mutateAsync({ id: invoiceId, notes: cancelNotes || undefined });
      setCancelOpen(false);
      setCancelNotes('');
      navigate('/procurement/supplier-invoices');
    } catch {
      // Error handled by mutation
    }
  };

  const canSubmit = status === 'Draft';
  const canMatch = status === 'Submitted';
  const canCancel = status === 'Draft' || status === 'Submitted' || status === 'Matched' || status === 'Disputed';
  const invoiceLines = invoice.details ?? [];

  return (
    <Page
      title={`فاتورة مورد ${invoice.invoiceNumber}`}
      description={
        <span className="flex flex-wrap items-center gap-3">
          <StatusBadge variant={supplierInvoiceStatusVariant[status]}>
            {supplierInvoiceStatusLabels[status]}
          </StatusBadge>
          <Badge variant="outline">{invoice.supplierName || `#${invoice.supplierPartyId}`}</Badge>
          <Badge variant="outline">{new Date(invoice.invoiceDate).toLocaleDateString('ar-YE')}</Badge>
        </span>
      }
      onBack={() => navigate('/procurement/supplier-invoices')}
      maxWidth="full"
      actions={
        <div className="flex gap-2">
          {canCancel && (
            <Button variant="destructive" icon={<XCircle size={14} />} onClick={() => setCancelOpen(true)} loading={cancelMutation.isPending}>
              إلغاء
            </Button>
          )}
          {canMatch && (
            <Button variant="primary" icon={<CheckCircle size={14} />} onClick={handleMatch} loading={matchMutation.isPending}>
              مطابقة
            </Button>
          )}
          {canSubmit && (
            <Button variant="primary" icon={<Send size={14} />} onClick={handleSubmit} loading={submitMutation.isPending}>
              تقديم
            </Button>
          )}
        </div>
      }
    >
      <div className="grid grid-cols-1 lg:grid-cols-12 gap-6">
        {/* العمود الأيسر: التفاصيل والبنود */}
        <div className="lg:col-span-8 space-y-6">
          <Card>
            <h2 className="text-label-md mb-4 text-[var(--color-on-surface)]">تفاصيل الفاتورة</h2>
            <div className="grid grid-cols-1 gap-3 sm:grid-cols-12">
              <DetailField label="رقم الفاتورة" value={invoice.invoiceNumber} className="sm:col-span-6" />
              <DetailField label="رقم فاتورة المورد" value={invoice.supplierInvoiceNumber} className="sm:col-span-6" />
              <DetailField
                label="التاريخ"
                value={new Date(invoice.invoiceDate).toLocaleDateString('ar-YE')}
                className="sm:col-span-6"
              />
              <DetailField
                label="تاريخ الاستحقاق"
                value={invoice.dueDate ? new Date(invoice.dueDate).toLocaleDateString('ar-YE') : null}
                className="sm:col-span-6"
              />
              {invoice.currencyCode ? (
                <DetailField label="العملة" value={invoice.currencyCode} className="sm:col-span-6" />
              ) : null}
              {invoice.exchangeRate != null ? (
                <DetailField
                  label="سعر الصرف"
                  value={invoice.exchangeRate.toLocaleString('ar-YE')}
                  className="sm:col-span-6"
                />
              ) : null}
              {invoice.notes ? (
                <DetailField label="ملاحظات" value={invoice.notes} className="sm:col-span-12" />
              ) : null}
            </div>
          </Card>

          {invoiceLines.length > 0 && (
            <Card>
              <div className="flex items-center justify-between mb-4">
                <h2 className="text-label-md text-[var(--color-on-surface)]">بنود الفاتورة</h2>
                <span className="text-sm text-[var(--color-on-surface-variant)]">{invoiceLines.length} بند</span>
              </div>
              <div className="overflow-x-auto border border-[var(--color-outline-variant)] rounded-xl">
                <table className="w-full text-sm border-collapse">
                  <thead>
                    <tr className="border-b-2 border-[var(--color-outline-variant)] bg-[var(--color-surface-container-low)]">
                      <th className="px-4 py-3 text-start font-semibold">الصنف</th>
                      <th className="px-4 py-3 text-start font-semibold">الكمية</th>
                      <th className="px-4 py-3 text-start font-semibold">سعر الوحدة</th>
                      <th className="px-4 py-3 text-start font-semibold">الخصم</th>
                      <th className="px-4 py-3 text-start font-semibold">الضريبة</th>
                      <th className="px-4 py-3 text-start font-semibold">الإجمالي</th>
                      <th className="px-4 py-3 text-start font-semibold">ملاحظات</th>
                    </tr>
                  </thead>
                  <tbody>
                    {invoiceLines.map((line) => (
                      <tr key={line.id} className="border-b border-[var(--color-outline-variant)] last:border-b-0">
                        <td className="px-4 py-3">{line.itemNameAr || line.itemName || line.itemId}</td>
                        <td className="px-4 py-3 tabular-nums">{line.quantity}</td>
                        <td className="px-4 py-3 tabular-nums font-mono">{line.unitPrice.toLocaleString('ar-YE')}</td>
                        <td className="px-4 py-3 tabular-nums font-mono">{line.discountAmount?.toLocaleString('ar-YE') ?? '-'}</td>
                        <td className="px-4 py-3 tabular-nums font-mono">{line.taxAmount?.toLocaleString('ar-YE') ?? '-'}</td>
                        <td className="px-4 py-3 tabular-nums font-mono font-semibold">{line.lineTotal?.toLocaleString('ar-YE') ?? '-'}</td>
                        <td className="px-4 py-3">{line.notes ?? '-'}</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            </Card>
          )}
        </div>

        {/* العمود الأيمن: الملخص المالي والمستندات المصدرية */}
        <div className="lg:col-span-4 space-y-6">
          <Card>
            <h2 className="text-label-md mb-4 text-[var(--color-on-surface)]">الملخص المالي</h2>
            <div className="space-y-2 text-sm">
              <div className="flex justify-between">
                <span className="text-[var(--color-on-surface-variant)]">المجموع الفرعي</span>
                <MoneyDisplay value={invoice.subTotal ?? 0} />
              </div>
              <div className="flex justify-between">
                <span className="text-[var(--color-on-surface-variant)]">الخصم</span>
                <span className="text-[var(--color-error)]">-<MoneyDisplay value={invoice.discountAmount ?? 0} /></span>
              </div>
              <div className="flex justify-between">
                <span className="text-[var(--color-on-surface-variant)]">الضريبة</span>
                <span>+<MoneyDisplay value={invoice.taxAmount ?? 0} /></span>
              </div>
              {invoice.shippingCost ? (
                <div className="flex justify-between">
                  <span className="text-[var(--color-on-surface-variant)]">الشحن</span>
                  <span>+<MoneyDisplay value={invoice.shippingCost} /></span>
                </div>
              ) : null}
              <div className="flex justify-between border-t border-[var(--color-outline-variant)] pt-2 text-label-md">
                <span>الإجمالي</span>
                <MoneyDisplay value={invoice.grandTotal ?? 0} />
              </div>
            </div>
          </Card>

          {invoice.purchaseOrderId > 0 && (
            <Card>
              <h2 className="text-label-md mb-4 text-[var(--color-on-surface)]">المستندات المصدرية</h2>
              <div className="space-y-2 text-sm">
                <div>
                  <span className="text-[var(--color-on-surface-variant)]">أمر الشراء: </span>
                  <Link
                    to={`/procurement/purchase-orders/${invoice.purchaseOrderId}`}
                    className="text-[var(--color-primary)] hover:underline font-mono"
                  >
                    {invoice.purchaseOrderNumber || `#${invoice.purchaseOrderId}`}
                  </Link>
                </div>
              </div>
            </Card>
          )}
        </div>
      </div>

      <Dialog
        open={cancelOpen}
        onClose={() => { setCancelOpen(false); setCancelNotes(''); }}
        title="إلغاء الفاتورة"
        footer={
          <>
            <Button variant="ghost" onClick={() => { setCancelOpen(false); setCancelNotes(''); }}>تراجع</Button>
            <Button variant="destructive" onClick={handleCancel} loading={cancelMutation.isPending} disabled={cancelMutation.isPending}>
              تأكيد الإلغاء
            </Button>
          </>
        }
      >
        <div className="space-y-4">
          <p className="text-sm text-[var(--color-on-surface-variant)]">هل أنت متأكد من إلغاء هذه الفاتورة؟</p>
          <Textarea
            label="ملاحظات الإلغاء (اختياري)"
            value={cancelNotes}
            onChange={(e) => setCancelNotes(e.target.value)}
            rows={3}
          />
        </div>
      </Dialog>
    </Page>
  );
}
