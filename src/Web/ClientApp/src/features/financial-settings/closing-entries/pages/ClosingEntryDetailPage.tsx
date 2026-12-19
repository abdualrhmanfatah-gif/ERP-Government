import { useState } from 'react';
import { useNavigate, useParams } from 'react-router-dom';
import { usePermission } from '@/shared/hooks/usePermission';
import { Page, Button, Card, ConfirmDialog, Textarea } from '@/components/ui';
import { ArrowRight } from 'lucide-react';
import { notify } from '@/features/notifications/notify';
import { useClosingEntryDetail, useApproveClosingEntry, useReverseClosingEntry, usePostClosingEntry } from '../../hooks/useClosingEntries';
import { FiscalYearStatusBadge } from '@/components/FinancialSettingsFiscalYearStatusBadge';
import { formatCurrency } from '@/shared/utils/formatters';
import type { ClosingProposalDto } from '../../shared/types';

const closingProposalResultLabels: Record<string, string> = {
  Surplus: 'فائض',
  Loss: 'خسارة',
  Balanced: 'متوازن',
};

function ClosingProposalCard({ proposal }: { proposal: ClosingProposalDto }) {
  const zeroingLines = proposal.lines.filter((l) => !l.isResult);
  const resultLines = proposal.lines.filter((l) => l.isResult);

  return (
    <Card className="bg-[var(--color-surface-container-lowest)]">
      <div className="flex flex-wrap items-center justify-between gap-4 mb-4">
        <h3 className="text-body-lg font-medium text-[var(--color-on-surface)]">مقترح الإقفال المحسوب</h3>
        <div className="flex gap-6">
          <div>
            <div className="text-xs text-[var(--color-on-surface-variant)] mb-1">إجمالي الإيرادات</div>
            <div className="text-sm font-medium">{formatCurrency(proposal.totalRevenue)}</div>
          </div>
          <div>
            <div className="text-xs text-[var(--color-on-surface-variant)] mb-1">إجمالي المصروفات</div>
            <div className="text-sm font-medium">{formatCurrency(proposal.totalExpense)}</div>
          </div>
          <div>
            <div className="text-xs text-[var(--color-on-surface-variant)] mb-1">نتيجة النشاط</div>
            <div className="text-sm font-medium">
              {closingProposalResultLabels[proposal.resultType] ?? proposal.resultType}
              {proposal.netResult !== 0 && ` (${formatCurrency(Math.abs(proposal.netResult))})`}
            </div>
          </div>
        </div>
      </div>
      <div className="overflow-x-auto">
        <table className="w-full text-sm">
          <thead>
            <tr className="border-b border-[var(--color-border-container)] text-[var(--color-on-surface-variant)]">
              <th className="py-2 text-start font-normal">الحساب</th>
              <th className="py-2 text-start font-normal">الكود</th>
              <th className="py-2 text-end font-normal">مدين</th>
              <th className="py-2 text-end font-normal">دائن</th>
            </tr>
          </thead>
          <tbody>
            {zeroingLines.map((line) => (
              <tr key={`z-${line.accountId}`} className="border-b border-[var(--color-border-container)]">
                <td className="py-2">{line.accountName}</td>
                <td className="py-2 font-mono text-xs">{line.accountCode}</td>
                <td className="py-2 text-end">{line.debit !== 0 ? formatCurrency(line.debit) : '—'}</td>
                <td className="py-2 text-end">{line.credit !== 0 ? formatCurrency(line.credit) : '—'}</td>
              </tr>
            ))}
            {resultLines.map((line) => (
              <tr key={`r-${line.accountId}-${line.debit}-${line.credit}`} className="border-b border-[var(--color-border-container)] bg-[var(--color-surface-container)]">
                <td className="py-2">{line.accountName} <span className="text-xs text-[var(--color-on-surface-variant)]">(نتيجة النشاط)</span></td>
                <td className="py-2 font-mono text-xs">{line.accountCode}</td>
                <td className="py-2 text-end">{line.debit !== 0 ? formatCurrency(line.debit) : '—'}</td>
                <td className="py-2 text-end">{line.credit !== 0 ? formatCurrency(line.credit) : '—'}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </Card>
  );
}

export default function ClosingEntryDetailPage() {
  const navigate = useNavigate();
  const { id } = useParams<{ id: string }>();
  const entryId = Number(id);

  const canApprove = usePermission('ClosingEntries.Approve' as never);
  const canPost = usePermission('ClosingEntries.Post' as never);
  const canReverse = usePermission('ClosingEntries.Reverse' as never);

  const { data: entry, isLoading } = useClosingEntryDetail(entryId);
  const approveMutation = useApproveClosingEntry();
  const postMutation = usePostClosingEntry();
  const reverseMutation = useReverseClosingEntry();

  const [confirmAction, setConfirmAction] = useState<'approve' | 'post' | 'reverse' | null>(null);
  const [reverseReason, setReverseReason] = useState('');

  function handleApprove() {
    approveMutation.mutate(entryId, {
      onSuccess: () => { notify({ type: 'success', title: 'تم اعتماد قيد الإغلاق' }); setConfirmAction(null); },
      onError: () => notify({ type: 'error', title: 'حدث خطأ أثناء الاعتماد' }),
    });
  }

  function handlePost() {
    postMutation.mutate(entryId, {
      onSuccess: () => { notify({ type: 'success', title: 'تم ترحيل قيد الإغلاق وإنشاء قيد اليومية' }); setConfirmAction(null); },
      onError: () => notify({ type: 'error', title: 'حدث خطأ أثناء الترحيل' }),
    });
  }

  function handleReverse() {
    if (!reverseReason.trim() || !entry) {
      notify({ type: 'error', title: 'أدخل سبب التراجع' });
      return;
    }
    reverseMutation.mutate(
      { id: entryId, rowVersion: entry.rowVersion, reason: reverseReason },
      {
        onSuccess: () => { notify({ type: 'success', title: 'تم إنشاء قيد التراجع' }); setConfirmAction(null); setReverseReason(''); },
        onError: () => notify({ type: 'error', title: 'حدث خطأ أثناء التراجع' }),
      },
    );
  }

  return (
    <Page
      title={entry?.closingEntryNumber ?? ''}
      description={entry ? `قيد إغلاق — ${entry.fiscalYearName}` : undefined}
      loading={isLoading}
      error={!entry ? 'قيد الإغلاق غير موجود' : undefined}
      onRetry={() => navigate('/financial-settings/closing-entries')}
      actions={
        entry && (
          <>
            <Button variant="ghost" size="icon" onClick={() => navigate('/financial-settings/closing-entries')} className="cursor-pointer">
              <ArrowRight size={18} />
            </Button>
            <FiscalYearStatusBadge status={entry.status} />
            {entry.status === 'Draft' && canApprove && (
              <Button onClick={() => setConfirmAction('approve')} className="cursor-pointer">
                اعتماد
              </Button>
            )}
            {entry.status === 'Approved' && canPost && (
              <Button onClick={() => setConfirmAction('post')} className="cursor-pointer">
                ترحيل
              </Button>
            )}
            {entry.status === 'Posted' && canReverse && !entry.isReversal && (
              <Button variant="destructive" onClick={() => setConfirmAction('reverse')} className="cursor-pointer">
                تراجع
              </Button>
            )}
          </>
        )
      }
    >
      {entry && (
        <>
          {/* Info Card */}
          <Card className="bg-[var(--color-surface-container-lowest)]">
            <div className="grid grid-cols-1 md:grid-cols-3 gap-6">
              <div>
                <div className="text-xs text-[var(--color-on-surface-variant)] mb-1">رقم القيد</div>
                <div className="text-sm font-mono font-medium text-[var(--color-on-surface)]">{entry.closingEntryNumber}</div>
              </div>
              <div>
                <div className="text-xs text-[var(--color-on-surface-variant)] mb-1">التاريخ</div>
                <div className="text-sm font-medium text-[var(--color-on-surface)]">
                  {new Intl.DateTimeFormat('ar-YE', { dateStyle: 'long' }).format(new Date(entry.closingDate))}
                </div>
              </div>
              <div>
                <div className="text-xs text-[var(--color-on-surface-variant)] mb-1">الحالة</div>
                <FiscalYearStatusBadge status={entry.status} />
              </div>
            </div>
            {entry.description && (
              <div className="mt-4 pt-4 border-t border-[var(--color-border-container)]">
                <div className="text-xs text-[var(--color-on-surface-variant)] mb-1">الوصف</div>
                <div className="text-sm text-[var(--color-on-surface)]">{entry.description}</div>
              </div>
            )}
            {entry.isReversal && entry.reversalOfNumber && (
              <div className="mt-4 pt-4 border-t border-[var(--color-border-container)]">
                <div className="text-xs text-[var(--color-on-surface-variant)] mb-1">逆转 من</div>
                <div className="text-sm text-[var(--color-on-surface)] font-mono">{entry.reversalOfNumber}</div>
              </div>
            )}
            {entry.journalEntryEntryNumber && (
              <div className="mt-4 pt-4 border-t border-[var(--color-border-container)]">
                <div className="text-xs text-[var(--color-on-surface-variant)] mb-1">قيد اليومية المرتبط</div>
                <div className="text-sm text-[var(--color-on-surface)] font-mono">{entry.journalEntryEntryNumber}</div>
              </div>
            )}
          </Card>

          {entry.proposal && <ClosingProposalCard proposal={entry.proposal} />}

          <ConfirmDialog
            open={confirmAction === 'approve'}
            onClose={() => setConfirmAction(null)}
            onConfirm={handleApprove}
            title="اعتماد قيد الإغلاق"
            message="هل تريد اعتماد قيد الإغلاق؟ بعد الاعتماد يمكن ترحيله لإنشاء قيد اليومية."
            loading={approveMutation.isPending}
          />

          <ConfirmDialog
            open={confirmAction === 'post'}
            onClose={() => setConfirmAction(null)}
            onConfirm={handlePost}
            title="ترحيل قيد الإغلاق"
            message="سيتم إنشاء قيد يومية مرحّل متوازن لتصفير الإيرادات والمصروفات على حساب فائض النشاط الجاري (2822) وإثبات نتيجة النشاط، ولا يمكن التراجع إلا بعكس الإقفال."
            loading={postMutation.isPending}
          />

          <ConfirmDialog
            open={confirmAction === 'reverse'}
            onClose={() => { setConfirmAction(null); setReverseReason(''); }}
            onConfirm={handleReverse}
            title="反转 قيد الإغلاق"
            message={
              <div className="space-y-2">
                <p>هل تريد إنشاء قيد تراجع لهذا القيد؟</p>
                <Textarea
                  value={reverseReason}
                  onChange={(e) => setReverseReason(e.target.value)}
                  placeholder="سبب التراجع..."
                  rows={3}
                />
              </div>
            }
            loading={reverseMutation.isPending}
          />
        </>
      )}
    </Page>
  );
}
