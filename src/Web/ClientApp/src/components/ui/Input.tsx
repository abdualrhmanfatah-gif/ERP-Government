import { useId, type ChangeEvent, type InputHTMLAttributes } from 'react';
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

function normalizeNumberInput(value: string): string {
  return value
    .replace(/[٠-٩]/g, (digit) => String(digit.charCodeAt(0) - 0x0660))
    .replace(/[۰-۹]/g, (digit) => String(digit.charCodeAt(0) - 0x06f0))
    .replace(/٫/g, '.')
    .replace(/٬/g, '');
}

export function Input({ label, error, size = 'default', className, id, required, type, onChange, ...rest }: InputProps) {
  const autoId = useId();
  const inputId = id ?? autoId;
  const errorId = `${inputId}-error`;
  const isNumber = type === 'number';
  const step = rest.step;
  const hasDecimalStep = step === 'any' || (step != null && Number(step) % 1 !== 0);

  const handleChange = (event: ChangeEvent<HTMLInputElement>) => {
    if (isNumber) {
      event.currentTarget.value = normalizeNumberInput(event.currentTarget.value);
    }
    onChange?.(event);
  };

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
        type={isNumber ? 'text' : type}
        autoComplete={rest.autoComplete ?? (isNumber ? 'off' : undefined)}
        inputMode={rest.inputMode ?? (isNumber ? (hasDecimalStep ? 'decimal' : 'numeric') : undefined)}
        dir={rest.dir ?? (isNumber ? 'ltr' : undefined)}
        onChange={handleChange}
      />
      {error && (
        <p id={errorId} role="alert" className="text-body-sm text-[var(--color-error)]">
          {error}
        </p>
      )}
    </div>
  );
}
