import { useState } from 'react';
import { useNavigate, useParams } from 'react-router-dom';
import { Page, Button, Card, Badge, StatusBadge, Dialog, Input, Textarea, EmptyState } from '@/components/ui';
import { Pencil, Send, ClipboardCheck, CheckCircle, XCircle, Award, Gavel, FileText } from 'lucide-react';
import { useQuotationDetail, useSubmitQuotation, useStartEvaluation, useCompleteEvaluation, useSelectQuotation, useAwardQuotation, useRejectQuotation } from '../hooks/useQuotations';
import { usePartiesList } from '@/features/parties/hooks/useParties';
import { PartyType } from '@/features/parties/shared/types';
import { useUnitsList } from '@/features/inventory/units/hooks/useUnits';
import { useItemsList } from '@/features/inventory/items/hooks/useItems';
import { getQuotationStatusBadge } from '../shared/status';
import { QuotationForm } from '../components/QuotationForm';
import { getQueryErrorMessage } from '@/shared/api/query-error';

export default function QuotationDetailPage() {
  const { id } = useParams<{ id: string }>();
  const numericId = Number(id);
  const navigate = useNavigate();
  const { data: detail, isLoading: detailLoading, error, refetch } = useQuotationDetail(numericId);

  const submitMutation = useSubmitQuotation();
  const startEvalMutation = useStartEvaluation();
  const completeEvalMutation = useCompleteEvaluation();
  const selectMutation = useSelectQuotation();
  const awardMutation = useAwardQuotation();
  const rejectMutation = useRejectQuotation();

  const { data: suppliersData } = usePartiesList({ partyType: PartyType.Supplier });
  const { data: unitsData } = useUnitsList();
  const { data: itemsData } = useItemsList();

  const [evalDialogOpen, setEvalDialogOpen] = useState(false);
  const [technicalScore, setTechnicalScore] = useState('');
  const [financialScore, setFinancialScore] = useState('');

  const [selectDialogOpen, setSelectDialogOpen] = useState(false);
  const [selectionReason, setSelectionReason] = useState('');

  const [rejectDialogOpen, setRejectDialogOpen] = useState(false);
  const [rejectionReason, setRejectionReason] = useState('');

  const isLoading = detailLoading;

  const supplierOptions = (suppliersData ?? []).map((party) => ({
    value: String(party.id),
    label: party.name,
  }));

  const currencyOptions = [
    { value: 'YER', label: 'ريال يمني (YER)' },
    { value: 'USD', label: 'دولار أمريكي (USD)' },
    { value: 'SAR', label: 'ريال سعودي (SAR)' },
  ];

  const itemOptions = (itemsData?.items ?? []).map((item) => ({
    value: String(item.id),
    label: item.name,
  }));

  const unitOptions = (unitsData ?? []).map((unit) => ({
    value: String(unit.id),
    label: unit.name,
  }));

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
      <Page title="" onBack={() => navigate('/procurement/quotations')}>
        <EmptyState message="عرض السعر غير موجود" />
      </Page>
    );
  }

  const statusBadge = getQuotationStatusBadge(detail.status);
  const supplierLabel =
    suppliersData?.find((party) => String(party.id) === String(detail.supplierPartyId))?.name ??
    `#${detail.supplierPartyId}`;
  const hasEvaluationInfo =
    detail.selectionReason || detail.rejectionReason || detail.technicalScore != null;

  return (
    <Page
      title={`عرض سعر ${detail.quotationNumber}`}
      description={
        <span className="flex flex-wrap items-center gap-3">
          <StatusBadge variant={statusBadge.variant}>{statusBadge.label}</StatusBadge>
          <Badge variant="outline">{supplierLabel}</Badge>
          <Badge variant="outline">{new Date(detail.quotationDate).toLocaleDateString('ar-YE')}</Badge>
        </span>
      }
      maxWidth="full"
      onBack={() => navigate('/procurement/quotations')}
      actions={
        <div className="flex gap-2">
          {detail.status === 'Draft' && (
            <>
              <Button
                variant="outline"
                icon={<Pencil size={14} />}
                onClick={() => navigate(`/procurement/quotations/${numericId}/edit`)}
              >
                تعديل
              </Button>
              <Button
                variant="primary"
                icon={<Send size={14} />}
                onClick={() => submitMutation.mutate(numericId)}
                loading={submitMutation.isPending}
              >
                تقديم
              </Button>
            </>
          )}
          {detail.status === 'Submitted' && (
            <Button
              variant="primary"
              icon={<ClipboardCheck size={14} />}
              onClick={() => startEvalMutation.mutate(numericId)}
              loading={startEvalMutation.isPending}
            >
              بدء التقييم
            </Button>
          )}
          {detail.status === 'UnderEvaluation' && (
            <>
              <Button variant="primary" icon={<CheckCircle size={14} />} onClick={() => setEvalDialogOpen(true)}>
                إكمال التقييم
              </Button>
              <Button variant="destructive" icon={<XCircle size={14} />} onClick={() => setRejectDialogOpen(true)}>
                رفض
              </Button>
            </>
          )}
          {detail.status === 'Evaluated' && (
            <Button variant="primary" icon={<Award size={14} />} onClick={() => setSelectDialogOpen(true)}>
              اختيار
            </Button>
          )}
          {detail.status === 'Selected' && (
            <Button
              variant="primary"
              icon={<Gavel size={14} />}
              onClick={() => awardMutation.mutate(numericId)}
              loading={awardMutation.isPending}
            >
              ترسية
            </Button>
          )}
          {detail.status === 'Awarded' && (
            <Button
              variant="outline"
              icon={<FileText size={14} />}
              onClick={() => navigate(`/procurement/purchase-orders/create?quotationId=${numericId}`)}
            >
              إنشاء أمر شراء
            </Button>
          )}
        </div>
      }
    >
      <div className="grid grid-cols-1 lg:grid-cols-12 gap-6">
        <div className="lg:col-span-8 space-y-6">
          <QuotationForm
            initialData={detail}
            readOnly
            supplierOptions={supplierOptions}
            currencyOptions={currencyOptions}
            itemOptions={itemOptions}
            unitOptions={unitOptions}
          />
        </div>

        {hasEvaluationInfo && (
          <div className="lg:col-span-4 space-y-6">
            <Card>
              <h2 className="text-label-md mb-4 text-[var(--color-on-surface)]">معلومات التقييم</h2>
              <div className="space-y-2 text-sm">
                {detail.technicalScore != null && (
                  <div className="flex justify-between">
                    <span className="text-[var(--color-on-surface-variant)]">الدرجة التقنية</span>
                    <span className="tabular-nums">{detail.technicalScore}</span>
                  </div>
                )}
                {detail.financialScore != null && (
                  <div className="flex justify-between">
                    <span className="text-[var(--color-on-surface-variant)]">الدرجة المالية</span>
                    <span className="tabular-nums">{detail.financialScore}</span>
                  </div>
                )}
                {detail.selectionReason && (
                  <div className="flex justify-between gap-4">
                    <span className="text-[var(--color-on-surface-variant)]">سبب الاختيار</span>
                    <span className="text-end">{detail.selectionReason}</span>
                  </div>
                )}
                {detail.rejectionReason && (
                  <div className="flex justify-between gap-4">
                    <span className="text-[var(--color-on-surface-variant)]">سبب الرفض</span>
                    <span className="text-end text-[var(--color-error)]">{detail.rejectionReason}</span>
                  </div>
                )}
              </div>
            </Card>
          </div>
        )}
      </div>

      {/* Dialogs */}
      <Dialog
        open={evalDialogOpen}
        onClose={() => setEvalDialogOpen(false)}
        title="إكمال التقييم"
        footer={
          <>
            <Button variant="ghost" onClick={() => setEvalDialogOpen(false)}>
              تراجع
            </Button>
            <Button
              variant="primary"
              onClick={() => {
                completeEvalMutation.mutate(
                  {
                    id: numericId,
                    technicalScore: Number(technicalScore),
                    financialScore: Number(financialScore),
                  },
                  { onSuccess: () => setEvalDialogOpen(false) }
                );
              }}
              disabled={completeEvalMutation.isPending || !technicalScore || !financialScore}
              loading={completeEvalMutation.isPending}
            >
              تأكيد
            </Button>
          </>
        }
      >
        <div className="space-y-4">
          <Input
            label="الدرجة التقنية"
            required
            type="number"
            step="0.01"
            value={technicalScore}
            onChange={(e) => setTechnicalScore(e.target.value)}
          />
          <Input
            label="الدرجة المالية"
            required
            type="number"
            step="0.01"
            value={financialScore}
            onChange={(e) => setFinancialScore(e.target.value)}
          />
        </div>
      </Dialog>

      <Dialog
        open={selectDialogOpen}
        onClose={() => setSelectDialogOpen(false)}
        title="اختيار العرض"
        footer={
          <>
            <Button variant="ghost" onClick={() => setSelectDialogOpen(false)}>
              تراجع
            </Button>
            <Button
              variant="primary"
              onClick={() => {
                selectMutation.mutate(
                  { id: numericId, selectionReason },
                  { onSuccess: () => setSelectDialogOpen(false) }
                );
              }}
              disabled={selectMutation.isPending || !selectionReason.trim()}
              loading={selectMutation.isPending}
            >
              تأكيد
            </Button>
          </>
        }
      >
        <div className="space-y-4">
          <Textarea
            label="سبب الاختيار"
            required
            rows={3}
            value={selectionReason}
            onChange={(e) => setSelectionReason(e.target.value)}
          />
        </div>
      </Dialog>

      <Dialog
        open={rejectDialogOpen}
        onClose={() => setRejectDialogOpen(false)}
        title="رفض العرض"
        footer={
          <>
            <Button variant="ghost" onClick={() => setRejectDialogOpen(false)}>
              تراجع
            </Button>
            <Button
              variant="destructive"
              onClick={() => {
                rejectMutation.mutate(
                  { id: numericId, rejectionReason },
                  { onSuccess: () => setRejectDialogOpen(false) }
                );
              }}
              disabled={rejectMutation.isPending || !rejectionReason.trim()}
              loading={rejectMutation.isPending}
            >
              رفض
            </Button>
          </>
        }
      >
        <div className="space-y-4">
          <Textarea
            label="سبب الرفض"
            required
            rows={3}
            value={rejectionReason}
            onChange={(e) => setRejectionReason(e.target.value)}
          />
        </div>
      </Dialog>
    </Page>
  );
}
