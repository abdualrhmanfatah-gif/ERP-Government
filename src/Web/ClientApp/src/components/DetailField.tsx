import type { ReactNode } from 'react';

interface DetailFieldProps {
  label: string;
  value: ReactNode;
  className?: string;
}

export function DetailField({ label, value, className }: DetailFieldProps) {
  const empty = value === null || value === undefined || value === '';
  const title = typeof value === 'string' || typeof value === 'number' ? String(value) : undefined;
  return (
    <div className={['flex min-w-0 flex-col gap-1', className ?? ''].filter(Boolean).join(' ')}>
      <span className="text-label-md text-[var(--color-on-surface)]">{label}</span>
      <div
        title={title}
        className={`flex h-[var(--density-compact-control-height)] min-w-0 items-center rounded-lg border-2 border-[var(--color-container-border)] bg-[var(--color-surface-container-low)] px-3 text-sm ${empty ? 'text-[var(--color-on-surface-variant)]' : 'text-[var(--color-on-surface)]'}`}
      >
        <span className="truncate">{empty ? '—' : value}</span>
      </div>
    </div>
  );
}
