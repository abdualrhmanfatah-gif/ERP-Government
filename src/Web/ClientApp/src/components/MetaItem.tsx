import type { ReactNode } from 'react';

interface MetaItemProps {
  label: string;
  value?: ReactNode;
}

export function MetaItem({ label, value }: MetaItemProps) {
  const empty = value === null || value === undefined || value === '';
  return (
    <span className="inline-flex items-center gap-1.5 text-sm text-[var(--color-on-surface)]">
      <span className="text-[var(--color-on-surface-variant)]">{label}:</span>
      {empty ? (
        <span className="text-[var(--color-on-surface-variant)]">—</span>
      ) : (
        <strong className="text-sm font-bold">{value}</strong>
      )}
    </span>
  );
}
