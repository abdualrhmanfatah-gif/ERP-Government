import { useState } from 'react';
import { useParams, useNavigate } from 'react-router-dom';
import { usePurchaseRequestDetail, useSubmitPurchaseRequest, useApprovePurchaseRequest, useRejectPurchaseRequest, useCancelPurchaseRequest } from '../hooks/usePurchaseRequests';
import { useItemsList, useUnitsList, useDepartmentsList, useCostCentersList } from '../shared/catalog-hooks';
import { purchaseRequestStatusLabels, purchaseRequestPriorityLabels, purchaseRequestStatusVariant, purchaseRequestPriorityVariant, type PurchaseRequestStatus, type PurchaseRequestPriority } from '../shared/types';
import { StatusLogPanel } from '@/components/DocumentsStatusLogPanel';
import { AttachmentsPanel } from '@/components/DocumentsAttachmentsPanel';
import { Page, Button, Card, Dialog, Textarea, EmptyState, StatusBadge, Badge, MoneyDisplay } from '@/components/ui';
import { Pencil, Send, CheckCircle, XCircle, Ban, FileText } from 'lucide-react';
import { notify } from '@/features/notifications/notify';
import { getQueryErrorMessage } from '@/shared/api/query-error';
import { PurchaseRequestForm } from '../components/PurchaseRequestForm';

export default function PurchaseRequestDetailPage() {
  const { id } = useParams<{ id: string }>();
  const numericId = Number(id);
  const navigate = useNavigate();
  const { data: detail, isLoading, error, refetch } = usePurchaseRequestDetail(numericId);

  const { data: items } = useItemsList();
  const { data: units } = useUnitsList();
  const { data: departments } = useDepartmentsList();
  const { data: costCenters } = useCostCentersList();

  const submitMutation = useSubmitPurchaseRequest();
  const approveMutation = useApprovePurchaseRequest();
  const rejectMutation = useRejectPurchaseRequest();
  const cancelMutation = useCancelPurchaseRequest();

  const [dialogState, setDialogState] = useState<'reject' | 'cancel' | null>(null);
  const [rejectReason, setRejectReason] = useState('');
  const [cancelReason, setCancelReason] = useState('');

  if (isLoading) return <Page title="" loading>{null}</Page>;
  if (error) return <Page title="" error={getQueryErrorMessage(error)} onRetry={() => refetch()}>{null}</Page>;
  if (!detail) {
    return (
      <Page title="" onBack={() => navigate('/procurement/purchase-requests')}>
        <EmptyState message="طلب الشراء غير موجود" />
      </Page>
    );
  }

  const status = detail.status as string;
  const canSubmit = status === 'Draft';
  const canEdit = status === 'Draft';
  const canApprove = status === 'Submitted';
  const canReject = status === 'Submitted';
  const canCancel = status === 'Draft' || status === 'Approved';

  const handleSubmit = () => {
    submitMutation.mutate(detail.id, {
      onSuccess: () => notify({ type: 'success', title: 'تم تقديم طلب الشراء' }),
    });
  };

  const handleApprove = () => {
    approveMutation.mutate(detail.id, {
      onSuccess: () => {
        notify({ type: 'success', title: 'تم اعتماد طلب الشراء' });
        setDialogState(null);
      },
    });
  };

  const handleReject = () => {
    if (!rejectReason.trim()) {
      notify({ type: 'error', title: 'سبب الرفض مطلوب' });
      return;
    }
    rejectMutation.mutate({ id: detail.id, reason: rejectReason.trim() }, {
      onSuccess: () => {
        notify({ type: 'success', title: 'تم رفض طلب الشراء' });
        setDialogState(null);
        setRejectReason('');
      },
    });
  };

  const handleCancel = () => {
    if (!cancelReason.trim()) {
      notify({ type: 'error', title: 'سبب الإلغاء مطلوب' });
      return;
    }
    cancelMutation.mutate({ id: detail.id, reason: cancelReason.trim() }, {
      onSuccess: () => {
        notify({ type: 'success', title: 'تم إلغاء طلب الشراء' });
        setDialogState(null);
        setCancelReason('');
      },
    });
  };

  const headerActions = (
    <div className="flex gap-2">
      {canEdit && (
        <Button variant="outline" icon={<Pencil size={14} />} onClick={() => navigate(`/procurement/purchase-requests/${detail.id}/edit`)}>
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
      {canReject && (
        <Button variant="destructive" icon={<XCircle size={14} />} onClick={() => setDialogState('reject')}>
          رفض
        </Button>
      )}
      {canCancel && (
        <Button variant="destructive" icon={<Ban size={14} />} onClick={() => setDialogState('cancel')}>
          إلغاء
        </Button>
      )}
      {status === 'Approved' && (
        <Button variant="outline" icon={<FileText size={14} />} onClick={() => navigate(`/procurement/purchase-orders/create?purchaseRequestId=${detail.id}`)}>
          أمر شراء مباشر
        </Button>
      )}
    </div>
  );

  const statusValue = detail.status as PurchaseRequestStatus;
  const estimatedTotal = (detail.lines ?? []).reduce(
    (sum, line) => sum + (line.unitCostEstimate ?? 0) * line.requestedQuantity,
    0,
  );

  return (
    <Page
      title={`طلب شراء ${detail.requestNumber}`}
      description={
        <span className="flex flex-wrap items-center gap-3">
          <StatusBadge variant={purchaseRequestStatusVariant[statusValue]}>
            {purchaseRequestStatusLabels[statusValue]}
          </StatusBadge>
          <Badge variant="outline">{detail.requesterName}</Badge>
          <Badge variant="outline">{new Date(detail.requestDate).toLocaleDateString('ar-YE')}</Badge>
          <Badge variant={purchaseRequestPriorityVariant[detail.priority as PurchaseRequestPriority]}>
            {purchaseRequestPriorityLabels[detail.priority as PurchaseRequestPriority]}
          </Badge>
        </span>
      }
      onBack={() => navigate('/procurement/purchase-requests')}
      maxWidth="full"
      actions={headerActions}
    >
      {/* التخطيط الرئيسي: عمودان */}
      <div className="grid grid-cols-1 lg:grid-cols-12 gap-6">
        {/* العمود الأيسر: النموذج + سجل الحالات */}
        <div className="lg:col-span-8 space-y-6">
          <PurchaseRequestForm
            initialData={detail}
            readOnly
            onSubmit={async () => {}}
            onCancel={() => navigate('/procurement/purchase-requests')}
            itemOptions={items ?? []}
            unitOptions={units ?? []}
            departmentOptions={departments ?? []}
            costCenterOptions={costCenters ?? []}
          />

          <StatusLogPanel documentType="PurchaseRequest" documentId={numericId} />
        </div>

        {/* العمود الأيمن: المرفقات + الملخص التقديري */}
        <div className="lg:col-span-4 space-y-6">
          <AttachmentsPanel documentType="PurchaseRequest" documentId={numericId} showGate={canSubmit || canApprove} />

          <Card>
            <h2 className="text-label-md mb-4 text-[var(--color-on-surface)]">الملخص التقديري</h2>
            <div className="space-y-2 text-body-sm">
              <div className="flex justify-between">
                <span className="text-[var(--color-on-surface-variant)]">عدد البنود</span>
                <span className="tabular-nums">{detail.lines?.length ?? 0}</span>
              </div>
              <div className="flex justify-between border-t border-[var(--color-outline-variant)] pt-2 text-label-md">
                <span>الإجمالي التقديري</span>
                <MoneyDisplay value={estimatedTotal} />
              </div>
            </div>
          </Card>
        </div>
      </div>

      {/* نافذة الرفض */}
      <Dialog
        open={dialogState === 'reject'}
        onClose={() => { setDialogState(null); setRejectReason(''); }}
        title="رفض طلب الشراء"
        footer={
          <>
            <Button variant="ghost" onClick={() => { setDialogState(null); setRejectReason(''); }}>تراجع</Button>
            <Button variant="destructive" onClick={handleReject} disabled={rejectMutation.isPending || !rejectReason.trim()} loading={rejectMutation.isPending}>
              تأكيد الرفض
            </Button>
          </>
        }
      >
        <Textarea
          label="سبب الرفض"
          required
          value={rejectReason}
          onChange={(e) => setRejectReason(e.target.value)}
          rows={3}
          placeholder="اذكر سبب الرفض..."
        />
      </Dialog>

      {/* نافذة الإلغاء */}
      <Dialog
        open={dialogState === 'cancel'}
        onClose={() => { setDialogState(null); setCancelReason(''); }}
        title="إلغاء طلب الشراء"
        footer={
          <>
            <Button variant="ghost" onClick={() => { setDialogState(null); setCancelReason(''); }}>تراجع</Button>
            <Button variant="destructive" onClick={handleCancel} disabled={cancelMutation.isPending || !cancelReason.trim()} loading={cancelMutation.isPending}>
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
    </Page>
  );
}
