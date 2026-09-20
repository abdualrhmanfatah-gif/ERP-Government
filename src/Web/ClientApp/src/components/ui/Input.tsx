import { useId, type InputHTMLAttributes } from 'react';
import { cn } from '@/lib/utils';

interface InputProps extends Omit<InputHTMLAttributes<HTMLInputElement>, 'size'> {
  label?: string;
  error?: string;
  size?: 'default' | 'compact';
}

const inputSizeClasses = {
  default: 'h-[var(--density-comfortable-control-height)] py-2.5',
  compact: 'h-[var(--density-compact-control-height)] py-1.5',
} as const;

export function Input({ label, error, size = 'default', className, id, required, ...rest }: InputProps) {
  const autoId = useId();
  const inputId = id ?? autoId;
  const errorId = `${inputId}-error`;

  return (
    <div className="flex flex-col gap-1">
      {label && (
        <label
          htmlFor={inputId}
          className="text-label-md text-[var(--color-on-surface)]"
        >
          {label}
          {required && (
            <span aria-hidden="true" className="text-[var(--color-error)] ms-1">*</span>
          )}
        </label>
      )}
      <input
        id={inputId}
        aria-invalid={!!error || undefined}
        aria-describedby={error ? errorId : undefined}
        required={required}
        className={cn(
          'w-full rounded-lg border-2 border-[var(--color-input-border)] bg-[var(--color-surface-container-lowest)] px-3 text-sm text-[var(--color-on-surface)] placeholder:text-[var(--color-outline)] transition-colors duration-150 focus:outline-2 focus:outline-[var(--color-focus-ring)] focus:outline-offset-2 focus:ring-0 focus:shadow-[0_0_0_4px_var(--color-focus-halo)] disabled:bg-[var(--color-disabled-bg)] disabled:text-[var(--color-disabled-fg)] disabled:cursor-not-allowed',
          inputSizeClasses[size],
          error && 'border-[var(--color-error)] focus:outline-[var(--color-error)] focus:shadow-[0_0_0_4px_var(--color-error-container)]',
          className
        )}
        {...rest}
      />
      {error && (
        <p id={errorId} role="alert" className="text-body-sm text-[var(--color-error)]">
          {error}
        </p>
      )}
    </div>
  );
}
