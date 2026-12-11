import { useEffect, useId, useRef, type ReactNode } from 'react';
import { X } from 'lucide-react';
import { cn } from '@/lib/utils';

export type DialogSize = 'sm' | 'md' | 'lg' | 'xl' | 'full';

interface DialogProps {
  open: boolean;
  onClose: () => void;
  title: string;
  children: ReactNode;
  footer?: ReactNode;
  size?: DialogSize;
  className?: string;
}

const sizeClasses: Record<DialogSize, string> = {
  sm: 'max-w-sm',
  md: 'max-w-lg',
  lg: 'max-w-3xl',
  xl: 'max-w-5xl',
  full: 'max-w-[95vw]',
};

export function Dialog({ open, onClose, title, children, footer, size = 'md', className }: DialogProps) {
  const dialogRef = useRef<HTMLDialogElement>(null);
  const previouslyFocused = useRef<HTMLElement | null>(null);
  const titleId = useId();

  useEffect(() => {
    const el = dialogRef.current;
    if (!el) return;
    if (open && !el.open) {
      previouslyFocused.current = document.activeElement as HTMLElement | null;
      el.showModal();
    } else if (!open && el.open) {
      el.close();
    }
  }, [open]);

  useEffect(() => {
    const el = dialogRef.current;
    if (!el) return;
    const handleClose = () => {
      previouslyFocused.current?.focus();
      onClose();
    };
    el.addEventListener('close', handleClose);
    return () => el.removeEventListener('close', handleClose);
  }, [onClose]);

  // Conditionally rendered dialogs unmount instead of receiving open=false.
  useEffect(() => () => {
    if (dialogRef.current?.open) previouslyFocused.current?.focus();
  }, []);

  return (
    <dialog
      ref={dialogRef}
      aria-modal="true"
      aria-labelledby={titleId}
      className={cn(
        'm-auto p-0 w-full rounded-lg border-0 shadow-transient bg-[var(--color-surface-container-lowest)] text-[var(--color-on-surface)]',
        'flex flex-col max-h-[90vh]',
        sizeClasses[size],
        className
      )}
    >
      {/* Header (sticky) */}
      <div className="flex items-center justify-between px-6 py-4 border-b border-[var(--color-container-border)] shrink-0">
        <h2 id={titleId} className="text-base font-semibold leading-normal m-0">
          {title}
        </h2>
        <button
          type="button"
          aria-label="إغلاق"
          onClick={onClose}
          className="inline-flex items-center justify-center w-11 h-11 border-none rounded-lg bg-transparent text-[var(--color-on-surface-variant)] cursor-pointer p-0 hover:text-[var(--color-on-surface)] hover:bg-[var(--color-surface-container-low)] transition-colors duration-150"
        >
          <X size={18} />
        </button>
      </div>

      {/* Body (scrollable) */}
      <div className="px-6 py-6 overflow-y-auto flex-1 min-h-0">
        {children}
      </div>

      {/* Footer (sticky) */}
      {footer && (
        <div className="flex justify-end items-center gap-2 px-6 py-3 border-t border-[var(--color-container-border)] shrink-0">
          {footer}
        </div>
      )}
    </dialog>
  );
}
