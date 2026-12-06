import { useState } from 'react';
import { Ban, Check, RotateCcw, Send, Undo2 } from 'lucide-react';
import { Button } from '@/components/ui/Button';
import { Dialog } from '@/components/ui/Dialog';
import { Select } from '@/components/ui/Select';
import { usePermission } from '@/shared/hooks/usePermission';
import { getQueryErrorMessage } from '@/shared/api/query-error';
import type { OperationType } from '../../shared/status';
import { configFor } from '../shared/config';
import { useOperationActions } from '../hooks/useTypeOperations';
import { useAssetGroupsList } from '../../asset-groups/hooks/useAssetGroups';
import { ApproveDialog, ReasonDialog, ReverseDialog } from './OperationDialogs';

interface LifecycleActionsProps {
  type: OperationType;
  assetOperationId: number;
  status: string;
  rowVersion: string;
  processingState?: string;
  reviewedAt?: string;
  onChanged?: () => void;
  disabledReason?: string;
}

type OpenDialog = 'approve' | 'return' | 'cancel' | 'reverse' | 'execute' | null;

/**
 * Permission + lifecycle gated action bar shared by every type detail page.
 * The server re-checks both; this only decides what to show and why it is disabled.
 */
export function LifecycleActions({
  type,
  assetOperationId,
  status,
  rowVersion,
  processingState,
  reviewedAt,
  onChanged,
  disabledReason,
}: LifecycleActionsProps) {
  const config = configFor(type);
  const { submit, approve, returnForCorrection, cancel, reverse, execute } =
    useOperationActions(type);
  const [dialog, setDialog] = useState<OpenDialog>(null);
  const [actionError, setActionError] = useState<string | undefined>();
  const [assetGroupId, setAssetGroupId] = useState('');

  const submitPermission = usePermission(config.submitPermission);
  const approvePermission = usePermission(config.approvePermission);
  const returnPermission = usePermission(config.returnPermission);
  const cancelPermission = usePermission(config.cancelPermission);
  const executePermission = usePermission(config.executePermission);
  const reversePermission = usePermission(config.reversePermission);

  const { data: assetGroups } = useAssetGroupsList(
    config.executeNeedsAssetGroup ? { isActive: true } : undefined,
  );

  const isCount = config.executeIsComplete;
  const countNeedsReview = isCount && status === 'Approved' && !reviewedAt;
  const executionStarted = !!processingState && processingState !== 'Idle';

  const errorFor = (error: unknown) => (error ? getQueryErrorMessage(error) : undefined);
  const close = () => {
    setDialog(null);
    setActionError(undefined);
  };
  const succeed = () => {
    close();
    onChanged?.();
  };

  const showSubmit = status === 'Draft' && submitPermission.hasPermission;
  const showApprove = status === 'Submitted' && approvePermission.hasPermission;
  const showReturn = status === 'Submitted' && returnPermission.hasPermission;
  const showCancel =
    (status === 'Draft' || status === 'Submitted'
      || (status === 'Approved' && !executionStarted)) && cancelPermission.hasPermission;
  const showExecute = status === 'Approved' && executePermission.hasPermission;
  const showReverse = status === 'Completed' && reversePermission.hasPermission;

  if (!showSubmit && !showApprove && !showReturn && !showCancel && !showExecute && !showReverse) {
    return disabledReason ? (
      <p className="text-body-sm text-[var(--color-on-surface-variant)]">{disabledReason}</p>
    ) : null;
  }

  return (
    <div className="flex flex-wrap items-center gap-2">
      {showSubmit ? (
        <Button
          variant="primary"
          size="sm"
          icon={<Send size={16} />}
          loading={submit.isPending}
          onClick={() => {
            setActionError(undefined);
            submit.mutate(
              { assetOperationId, rowVersion },
              { onSuccess: succeed, onError: (error) => setActionError(errorFor(error)) },
            );
          }}
        >
          تقديم
        </Button>
      ) : null}

      {showApprove ? (
        <Button
          variant="primary"
          size="sm"
          icon={<Check size={16} />}
          onClick={() => { setActionError(undefined); setDialog('approve'); }}
        >
          اعتماد
        </Button>
      ) : null}

      {showReturn ? (
        <Button
          variant="outline"
          size="sm"
          icon={<Undo2 size={16} />}
          onClick={() => { setActionError(undefined); setDialog('return'); }}
        >
          إرجاع للتصحيح
        </Button>
      ) : null}

      {showExecute ? (
        <Button
          variant="primary"
          size="sm"
          icon={<Check size={16} />}
          disabled={countNeedsReview}
          title={countNeedsReview ? 'يجب مراجعة الجرد قبل الإكمال' : undefined}
          onClick={() => { setActionError(undefined); setDialog('execute'); }}
        >
          {isCount ? 'إكمال الجرد' : 'تنفيذ'}
        </Button>
      ) : null}

      {showReverse ? (
        <Button
          variant="destructive"
          size="sm"
          icon={<RotateCcw size={16} />}
          onClick={() => { setActionError(undefined); setDialog('reverse'); }}
        >
          عكس
        </Button>
      ) : null}

      {showCancel ? (
        <Button
          variant="ghost"
          size="sm"
          icon={<Ban size={16} />}
          onClick={() => { setActionError(undefined); setDialog('cancel'); }}
        >
          إلغاء
        </Button>
      ) : null}

      {countNeedsReview ? (
        <span className="text-body-sm text-[var(--color-on-surface-variant)]">
          يجب مراجعة الجرد قبل الإكمال
        </span>
      ) : null}

      {actionError && !dialog ? (
        <p role="alert" className="text-body-sm text-[var(--color-error)]">{actionError}</p>
      ) : null}

      <ApproveDialog
        open={dialog === 'approve'}
        onClose={close}
        loading={approve.isPending}
        error={approve.error ? errorFor(approve.error) : actionError}
        onConfirm={(comments) => {
          setActionError(undefined);
          approve.mutate(
            { assetOperationId, rowVersion, comments: comments || undefined },
            { onSuccess: succeed, onError: (error) => setActionError(errorFor(error)) },
          );
        }}
      />

      <ReasonDialog
        open={dialog === 'return'}
        title="إرجاع للتصحيح"
        description="سيُعاد المستند إلى المُعد مع سبب إلزامي مسجل في السجل."
        confirmLabel="إرجاع"
        label="سبب الإرجاع"
        onClose={close}
        loading={returnForCorrection.isPending}
        error={returnForCorrection.error ? errorFor(returnForCorrection.error) : actionError}
        onConfirm={(reason) => {
          setActionError(undefined);
          returnForCorrection.mutate(
            { assetOperationId, rowVersion, reason },
            { onSuccess: succeed, onError: (error) => setActionError(errorFor(error)) },
          );
        }}
      />

      <ReasonDialog
        open={dialog === 'cancel'}
        title="إلغاء العملية"
        description="سيتم إلغاء العملية. لا يمكن التراجع عن الإلغاء."
        confirmLabel="إلغاء العملية"
        destructive
        label="سبب الإلغاء"
        onClose={close}
        loading={cancel.isPending}
        error={cancel.error ? errorFor(cancel.error) : actionError}
        onConfirm={(reason) => {
          setActionError(undefined);
          cancel.mutate(
            { assetOperationId, rowVersion, reason },
            { onSuccess: succeed, onError: (error) => setActionError(errorFor(error)) },
          );
        }}
      />

      <ReverseDialog
        open={dialog === 'reverse'}
        onClose={close}
        loading={reverse.isPending}
        error={reverse.error ? errorFor(reverse.error) : actionError}
        onConfirm={(effectiveDate, reason) => {
          setActionError(undefined);
          reverse.mutate(
            { assetOperationId, rowVersion, effectiveDate, reason },
            { onSuccess: succeed, onError: (error) => setActionError(errorFor(error)) },
          );
        }}
      />

      <Dialog
        open={dialog === 'execute'}
        onClose={close}
        title={isCount ? 'إكمال الجرد' : 'تنفيذ العملية'}
        footer={
          <>
            <Button variant="ghost" onClick={close} disabled={execute.isPending}>
              تراجع
            </Button>
            <Button
              variant="primary"
              loading={execute.isPending}
              disabled={!!config.executeNeedsAssetGroup && !assetGroupId}
              onClick={() => {
                setActionError(undefined);
                execute.mutate(
                  {
                    assetOperationId,
                    rowVersion,
                    assetGroupId: assetGroupId ? Number(assetGroupId) : undefined,
                  },
                  { onSuccess: succeed, onError: (error) => setActionError(errorFor(error)) },
                );
              }}
            >
              تأكيد
            </Button>
          </>
        }
      >
        <div className="flex flex-col gap-4">
          <p className="text-body-sm text-[var(--color-on-surface-variant)]">
            {isCount
              ? 'سيتم إكمال الجرد بعد المراجعة ويصبح غير قابل للتعديل.'
              : 'سيتم تنفيذ العملية المعتمدة وترحيل آثارها المالية.'}
          </p>
          {config.executeNeedsAssetGroup ? (
            <Select
              label="مجموعة الأصول"
              value={assetGroupId}
              onChange={(event) => setAssetGroupId(event.target.value)}
              options={[
                { value: '', label: 'اختر مجموعة الأصول' },
                ...(assetGroups ?? []).map((group) => ({
                  value: String(group.id),
                  label: `${group.code} — ${group.name}`,
                })),
              ]}
              required
            />
          ) : null}
          {execute.error || actionError ? (
            <p role="alert" className="text-body-sm text-[var(--color-error)]">
              {execute.error ? errorFor(execute.error) : actionError}
            </p>
          ) : null}
        </div>
      </Dialog>
    </div>
  );
}
