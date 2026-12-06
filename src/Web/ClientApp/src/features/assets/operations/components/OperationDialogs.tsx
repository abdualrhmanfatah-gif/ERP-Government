import { useState } from 'react';
import { Dialog } from '@/components/ui/Dialog';
import { Button } from '@/components/ui/Button';
import { Textarea } from '@/components/ui/Textarea';
import { DatePicker } from '@/components/ui/DatePicker';

interface BaseDialogProps {
  open: boolean;
  onClose: () => void;
  loading?: boolean;
  error?: string;
}

interface ApproveDialogProps extends BaseDialogProps {
  onConfirm: (comments: string) => void;
}

export function ApproveDialog({ open, ...rest }: ApproveDialogProps) {
  // Mounting the body only while open resets its local state between opens.
  return open ? <ApproveDialogBody {...rest} /> : null;
}

function ApproveDialogBody({
  onClose,
  onConfirm,
  loading,
  error,
}: Omit<ApproveDialogProps, 'open'>) {
  const [comments, setComments] = useState('');

  return (
    <Dialog
      open
      onClose={onClose}
      title="اعتماد العملية"
      footer={
        <>
          <Button variant="ghost" onClick={onClose} disabled={loading}>
            تراجع
          </Button>
          <Button variant="primary" onClick={() => onConfirm(comments.trim())} loading={loading}>
            اعتماد
          </Button>
        </>
      }
    >
      <div className="flex flex-col gap-4">
        <p className="text-body-sm text-[var(--color-on-surface-variant)]">
          سيتم اعتماد العملية وتمكين تنفيذها. يمكنك إضافة ملاحظات للمراجعة.
        </p>
        <Textarea
          label="ملاحظات الاعتماد"
          value={comments}
          onChange={(event) => setComments(event.target.value)}
          disabled={loading}
        />
        {error ? (
          <p role="alert" className="text-body-sm text-[var(--color-error)]">
            {error}
          </p>
        ) : null}
      </div>
    </Dialog>
  );
}

interface ReasonDialogProps extends BaseDialogProps {
  title: string;
  description: string;
  confirmLabel: string;
  destructive?: boolean;
  label?: string;
  onConfirm: (reason: string) => void;
}

export function ReasonDialog({ open, ...rest }: ReasonDialogProps) {
  return open ? <ReasonDialogBody {...rest} /> : null;
}

function ReasonDialogBody({
  onClose,
  onConfirm,
  loading,
  error,
  title,
  description,
  confirmLabel,
  destructive,
  label = 'السبب',
}: Omit<ReasonDialogProps, 'open'>) {
  const [reason, setReason] = useState('');
  const [touched, setTouched] = useState(false);

  const reasonError = touched && !reason.trim() ? 'السبب مطلوب' : undefined;

  const handleConfirm = () => {
    setTouched(true);
    if (!reason.trim()) return;
    onConfirm(reason.trim());
  };

  return (
    <Dialog
      open
      onClose={onClose}
      title={title}
      footer={
        <>
          <Button variant="ghost" onClick={onClose} disabled={loading}>
            تراجع
          </Button>
          <Button
            variant={destructive ? 'destructive' : 'primary'}
            onClick={handleConfirm}
            loading={loading}
          >
            {confirmLabel}
          </Button>
        </>
      }
    >
      <div className="flex flex-col gap-4">
        <p className="text-body-sm text-[var(--color-on-surface-variant)]">{description}</p>
        <Textarea
          label={label}
          value={reason}
          onChange={(event) => {
            setReason(event.target.value);
            setTouched(true);
          }}
          error={reasonError}
          disabled={loading}
          required
        />
        {error ? (
          <p role="alert" className="text-body-sm text-[var(--color-error)]">
            {error}
          </p>
        ) : null}
      </div>
    </Dialog>
  );
}

interface ReverseDialogProps extends BaseDialogProps {
  onConfirm: (effectiveDate: string, reason: string) => void;
}

export function ReverseDialog({ open, ...rest }: ReverseDialogProps) {
  return open ? <ReverseDialogBody {...rest} /> : null;
}

function ReverseDialogBody({
  onClose,
  onConfirm,
  loading,
  error,
}: Omit<ReverseDialogProps, 'open'>) {
  const [reason, setReason] = useState('');
  const [effectiveDate, setEffectiveDate] = useState('');
  const [touched, setTouched] = useState(false);

  const reasonError = touched && !reason.trim() ? 'السبب مطلوب' : undefined;
  const dateError = touched && !effectiveDate ? 'تاريخ السريان مطلوب' : undefined;

  const handleConfirm = () => {
    setTouched(true);
    if (!reason.trim() || !effectiveDate) return;
    onConfirm(effectiveDate, reason.trim());
  };

  return (
    <Dialog
      open
      onClose={onClose}
      title="عكس العملية"
      footer={
        <>
          <Button variant="ghost" onClick={onClose} disabled={loading}>
            تراجع
          </Button>
          <Button variant="destructive" onClick={handleConfirm} loading={loading}>
            عكس العملية
          </Button>
        </>
      }
    >
      <div className="flex flex-col gap-4">
        <p className="text-body-sm text-[var(--color-on-surface-variant)]">
          ينشئ العكس عملية مرتبطة جديدة ولا يحذف الأصل. لا يمكن عكس العملية مرتين.
        </p>
        <DatePicker
          label="تاريخ السريان"
          value={effectiveDate}
          onChange={(value) => {
            setEffectiveDate(value);
            setTouched(true);
          }}
          error={dateError}
          required
          disabled={loading}
        />
        <Textarea
          label="سبب العكس"
          value={reason}
          onChange={(event) => {
            setReason(event.target.value);
            setTouched(true);
          }}
          error={reasonError}
          disabled={loading}
          required
        />
        {error ? (
          <p role="alert" className="text-body-sm text-[var(--color-error)]">
            {error}
          </p>
        ) : null}
      </div>
    </Dialog>
  );
}
