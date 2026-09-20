interface DetailFieldProps {
  label: string;
  value: string | number | null | undefined;
  className?: string;
}

export function DetailField({ label, value, className }: DetailFieldProps) {
  const text = value === null || value === undefined || value === '' ? '—' : String(value);
  return (
    <div className={['flex flex-col gap-1', className ?? ''].filter(Boolean).join(' ')}>
      <span className="text-label-md text-[var(--color-on-surface)]">{label}</span>
      <div
        title={text}
        className="flex h-[var(--density-compact-control-height)] items-center rounded-lg border-2 border-[var(--color-container-border)] bg-[var(--color-surface-container-low)] px-3 text-sm text-[var(--color-on-surface)]"
      >
        <span className="truncate">{text}</span>
      </div>
    </div>
  );
}
