import { useState } from 'react';
import { useParams, useNavigate } from 'react-router-dom';
import { Page, Button, Card, Badge, Dialog, Textarea, EmptyState } from '@/components/ui';
import { StatusBadge } from '@/components/ui/StatusBadge';
import { DetailField } from '@/components/DetailField';
import { CheckCircle, XCircle } from 'lucide-react';
import { useGRNDetail, useConfirmGRN, useRejectGRN } from '../hooks/useGRNs';
import { grnStatusLabels, grnStatusVariant } from '../shared/types';
import { usePermission } from '@/shared/hooks/usePermission';
import { PROCUREMENT_PERMISSIONS } from '@/shared/constants/permissions';
import { getQueryErrorMessage } from '@/shared/api/query-error';

export default function GRNDetailPage() {
  const { id } = useParams<{ id: string }>();
  const navigate = useNavigate();
  const grnId = parseInt(id || '0');
  const { data: grn, isLoading, error, refetch } = useGRNDetail(grnId);
  const confirmGRN = useConfirmGRN();
  const rejectGRN = useRejectGRN();
  const [rejectOpen, setRejectOpen] = useState(false);
  const [rejectNotes, setRejectNotes] = useState('');
  const [confirmOpen, setConfirmOpen] = useState(false);

  const { hasPermission: canConfirm } = usePermission(PROCUREMENT_PERMISSIONS.GoodsReceipts.Confirm);
  const { hasPermission: canReject } = usePermission(PROCUREMENT_PERMISSIONS.GoodsReceipts.Reject);

  if (isLoading) return <Page title="" loading>{null}</Page>;
  if (error) return <Page title="" error={getQueryErrorMessage(error)} onRetry={() => refetch()}>{null}</Page>;
  if (!grn) {
    return (
      <Page title="" onBack={() => navigate('/procurement/goods-receipt-notes')}>
        <EmptyState message="إشعار الاستلام غير موجود" />
      </Page>
    );
  }

  const handleConfirm = async () => {
    try {
      await confirmGRN.mutateAsync(grnId);
      setConfirmOpen(false);
      navigate('/procurement/goods-receipt-notes');
    } catch {
      // error handled by mutation onError
    }
  };

  const handleReject = async () => {
    if (!rejectNotes.trim()) return;
    try {
      await rejectGRN.mutateAsync({ id: grnId, notes: rejectNotes });
      setRejectOpen(false);
      setRejectNotes('');
      navigate('/procurement/goods-receipt-notes');
    } catch {
      // error handled by mutation onError
    }
  };

  const status = grn.status;
  const isDraft = status === 'Draft';

  const headerActions = (
    <div className="flex gap-2">
      {isDraft && canReject && (
        <Button variant="destructive" icon={<XCircle size={14} />} onClick={() => setRejectOpen(true)} loading={rejectGRN.isPending}>
          رفض
        </Button>
      )}
      {isDraft && canConfirm && (
        <Button variant="primary" icon={<CheckCircle size={14} />} onClick={() => setConfirmOpen(true)} loading={confirmGRN.isPending}>
          تأكيد
        </Button>
      )}
    </div>
  );

  return (
    <Page
      title={`إشعار استلام ${grn.grnNumber}`}
      description={
        <span className="flex flex-wrap items-center gap-3">
          <StatusBadge variant={grnStatusVariant[status]}>
            {grnStatusLabels[status]}
          </StatusBadge>
          <Badge variant="outline">{grn.purchaseOrderNumber || `#${grn.purchaseOrderId}`}</Badge>
          <Badge variant="outline">{new Date(grn.grnDate).toLocaleDateString('ar-YE')}</Badge>
          {grn.supplierName ? <Badge variant="outline">{grn.supplierName}</Badge> : null}
        </span>
      }
      onBack={() => navigate('/procurement/goods-receipt-notes')}
      maxWidth="full"
      actions={headerActions}
    >
      <div className="grid grid-cols-1 lg:grid-cols-12 gap-6">
        {/* العمود الأيسر: البنود */}
        <div className="lg:col-span-8 space-y-6">
          <Card>
            <h2 className="text-label-md mb-4 text-[var(--color-on-surface)]">تفاصيل إشعار الاستلام</h2>
            <div className="grid grid-cols-1 gap-3 sm:grid-cols-12">
              <DetailField label="المستودع" value={grn.warehouseName} className="sm:col-span-6" />
              {grn.locationName ? (
                <DetailField label="الموقع" value={grn.locationName} className="sm:col-span-6" />
              ) : null}
              {grn.receivedByName ? (
                <DetailField label="تم الاستلام بواسطة" value={grn.receivedByName} className="sm:col-span-6" />
              ) : null}
              {grn.notes ? (
                <DetailField label="ملاحظات" value={grn.notes} className="sm:col-span-12" />
              ) : null}
            </div>
          </Card>

          {grn.lines && grn.lines.length > 0 && (
            <Card>
              <div className="flex items-center justify-between mb-4">
                <h2 className="text-label-md text-[var(--color-on-surface)]">بنود الاستلام</h2>
                <span className="text-sm text-[var(--color-on-surface-variant)]">{grn.lines.length} بند</span>
              </div>
                <div className="overflow-x-auto border border-[var(--color-outline-variant)] rounded-xl">
                  <table className="w-full text-sm border-collapse">
                    <thead>
                      <tr className="border-b-2 border-[var(--color-outline-variant)] bg-[var(--color-surface-container-low)]">
                        <th className="px-4 py-3 text-start font-semibold">#</th>
                        <th className="px-4 py-3 text-start font-semibold">الصنف</th>
                        <th className="px-4 py-3 text-start font-semibold">الوحدة</th>
                        <th className="px-4 py-3 text-start font-semibold">المطلوب</th>
                        <th className="px-4 py-3 text-start font-semibold">المستلم</th>
                        <th className="px-4 py-3 text-start font-semibold">المقبولة</th>
                        <th className="px-4 py-3 text-start font-semibold">المرفوضة</th>
                        <th className="px-4 py-3 text-start font-semibold">المتبقي</th>
                        <th className="px-4 py-3 text-start font-semibold">سعر الوحدة</th>
                        <th className="px-4 py-3 text-start font-semibold">الإجمالي</th>
                        <th className="px-4 py-3 text-start font-semibold">الدفعة</th>
                        <th className="px-4 py-3 text-start font-semibold">تاريخ الانتهاء</th>
                        <th className="px-4 py-3 text-start font-semibold">ملاحظات</th>
                      </tr>
                    </thead>
                    <tbody>
                      {grn.lines.map((line, idx) => (
                        <tr key={line.id} className="border-b border-[var(--color-outline-variant)] last:border-b-0">
                          <td className="px-4 py-3 text-[var(--color-on-surface-variant)]">{idx + 1}</td>
                          <td className="px-4 py-3">{line.itemName || line.itemId}</td>
                          <td className="px-4 py-3">{line.unitName || line.unitId}</td>
                          <td className="px-4 py-3 tabular-nums">{line.orderedQuantity}</td>
                          <td className="px-4 py-3 tabular-nums font-semibold">{line.receivedQuantity}</td>
                          <td className="px-4 py-3 tabular-nums">{line.acceptedQuantity ?? '-'}</td>
                          <td className="px-4 py-3 tabular-nums">{line.rejectedQuantity ?? '-'}</td>
                          <td className="px-4 py-3 tabular-nums">{line.remainingQuantity}</td>
                          <td className="px-4 py-3 tabular-nums font-mono">{line.unitCost?.toLocaleString('ar-YE') ?? '-'}</td>
                          <td className="px-4 py-3 tabular-nums font-mono font-semibold">{line.totalCost?.toLocaleString('ar-YE') ?? '-'}</td>
                          <td className="px-4 py-3">{line.batchNumber ?? '-'}</td>
                          <td className="px-4 py-3">{line.expiryDate ? new Date(line.expiryDate).toLocaleDateString('ar-YE') : '-'}</td>
                          <td className="px-4 py-3">{line.notes ?? '-'}</td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
            </Card>
          )}
        </div>

        {/* العمود الأيمن: معلومات إضافية */}
        <div className="lg:col-span-4 space-y-6">
          <Card>
            <h2 className="text-label-md mb-4 text-[var(--color-on-surface)]">ملخص الاستلام</h2>
            <div className="space-y-2 text-sm">
              <div className="flex justify-between">
                <span className="text-[var(--color-on-surface-variant)]">عدد البنود</span>
                <span className="tabular-nums">{grn.lines?.length ?? 0}</span>
              </div>
              <div className="flex justify-between">
                <span className="text-[var(--color-on-surface-variant)]">إجمالي المستلم</span>
                <span className="tabular-nums">{grn.lines?.reduce((s, l) => s + l.receivedQuantity, 0) ?? 0}</span>
              </div>
              <div className="flex justify-between">
                <span className="text-[var(--color-on-surface-variant)]">إجمالي المقبولة</span>
                <span className="tabular-nums">{grn.lines?.reduce((s, l) => s + (l.acceptedQuantity ?? 0), 0) ?? 0}</span>
              </div>
              <div className="flex justify-between">
                <span className="text-[var(--color-on-surface-variant)]">إجمالي المرفوضة</span>
                <span className="tabular-nums text-[var(--color-error)]">{grn.lines?.reduce((s, l) => s + (l.rejectedQuantity ?? 0), 0) ?? 0}</span>
              </div>
            </div>
          </Card>
        </div>
      </div>

      {/* نافذة التأكيد */}
      <Dialog
        open={confirmOpen}
        onClose={() => setConfirmOpen(false)}
        title="تأكيد إشعار الاستلام"
        footer={
          <>
            <Button variant="ghost" onClick={() => setConfirmOpen(false)}>تراجع</Button>
            <Button
              variant="primary"
              onClick={handleConfirm}
              loading={confirmGRN.isPending}
            >
              تأكيد الاستلام
            </Button>
          </>
        }
      >
        <p className="text-sm text-[var(--color-on-surface-variant)]">
          سيتم ترحيل الكميات المقبولة إلى أرصدة أمر الشراء والمخزون وتحرير الالتزامات. لا يمكن التراجع بعد التأكيد.
        </p>
      </Dialog>

      {/* نافذة الرفض */}
      <Dialog
        open={rejectOpen}
        onClose={() => { setRejectOpen(false); setRejectNotes(''); }}
        title="رفض إشعار الاستلام"
        footer={
          <>
            <Button variant="ghost" onClick={() => { setRejectOpen(false); setRejectNotes(''); }}>تراجع</Button>
            <Button variant="destructive" onClick={handleReject} loading={rejectGRN.isPending} disabled={rejectGRN.isPending || !rejectNotes.trim()}>
              رفض
            </Button>
          </>
        }
      >
        <Textarea
          label="سبب الرفض"
          required
          value={rejectNotes}
          onChange={(e) => setRejectNotes(e.target.value)}
          placeholder="اذكر سبب الرفض..."
          rows={3}
        />
      </Dialog>
    </Page>
  );
}
