import { Badge } from '@/components/ui/Badge';
import { Button } from '@/components/ui/Button';
import { Card, CardContent, CardHeader, CardTitle } from '@/components/ui/Card';
import { EmptyState } from '@/components/ui/EmptyState';
import { usePermission } from '@/shared/hooks/usePermission';
import { getQueryErrorMessage } from '@/shared/api/query-error';
import { formatDateTime, formatDate } from '@/shared/utils/formatters';
import {
  getProcessingEffectLabel,
  getProcessingStageLabel,
} from '../../shared/status';
import { approvalActionLabels, labelFor, journalLinkPurposeLabels } from '../shared/enums';
import type {
  AssetOperationProcessingStatus,
} from '../shared/types';
import { useOperationHistory, useOperationJournalLinks, useReDriveProcessing } from '../hooks/useOperations';
import { ProcessingStateBadge } from './OperationStatusBadges';

interface PanelProps {
  assetOperationId: number;
}

export function HistoryPanel({ assetOperationId }: PanelProps) {
  const { data, isLoading, error, refetch } = useOperationHistory(assetOperationId);

  if (isLoading) return <p className="text-body-sm text-[var(--color-on-surface-variant)]">جارٍ تحميل السجل…</p>;
  if (error) {
    return (
      <div className="flex flex-col gap-2">
        <p role="alert" className="text-body-sm text-[var(--color-error)]">{getQueryErrorMessage(error)}</p>
        <Button variant="outline" size="sm" onClick={() => refetch()}>إعادة المحاولة</Button>
      </div>
    );
  }
  if (!data || data.length === 0) return <EmptyState message="لا يوجد سجل لهذه العملية" />;

  return (
    <ol className="flex flex-col gap-3">
      {data.map((item) => (
        <li key={item.id}>
          <Card variant="outlined" padding="sm">
            <div className="flex flex-wrap items-center justify-between gap-2">
              <div className="flex flex-wrap items-center gap-2">
                <Badge variant="secondary">خطوة {item.approvalStep}</Badge>
                <span className="text-label-md text-[var(--color-on-surface)]">
                  {labelFor(approvalActionLabels, item.action)}
                </span>
                {item.decision ? (
                  <span className="text-body-sm text-[var(--color-on-surface-variant)]">
                    {labelFor(approvalActionLabels, item.decision)}
                  </span>
                ) : null}
              </div>
              <span className="text-body-sm text-[var(--color-on-surface-variant)]">
                {formatDateTime(item.decisionAt ?? '')}
              </span>
            </div>
            <div className="mt-1 flex flex-wrap gap-x-4 gap-y-1 text-body-sm text-[var(--color-on-surface-variant)]">
              {item.approverName ? <span>المستخدم: {item.approverName}</span> : null}
              {item.requiredRole ? <span>الدور: {item.requiredRole}</span> : null}
              {item.reason ? <span>السبب: {item.reason}</span> : null}
            </div>
          </Card>
        </li>
      ))}
    </ol>
  );
}

export function JournalLinksPanel({ assetOperationId }: PanelProps) {
  const { data, isLoading, error, refetch } = useOperationJournalLinks(assetOperationId);

  if (isLoading) return <p className="text-body-sm text-[var(--color-on-surface-variant)]">جارٍ تحميل القيود…</p>;
  if (error) {
    return (
      <div className="flex flex-col gap-2">
        <p role="alert" className="text-body-sm text-[var(--color-error)]">{getQueryErrorMessage(error)}</p>
        <Button variant="outline" size="sm" onClick={() => refetch()}>إعادة المحاولة</Button>
      </div>
    );
  }

  const links = data?.links ?? [];
  if (links.length === 0) return <EmptyState message="لا توجد قيود مرتبطة بهذه العملية" />;

  return (
    <div className="flex flex-col gap-3">
      {data?.isLinkedToSharedEntry ? (
        <p className="text-body-sm text-[var(--color-on-surface-variant)]">
          القيد مشترك مع عمليات أخرى؛ التخصيصات موضحة أدناه.
        </p>
      ) : null}
      <div className="overflow-x-auto">
        <table className="w-full text-body-sm">
          <thead>
            <tr className="border-b border-[var(--color-container-border)] text-start">
              <th className="p-2 text-start">رقم القيد</th>
              <th className="p-2 text-start">نوع القيد</th>
              <th className="p-2 text-start">الغرض</th>
              <th className="p-2 text-start">الأصل</th>
              <th className="p-2 text-start">الدور</th>
              <th className="p-2 text-start">المبلغ المخصص</th>
            </tr>
          </thead>
          <tbody>
            {links.map((link) => (
              <tr key={link.id} className="border-b border-[var(--color-container-border)]">
                <td className="p-2 tabular-nums">{link.entryNumber ?? link.journalEntryId}</td>
                <td className="p-2">{link.journalEntryType}</td>
                <td className="p-2">{labelFor(journalLinkPurposeLabels, link.linkPurpose)}</td>
                <td className="p-2">{link.assetCode ?? '—'}</td>
                <td className="p-2">{link.allocationRole ?? '—'}</td>
                <td className="p-2 tabular-nums">{link.allocatedBaseAmount ?? '—'}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </div>
  );
}

interface ProcessingPanelProps {
  assetOperationId: number;
  processing?: AssetOperationProcessingStatus;
  onChanged?: () => void;
}

export function ProcessingPanel({ assetOperationId, processing, onChanged }: ProcessingPanelProps) {
  const reDrive = useReDriveProcessing();
  const { hasPermission } = usePermission('AssetOperations.ReDriveProcessing');
  const stages = processing?.stages ?? [];

  if (stages.length === 0) {
    return <EmptyState message="لا يوجد ترحيل مطلوب لهذه العملية" />;
  }

  return (
    <div className="flex flex-col gap-3">
      <div className="flex items-center gap-2">
        <span className="text-label-md text-[var(--color-on-surface)]">حالة الترحيل</span>
        <ProcessingStateBadge status={processing?.state} />
      </div>
      {stages.map((stage) => {
        const failed = stage.state === 'NeedsIntervention';
        return (
          <Card key={`${stage.stage}-${stage.effect}`} variant={failed ? 'outlined' : 'default'} padding="sm">
            <CardHeader className="p-0">
              <CardTitle className="text-label-lg">
                {getProcessingStageLabel(stage.stage)} — {getProcessingEffectLabel(stage.effect)}
              </CardTitle>
            </CardHeader>
            <CardContent className="p-0 pt-2">
              <div className="flex flex-wrap items-center gap-x-4 gap-y-1 text-body-sm text-[var(--color-on-surface-variant)]">
                <ProcessingStateBadge status={stage.state} />
                <span>آخر محاولة: {formatDateTime(stage.lastAttemptAt ?? '')}</span>
                {stage.retryCount > 0 ? <span>المحاولات: {stage.retryCount}</span> : null}
              </div>
              {failed ? (
                <div className="mt-2 flex flex-col gap-1 text-body-sm">
                  {stage.errorCode ? <span>الرمز: <span dir="ltr">{stage.errorCode}</span></span> : null}
                  {stage.message ? <span>الرسالة: {stage.message}</span> : null}
                  {stage.traceId ? (
                    <span>
                      معرّف التتبع: <span dir="ltr" className="font-mono">{stage.traceId}</span>
                    </span>
                  ) : null}
                  {hasPermission ? (
                    <div className="mt-2">
                      <Button
                        variant="outline"
                        size="sm"
                        loading={reDrive.isPending}
                        onClick={() =>
                          reDrive.mutate(
                            { assetOperationId, stage: stage.stage, effect: stage.effect },
                            { onSuccess: () => onChanged?.() },
                          )
                        }
                      >
                        إعادة المحاولة
                      </Button>
                    </div>
                  ) : null}
                </div>
              ) : null}
              {reDrive.error ? (
                <p role="alert" className="mt-2 text-body-sm text-[var(--color-error)]">
                  {getQueryErrorMessage(reDrive.error)}
                </p>
              ) : null}
            </CardContent>
          </Card>
        );
      })}
    </div>
  );
}

interface FailedProcessingBannerProps {
  processing?: AssetOperationProcessingStatus;
  onClick?: () => void;
}

/** Separate banner so a failed posting is never mistaken for a cancelled document. */
export function FailedProcessingBanner({ processing, onClick }: FailedProcessingBannerProps) {
  if (processing?.state !== 'NeedsIntervention') return null;
  const failed = processing.stages.find((stage) => stage.state === 'NeedsIntervention');
  return (
    <button
      type="button"
      onClick={onClick}
      className="w-full rounded-xl border border-[var(--color-error)] bg-[var(--color-error-container)] p-3 text-start"
    >
      <span className="text-label-md text-[var(--color-on-error-container)]">
        فشل الترحيل — يحتاج تدخلاً
      </span>
      {failed ? (
        <span className="mt-1 block text-body-sm text-[var(--color-on-error-container)]">
          {getProcessingStageLabel(failed.stage)} — {getProcessingEffectLabel(failed.effect)}
          {failed.message ? `: ${failed.message}` : ''}
        </span>
      ) : null}
    </button>
  );
}

interface AssetHistoryPanelProps {
  entries: {
    assetOperationId: number;
    operationNumber: string;
    operationType: string;
    operationDate: string;
    status: string;
    isReversal: boolean;
    reversalOfOperationId?: number;
    reason?: string;
  }[];
  loading?: boolean;
  error?: string;
  onRetry?: () => void;
}

export function AssetHistoryTable({ entries, loading, error, onRetry }: AssetHistoryPanelProps) {
  if (loading) return <p className="text-body-sm text-[var(--color-on-surface-variant)]">جارٍ تحميل سجل الحركات…</p>;
  if (error) {
    return (
      <div className="flex flex-col gap-2">
        <p role="alert" className="text-body-sm text-[var(--color-error)]">{error}</p>
        {onRetry ? <Button variant="outline" size="sm" onClick={onRetry}>إعادة المحاولة</Button> : null}
      </div>
    );
  }
  if (entries.length === 0) return <EmptyState message="لا توجد حركات مسجلة لهذا الأصل" />;

  return (
    <div className="overflow-x-auto">
      <table className="w-full text-body-sm">
        <thead>
          <tr className="border-b border-[var(--color-container-border)]">
            <th className="p-2 text-start">رقم العملية</th>
            <th className="p-2 text-start">نوع العملية</th>
            <th className="p-2 text-start">التاريخ</th>
            <th className="p-2 text-start">الحالة</th>
            <th className="p-2 text-start">عكس</th>
            <th className="p-2 text-start">ملاحظات</th>
          </tr>
        </thead>
        <tbody>
          {entries.map((entry) => (
            <tr key={entry.assetOperationId} className="border-b border-[var(--color-container-border)]">
              <td className="p-2 tabular-nums">{entry.operationNumber}</td>
              <td className="p-2">{entry.operationType}</td>
              <td className="p-2">{formatDate(entry.operationDate)}</td>
              <td className="p-2">{entry.status}</td>
              <td className="p-2">{entry.isReversal ? 'نعم' : 'لا'}</td>
              <td className="p-2">
                {entry.reason ?? (entry.reversalOfOperationId ? `عكس العملية ${entry.reversalOfOperationId}` : '—')}
              </td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}
