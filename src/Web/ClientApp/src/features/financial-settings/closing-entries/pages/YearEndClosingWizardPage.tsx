import { useState } from 'react';
import { Link, useSearchParams } from 'react-router-dom';
import { usePermission } from '@/shared/hooks/usePermission';
import { PERMISSIONS } from '@/shared/constants/permissions';
import { Page, Button, Card, ConfirmDialog } from '@/components/ui';
import { Check, Loader2 } from 'lucide-react';
import { notify } from '@/features/notifications/notify';
import {
  useClosingEntriesByFiscalYear,
  useClosingEntryDetail,
  useGenerateClosingEntry,
  useApproveClosingEntry,
  usePostClosingEntry,
} from '../../hooks/useClosingEntries';
import { useFiscalYearsList, useCreateNextYearOpeningEntry } from '../../hooks/useFiscalYears';
import { formatCurrency } from '@/shared/utils/formatters';

type StepState = 'done' | 'ready' | 'waiting';

const STEP_STATE_LABEL: Record<StepState, string> = {
  done: 'مكتمل',
  ready: 'جاهز',
  waiting: 'بانتظار',
};

function getYearStatusLabel(status: string): string {
  switch (status) {
    case 'Open':
      return 'مفتوحة';
    case 'SoftClosed':
      return 'مقفولة مؤقتاً';
    case 'HardClosed':
      return 'مقفولة نهائياً';
    default:
      return status || 'غير محددة';
  }
}

function StepStatusChip({ state }: { state: StepState }) {
  const styles: Record<StepState, string> = {
    done: 'bg-[var(--color-success)]/10 text-[var(--color-success)] border-[var(--color-success)]/20',
    ready: 'bg-[var(--color-warning)]/10 text-[var(--color-warning)] border-[var(--color-warning)]/20',
    waiting:
      'bg-[var(--color-surface-container)] text-[var(--color-on-surface-variant)] border-[var(--color-border-container)]',
  };

  return (
    <span
      className={`inline-flex items-center rounded-full border px-2.5 py-0.5 text-xs font-medium ${styles[state]}`}
    >
      {STEP_STATE_LABEL[state]}
    </span>
  );
}

function StepIndicator({
  state,
  index,
  isLast,
}: {
  state: StepState;
  index: number;
  isLast: boolean;
}) {
  const circleStyles: Record<StepState, string> = {
    done: 'bg-[var(--color-success)]/15 text-[var(--color-success)] border-[var(--color-success)]',
    ready: 'bg-[var(--color-warning)]/15 text-[var(--color-warning)] border-[var(--color-warning)]',
    waiting:
      'bg-[var(--color-surface-container-lowest)] text-[var(--color-on-surface-variant)] border-[var(--color-border-container)]',
  };

  const lineStyles: Record<StepState, string> = {
    done: 'bg-[var(--color-success)]/40',
    ready: 'bg-[var(--color-warning)]/30',
    waiting: 'bg-[var(--color-border-container)]',
  };

  return (
    <div className="flex flex-col items-center self-stretch" aria-hidden="true">
      <div
        className={`flex h-9 w-9 shrink-0 items-center justify-center rounded-full border-2 text-sm font-semibold ${circleStyles[state]}`}
      >
        {state === 'done' ? <Check size={16} strokeWidth={2.5} /> : index + 1}
      </div>
      {!isLast && <div className={`mt-2 w-0.5 flex-1 min-h-6 rounded-full ${lineStyles[state]}`} />}
    </div>
  );
}

function InlineLoading({ label }: { label: string }) {
  return (
    <div className="flex items-center gap-2 text-sm text-[var(--color-on-surface-variant)]" role="status" aria-live="polite">
      <Loader2 size={16} className="animate-spin" />
      <span>{label}</span>
    </div>
  );
}

function ClosingProposalSummary({
  proposal,
}: {
  proposal: NonNullable<ReturnType<typeof useClosingEntryDetail>['data']>['proposal'];
}) {
  if (!proposal) return null;

  const zeroing = proposal.lines.filter((l) => !l.isResult);
  const result = proposal.lines.filter((l) => l.isResult);
  const resultLabel = proposal.resultType === 'Surplus' ? 'فائض' : proposal.resultType === 'Loss' ? 'خسارة' : 'متوازن';

  const resultTone =
    proposal.resultType === 'Surplus'
      ? 'bg-[var(--color-success)]/10 text-[var(--color-success)] border-[var(--color-success)]/20'
      : proposal.resultType === 'Loss'
        ? 'bg-[var(--color-error)]/10 text-[var(--color-error)] border-[var(--color-error)]/20'
        : 'bg-[var(--color-surface-container)] text-[var(--color-on-surface-variant)] border-[var(--color-border-container)]';

  return (
    <div className="overflow-hidden rounded-lg border border-[var(--color-border-container)]">
      <div className="overflow-x-auto">
        <table className="w-full text-sm">
          <thead>
            <tr className="border-b border-[var(--color-border-container)] bg-[var(--color-surface-container)] text-[var(--color-on-surface-variant)]">
              <th className="py-3 px-4 text-start font-medium">الحساب</th>
              <th className="py-3 px-4 text-start font-medium">الكود</th>
              <th className="py-3 px-4 text-end font-medium">مدين</th>
              <th className="py-3 px-4 text-end font-medium">دائن</th>
            </tr>
          </thead>
          <tbody>
            {zeroing.map((line) => (
              <tr
                key={`z-${line.accountId}`}
                className="border-b border-[var(--color-border-container)] last:border-b-0"
              >
                <td className="py-2.5 px-4 text-[var(--color-on-surface)]">{line.accountName}</td>
                <td className="py-2.5 px-4 font-mono text-xs text-[var(--color-on-surface-variant)]" dir="ltr">
                  {line.accountCode}
                </td>
                <td className="py-2.5 px-4 text-end tabular-nums" dir="ltr">
                  {line.debit !== 0 ? formatCurrency(line.debit) : '—'}
                </td>
                <td className="py-2.5 px-4 text-end tabular-nums" dir="ltr">
                  {line.credit !== 0 ? formatCurrency(line.credit) : '—'}
                </td>
              </tr>
            ))}
            {result.map((line) => (
              <tr
                key={`r-${line.accountId}-${line.debit}-${line.credit}`}
                className="border-b border-[var(--color-border-container)] bg-[var(--color-surface-container)]/60 last:border-b-0"
              >
                <td className="py-2.5 px-4 text-[var(--color-on-surface)]">
                  <div className="flex flex-wrap items-center gap-2">
                    <span>{line.accountName}</span>
                    <span className="inline-flex items-center rounded-full border border-[var(--color-border-container)] bg-[var(--color-surface-container-lowest)] px-2 py-0.5 text-[11px] font-medium text-[var(--color-on-surface-variant)]">
                      نتيجة النشاط
                    </span>
                  </div>
                </td>
                <td className="py-2.5 px-4 font-mono text-xs text-[var(--color-on-surface-variant)]" dir="ltr">
                  {line.accountCode}
                </td>
                <td className="py-2.5 px-4 text-end tabular-nums" dir="ltr">
                  {line.debit !== 0 ? formatCurrency(line.debit) : '—'}
                </td>
                <td className="py-2.5 px-4 text-end tabular-nums" dir="ltr">
                  {line.credit !== 0 ? formatCurrency(line.credit) : '—'}
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>

      <div className="flex flex-wrap items-center gap-x-6 gap-y-2 border-t border-[var(--color-border-container)] bg-[var(--color-surface-container)] px-4 py-3 text-sm">
        <span className="text-[var(--color-on-surface-variant)]">
          الإيرادات:{' '}
          <strong className="font-semibold tabular-nums text-[var(--color-on-surface)]" dir="ltr">
            {formatCurrency(proposal.totalRevenue)}
          </strong>
        </span>
        <span className="text-[var(--color-on-surface-variant)]">
          المصروفات:{' '}
          <strong className="font-semibold tabular-nums text-[var(--color-on-surface)]" dir="ltr">
            {formatCurrency(proposal.totalExpense)}
          </strong>
        </span>
        <span className="inline-flex items-center gap-2 text-[var(--color-on-surface-variant)]">
          <span>نتيجة النشاط:</span>
          <span className={`inline-flex items-center rounded-full border px-2.5 py-0.5 text-xs font-semibold ${resultTone}`}>
            {resultLabel}
          </span>
          {proposal.netResult !== 0 && (
            <strong className="font-semibold tabular-nums text-[var(--color-on-surface)]" dir="ltr">
              {formatCurrency(Math.abs(proposal.netResult))}
            </strong>
          )}
        </span>
      </div>
    </div>
  );
}

export default function YearEndClosingWizardPage() {
  const canGenerate = usePermission(PERMISSIONS.ClosingEntries.Generate);
  const canApprove = usePermission(PERMISSIONS.ClosingEntries.Approve);
  const canPost = usePermission(PERMISSIONS.ClosingEntries.Post);
  const canOpenYear = usePermission(PERMISSIONS.FiscalYears.Open);

  const { data: years } = useFiscalYearsList();
  const [searchParams, setSearchParams] = useSearchParams();
  const [selectedYearId, setSelectedYearId] = useState<number | null>(() => {
    const fiscalYearId = Number(searchParams.get('fiscalYearId'));
    return fiscalYearId > 0 ? fiscalYearId : null;
  });

  const selectedYear = (years ?? []).find((y) => y.id === selectedYearId);
  const yearStatus = selectedYear?.status ?? '';

  const activeYearId = selectedYear?.id ?? 0;
  const { data: closingEntries, isLoading: isClosingEntriesLoading } = useClosingEntriesByFiscalYear(activeYearId);
  const activeClosing = (closingEntries ?? []).find((e) => e.isActive && !e.isReversal);
  const { data: closingDetail, isLoading: isClosingDetailLoading } = useClosingEntryDetail(activeClosing?.id ?? 0);

  const generateMutation = useGenerateClosingEntry();
  const approveMutation = useApproveClosingEntry();
  const postMutation = usePostClosingEntry();
  const openingMutation = useCreateNextYearOpeningEntry();

  const [confirmAction, setConfirmAction] = useState<'generate' | 'approve' | 'post' | 'opening' | null>(null);

  const nextYear = (years ?? []).find((y) => y.yearNumber === (selectedYear?.yearNumber ?? 0) + 1);
  const closingStatus = activeClosing?.status ?? closingDetail?.status ?? '';

  // حالات الخطوات مشتقة من البيانات الفعلية — التحديث يظهر الحالة الحقيقية دائماً
  const stepGenerate: StepState = activeClosing ? 'done' : yearStatus ? 'ready' : 'waiting';
  const stepApprove: StepState =
    closingStatus === 'Approved' || closingStatus === 'Posted' ? 'done' : closingStatus === 'Draft' ? 'ready' : 'waiting';
  const stepPost: StepState = closingStatus === 'Posted' ? 'done' : closingStatus === 'Approved' ? 'ready' : 'waiting';
  const stepOpening: StepState =
    nextYear?.closingJournalEntryId != null
      ? 'done'
      : yearStatus === 'HardClosed' && closingStatus === 'Posted'
        ? 'ready'
        : 'waiting';

  const busy =
    generateMutation.isPending || approveMutation.isPending || postMutation.isPending || openingMutation.isPending;

  function run(action: Exclude<typeof confirmAction, null>) {
    const successTitle: Record<string, string> = {
      generate: 'تم توليد سجل الإقفال (مسودة)',
      approve: 'تم اعتماد قيد الإغلاق',
      post: 'تم ترحيل الإقفال وإنشاء قيد اليومية',
      opening: 'تم إنشاء القيد الافتتاحي للسنة التالية',
    };
    const errorTitle: Record<string, string> = {
      generate: 'خطأ أثناء التوليد',
      approve: 'خطأ أثناء الاعتماد',
      post: 'خطأ أثناء الترحيل',
      opening: 'خطأ أثناء إنشاء الافتتاحية',
    };

    const mutate = () => {
      if (action === 'generate') return generateMutation.mutateAsync({ fiscalYearId: activeYearId, description: undefined });
      if (action === 'approve') return approveMutation.mutateAsync(activeClosing!.id);
      if (action === 'post') return postMutation.mutateAsync(activeClosing!.id);
      return openingMutation.mutateAsync(activeYearId);
    };

    mutate()
      .then(() => {
        notify({ type: 'success', title: successTitle[action] });
        setConfirmAction(null);
      })
      .catch(() => notify({ type: 'error', title: errorTitle[action] }));
  }

  const steps = [
    {
      key: 'year',
      title: 'اختيار السنة المالية',
      state: yearStatus ? 'done' : 'waiting',
      body: (
        <div className="max-w-sm">
          <label htmlFor="closing-year-select" className="sr-only">
            اختيار السنة المالية
          </label>
          <select
            id="closing-year-select"
            value={selectedYearId ?? ''}
            onChange={(e) => {
              const fiscalYearId = Number(e.target.value) || null;
              setSelectedYearId(fiscalYearId);
              setSearchParams(fiscalYearId ? { fiscalYearId: String(fiscalYearId) } : {});
            }}
            className="w-full rounded-md border border-[var(--color-border-container)] bg-[var(--color-surface-container-lowest)] px-3 py-2 text-sm text-[var(--color-on-surface)]"
            dir="ltr"
          >
            <option value="">— اختر السنة المالية —</option>
            {[...(years ?? [])].sort((a, b) => b.yearNumber - a.yearNumber).map((y) => (
              <option key={y.id} value={y.id}>
                {y.name} — {getYearStatusLabel(y.status)}
                {y.isClosed ? ' (مقفولة)' : ''}
              </option>
            ))}
          </select>
        </div>
      ),
    },
    {
      key: 'generate',
      title: 'توليد سجل الإقفال وقفل الفترات',
      state: stepGenerate,
      body: !selectedYear ? (
        <span className="text-sm text-[var(--color-on-surface-variant)]">اختر السنة المالية أولاً للمتابعة.</span>
      ) : isClosingEntriesLoading ? (
        <InlineLoading label="جارٍ تحميل سجلات الإقفال..." />
      ) : activeClosing ? (
        <div className="flex flex-wrap items-center gap-2 text-sm text-[var(--color-on-surface-variant)]">
          <span>رقم سجل الإقفال:</span>
          <strong className="rounded-md bg-[var(--color-surface-container)] px-2 py-0.5 font-mono text-[var(--color-on-surface)]">
            {activeClosing.closingEntryNumber}
          </strong>
        </div>
      ) : canGenerate && (yearStatus === 'Open' || yearStatus === 'SoftClosed') ? (
        <Button onClick={() => setConfirmAction('generate')} disabled={busy}>
          توليد سجل الإقفال
        </Button>
      ) : (
        <span className="text-sm text-[var(--color-on-surface-variant)]">
          لا تتوفر صلاحية التوليد أو أن حالة السنة لا تسمح بالإقفال.
        </span>
      ),
    },
    {
      key: 'review',
      title: 'مراجعة مقترح الإقفال',
      state: closingDetail?.proposal ? 'done' : 'waiting',
      body: !selectedYear ? (
        <span className="text-sm text-[var(--color-on-surface-variant)]">اختر السنة المالية أولاً.</span>
      ) : isClosingEntriesLoading ? (
        <InlineLoading label="جارٍ تحميل سجلات الإقفال..." />
      ) : !activeClosing ? (
        <span className="text-sm text-[var(--color-on-surface-variant)]">يظهر مقترح الإقفال بعد توليد سجل الإقفال.</span>
      ) : isClosingDetailLoading ? (
        <InlineLoading label="جارٍ تحميل مقترح الإقفال..." />
      ) : closingDetail?.proposal ? (
        <ClosingProposalSummary proposal={closingDetail.proposal} />
      ) : (
        <span className="text-sm text-[var(--color-on-surface-variant)]">
          لا يوجد مقترح عرض حالياً (يتوفر للمسودة والمعتمد فقط).
        </span>
      ),
    },
    {
      key: 'approve',
      title: 'اعتماد سجل الإقفال',
      state: stepApprove,
      body:
        closingStatus === 'Draft' && canApprove ? (
          <Button onClick={() => setConfirmAction('approve')} disabled={busy}>
            اعتماد قيد الإغلاق
          </Button>
        ) : closingStatus === 'Draft' ? (
          <span className="text-sm text-[var(--color-on-surface-variant)]">لا تتوفر صلاحية اعتماد قيد الإغلاق.</span>
        ) : closingStatus === 'Approved' || closingStatus === 'Posted' ? (
          <span className="text-sm text-[var(--color-on-surface-variant)]">تم اعتماد سجل الإقفال.</span>
        ) : (
          <span className="text-sm text-[var(--color-on-surface-variant)]">بانتظار توليد سجل الإقفال.</span>
        ),
    },
    {
      key: 'post',
      title: 'ترحيل قيد الإقفال وإغلاق السنة نهائياً',
      state: stepPost,
      body:
        closingStatus === 'Approved' && canPost ? (
          <Button onClick={() => setConfirmAction('post')} disabled={busy}>
            ترحيل وإغلاق نهائي
          </Button>
        ) : closingDetail?.journalEntryEntryNumber ? (
          <div className="flex flex-wrap items-center gap-2 text-sm text-[var(--color-on-surface-variant)]">
            <span>تم الإغلاق النهائي. قيد اليومية:</span>
            <strong className="rounded-md bg-[var(--color-surface-container)] px-2 py-0.5 font-mono text-[var(--color-on-surface)]">
              {closingDetail.journalEntryEntryNumber}
            </strong>
          </div>
        ) : closingStatus === 'Approved' ? (
          <span className="text-sm text-[var(--color-on-surface-variant)]">لا تتوفر صلاحية ترحيل قيد الإقفال.</span>
        ) : (
          <span className="text-sm text-[var(--color-on-surface-variant)]">بانتظار اعتماد سجل الإقفال.</span>
        ),
    },
    {
      key: 'opening',
      title: 'إنشاء القيد الافتتاحي للسنة التالية',
      state: stepOpening,
      body:
        yearStatus !== 'HardClosed' || closingStatus !== 'Posted' ? (
          <span className="text-sm text-[var(--color-on-surface-variant)]">
            يتاح هذا الإجراء بعد الترحيل وإغلاق السنة نهائياً.
          </span>
        ) : !nextYear ? (
          <span className="text-sm text-[var(--color-on-surface-variant)]">
            السنة التالية غير موجودة. أنشئها من{' '}
            <Link to="/financial-settings/fiscal-years" className="underline text-[var(--color-primary)]">
              شاشة السنوات المالية
            </Link>{' '}
            ثم عُد إلى هذه الصفحة.
          </span>
        ) : nextYear.closingJournalEntryId != null ? (
          <div className="flex flex-wrap items-center gap-2 text-sm text-[var(--color-on-surface-variant)]">
            <span>تم إنشاء القيد الافتتاحي. رقم قيد اليومية:</span>
            <strong className="rounded-md bg-[var(--color-surface-container)] px-2 py-0.5 font-mono text-[var(--color-on-surface)]">
              {nextYear.closingJournalEntryId}
            </strong>
          </div>
        ) : canOpenYear ? (
          <Button onClick={() => setConfirmAction('opening')} disabled={busy}>
            إنشاء القيد الافتتاحي للسنة {nextYear.name}
          </Button>
        ) : (
          <span className="text-sm text-[var(--color-on-surface-variant)]">لا تتوفر صلاحية إنشاء القيد الافتتاحي.</span>
        ),
    },
  ];

  const completedSteps = steps.filter((step) => step.state === 'done').length;
  const progressPercent = Math.round((completedSteps / steps.length) * 100);

  return (
    <Page
      title="معالج الإقفال السنوي"
      description="دورة الإقفال كاملة من مكان واحد: توليد، مراجعة، اعتماد، ترحيل، ثم افتتاحية السنة التالية"
    >
      <div className="mx-auto w-full max-w-4xl space-y-4">
        <div className="sticky top-0 z-10">
          <Card className="border border-[var(--color-border-container)] bg-[var(--color-surface-container-lowest)]/95 shadow-sm backdrop-blur">
            <div className="space-y-4">
              <div className="flex flex-col gap-3 sm:flex-row sm:items-start sm:justify-between">
                <div className="min-w-0">
                  <p className="text-xs font-medium text-[var(--color-on-surface-variant)]">السنة المالية المختارة</p>
                  <div className="mt-1 flex flex-wrap items-center gap-2">
                    <h2 className="text-base font-semibold text-[var(--color-on-surface)]">
                      {selectedYear?.name ?? 'لم يتم اختيار سنة'}
                    </h2>
                    {selectedYear && (
                      <span className="inline-flex items-center rounded-full border border-[var(--color-border-container)] bg-[var(--color-surface-container)] px-2.5 py-0.5 text-xs font-medium text-[var(--color-on-surface-variant)]">
                        {getYearStatusLabel(yearStatus)}
                      </span>
                    )}
                  </div>
                </div>

                <div className="flex flex-wrap items-center gap-x-4 gap-y-2 text-sm">
                  <div className="text-[var(--color-on-surface-variant)]">
                    <span>رقم سجل الإقفال: </span>
                    <strong className="font-mono text-[var(--color-on-surface)]" dir="ltr">
                      {activeClosing?.closingEntryNumber ?? '—'}
                    </strong>
                  </div>
                  <div className="text-[var(--color-on-surface-variant)]">
                    <span>نسبة الإنجاز: </span>
                    <strong className="tabular-nums text-[var(--color-on-surface)]" dir="ltr">
                      {progressPercent}%
                    </strong>
                  </div>
                </div>
              </div>

              <div className="space-y-2">
                <div
                  className="h-2 w-full overflow-hidden rounded-full bg-[var(--color-surface-container)]"
                  role="progressbar"
                  aria-label="نسبة إنجاز الإقفال السنوي"
                  aria-valuenow={progressPercent}
                  aria-valuemin={0}
                  aria-valuemax={100}
                >
                  <div
                    className="h-full rounded-full bg-[var(--color-primary)] transition-all duration-300"
                    style={{ width: `${progressPercent}%` }}
                  />
                </div>
                <p className="text-xs text-[var(--color-on-surface-variant)]">
                  {completedSteps} من {steps.length} خطوات مكتملة
                </p>
              </div>
            </div>
          </Card>
        </div>

        <Card className="bg-[var(--color-surface-container-lowest)]">
          <ol className="m-0 list-none space-y-0 p-0" aria-label="خطوات الإقفال السنوي">
            {steps.map((step, index) => {
              const isLast = index === steps.length - 1;
              return (
                <li key={step.key} className="flex gap-4">
                  <StepIndicator state={step.state} index={index} isLast={isLast} />

                  <div className={`min-w-0 flex-1 ${isLast ? 'pb-0' : 'pb-6'}`}>
                    <div className="flex flex-col gap-2 sm:flex-row sm:items-start sm:justify-between">
                      <div className="min-w-0">
                        <div className="flex flex-wrap items-center gap-2">
                          <span className="text-xs font-medium tabular-nums text-[var(--color-on-surface-variant)]" dir="ltr">
                            {index + 1}/{steps.length}
                          </span>
                          <h3 className="text-sm font-semibold text-[var(--color-on-surface)]">{step.title}</h3>
                        </div>
                      </div>
                      <div className="shrink-0">
                        <StepStatusChip state={step.state} />
                      </div>
                    </div>

                    <div className="mt-3">{step.body}</div>
                  </div>
                </li>
              );
            })}
          </ol>
        </Card>
      </div>

      <ConfirmDialog
        open={confirmAction !== null}
        onClose={() => setConfirmAction(null)}
        onConfirm={() => run(confirmAction!)}
        title="تأكيد"
        message={
          {
            generate: 'سيتم إنشاء سجل إقفال (مسودة) وقفل جميع فترات السنة. هل تريد المتابعة؟',
            approve: 'سيتم اعتماد قيد الإغلاق. هل تريد المتابعة؟',
            post: 'سيتم إنشاء قيد يومية مرحّل متوازن، وربطه بالسنة المالية، ثم إغلاق السنة نهائياً. هل تريد المتابعة؟',
            opening: `سيتم إنشاء قيد افتتاحي للسنة ${nextYear?.name ?? ''} من أرصدة الحسابات الدائمة. هل تريد المتابعة؟`,
          }[confirmAction ?? 'generate']
        }
        loading={busy}
      />
    </Page>
  );
}
