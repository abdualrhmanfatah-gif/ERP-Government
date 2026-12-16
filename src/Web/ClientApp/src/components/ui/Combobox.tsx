import { useState, useRef, useEffect, useCallback, useId, useLayoutEffect, type CSSProperties, type KeyboardEvent } from 'react';
import { Search, Check, ChevronDown, X } from 'lucide-react';
import { cn } from '@/lib/utils';

export interface ComboboxOption {
  value: string;
  label: string;
  disabled?: boolean;
}

interface ComboboxProps {
  options: ComboboxOption[];
  value?: string;
  onChange?: (value: string) => void;
  placeholder?: string;
  searchPlaceholder?: string;
  label?: string;
  /** Accessible name for the trigger when the visual label is a table header. */
  ariaLabel?: string;
  error?: string;
  required?: boolean;
  disabled?: boolean;
  loading?: boolean;
  /** Fires on every search-text change so options can be fetched server-side. */
  onQueryChange?: (query: string) => void;
  emptyMessage?: string;
  size?: 'default' | 'compact';
  className?: string;
}

const triggerSizeClasses = {
  default: 'h-[var(--density-comfortable-control-height)] py-2',
  compact: 'h-[var(--density-compact-control-height)] py-1.5',
} as const;

export function Combobox({
  options,
  value,
  onChange,
  placeholder = 'اختر...',
  searchPlaceholder = 'بحث...',
  label,
  ariaLabel,
  error,
  required = false,
  disabled = false,
  loading = false,
  onQueryChange,
  emptyMessage = 'لا توجد نتائج',
  size = 'default',
  className,
}: ComboboxProps) {
  const [open, setOpen] = useState(false);
  const [query, setQuery] = useState('');
  const [activeIndex, setActiveIndex] = useState(-1);
  const [dropdownStyle, setDropdownStyle] = useState<CSSProperties>({});
  const buttonRef = useRef<HTMLButtonElement>(null);
  const inputRef = useRef<HTMLInputElement>(null);
  const listRef = useRef<HTMLUListElement>(null);
  const containerRef = useRef<HTMLDivElement>(null);

  const selectedOption = options.find((opt) => opt.value === value);

  const updateQuery = useCallback((next: string) => {
    setQuery(next);
    onQueryChange?.(next);
  }, [onQueryChange]);

  const filtered = options.filter((opt) =>
    opt.label.toLowerCase().includes(query.toLowerCase())
  );

  const updateDropdownPosition = useCallback(() => {
    const btn = buttonRef.current;
    if (!btn) return;
    const rect = btn.getBoundingClientRect();
    const estHeight = 280;
    const spaceBelow = window.innerHeight - rect.bottom;
    const spaceAbove = rect.top;
    const nextOpenUp = spaceBelow < estHeight && spaceAbove > spaceBelow;
    const viewportPadding = 8;
    const viewportMaxWidth = Math.min(448, window.innerWidth - viewportPadding * 2);
    const minWidth = Math.min(rect.width, viewportMaxWidth);
    let left = Math.min(rect.left, window.innerWidth - viewportPadding - minWidth);
    if (left < viewportPadding) left = viewportPadding;
    const maxWidth = Math.min(viewportMaxWidth, window.innerWidth - left - viewportPadding);

    setDropdownStyle({
      position: 'fixed',
      left,
      minWidth,
      width: 'max-content',
      maxWidth,
      ...(nextOpenUp
        ? { bottom: window.innerHeight - rect.top + 4 }
        : { top: rect.bottom + 4 }),
    });
  }, []);

  const openDropdown = useCallback(() => {
    updateDropdownPosition();
    setOpen(true);
    inputRef.current?.focus();
  }, [updateDropdownPosition]);

  const handleSelect = useCallback(
    (val: string) => {
      onChange?.(val === value ? '' : val);
      setOpen(false);
      updateQuery('');
      setActiveIndex(-1);
      inputRef.current?.focus();
    },
    [onChange, value, updateQuery]
  );

  const handleKeyDown = useCallback(
    (e: KeyboardEvent) => {
      if (disabled) return;

      switch (e.key) {
        case 'Enter':
          e.preventDefault();
          if (open && activeIndex >= 0 && filtered[activeIndex]) {
            handleSelect(filtered[activeIndex].value);
          } else if (!open) {
            openDropdown();
          }
          break;
        case 'ArrowDown':
          e.preventDefault();
          if (!open) {
            openDropdown();
          } else {
            setActiveIndex((prev) =>
              prev < filtered.length - 1 ? prev + 1 : 0
            );
          }
          break;
        case 'ArrowUp':
          e.preventDefault();
          if (open) {
            setActiveIndex((prev) =>
              prev > 0 ? prev - 1 : filtered.length - 1
            );
          }
          break;
        case 'Escape':
          setOpen(false);
          updateQuery('');
          setActiveIndex(-1);
          break;
        case 'Backspace':
          if (!query && value) {
            onChange?.('');
          }
          break;
      }
    },
    [disabled, open, activeIndex, filtered, handleSelect, query, value, onChange, updateQuery, openDropdown]
  );

  useEffect(() => {
    if (open && activeIndex >= 0 && listRef.current) {
      const item = listRef.current.children[activeIndex] as HTMLElement;
      item?.scrollIntoView({ block: 'nearest' });
    }
  }, [activeIndex, open]);

  useLayoutEffect(() => {
    if (!open) return;
    window.addEventListener('resize', updateDropdownPosition);
    window.addEventListener('scroll', updateDropdownPosition, true);
    return () => {
      window.removeEventListener('resize', updateDropdownPosition);
      window.removeEventListener('scroll', updateDropdownPosition, true);
    };
  }, [open, updateDropdownPosition]);

  useEffect(() => {
    function handleClickOutside(e: MouseEvent) {
      if (containerRef.current && !containerRef.current.contains(e.target as Node)) {
        setOpen(false);
        updateQuery('');
      }
    }
    document.addEventListener('mousedown', handleClickOutside);
    return () => document.removeEventListener('mousedown', handleClickOutside);
  }, [updateQuery]);

  const autoId = useId();
  const inputId = autoId;
  const errorId = `${inputId}-error`;

  return (
    <div className={cn('flex flex-col gap-1', className)} ref={containerRef}>
      {label && (
        <label htmlFor={inputId} className="text-label-md text-[var(--color-on-surface)]">
          {label}
          {required && <span aria-hidden="true" className="text-[var(--color-error)] ms-1">*</span>}
        </label>
      )}
      <div className="relative">
        <button
          type="button"
          ref={buttonRef}
          id={inputId}
          role="combobox"
          aria-label={ariaLabel}
          aria-expanded={open}
          aria-haspopup="listbox"
          aria-invalid={!!error || undefined}
          aria-describedby={error ? errorId : undefined}
          aria-required={required || undefined}
          disabled={disabled}
          onKeyDown={handleKeyDown}
          onClick={() => {
            if (!disabled) {
              if (open) {
                setOpen(false);
              } else {
                openDropdown();
              }
            }
          }}
          className={cn(
            'flex items-center justify-between w-full px-3 text-sm rounded-lg border-2 bg-[var(--color-surface-container-lowest)] text-[var(--color-on-surface)] cursor-pointer transition-colors duration-150',
            triggerSizeClasses[size],
            'focus:outline-2 focus:outline-[var(--color-focus-ring)] focus:outline-offset-2 focus:shadow-[0_0_0_4px_var(--color-focus-halo)]',
            'disabled:bg-[var(--color-disabled-bg)] disabled:text-[var(--color-disabled-fg)] disabled:cursor-not-allowed',
            error
              ? 'border-[var(--color-error)] focus:outline-[var(--color-error)] focus:shadow-[0_0_0_4px_var(--color-error-container)]'
              : 'border-[var(--color-input-border)]'
          )}
        >
          <span className={cn(!selectedOption && 'text-[var(--color-outline)]')}>
            {selectedOption ? selectedOption.label : placeholder}
          </span>
          <ChevronDown
            size={16}
            className={cn(
              'text-[var(--color-on-surface-variant)] transition-transform duration-150',
              open && 'rotate-180'
            )}
            aria-hidden="true"
          />
        </button>

        {open && (
          <div
            style={dropdownStyle}
            className="z-[300] bg-[var(--color-surface-container-lowest)] rounded-lg border border-[var(--color-container-border)] shadow-lg overflow-hidden"
          >
            {/* Search input */}
            <div className="flex items-center gap-2 px-3 py-2 border-b border-[var(--color-container-border)]">
              <Search size={16} className="text-[var(--color-on-surface-variant)] shrink-0" aria-hidden="true" />
              <input
                ref={inputRef}
                type="text"
                value={query}
                onChange={(e) => {
                  updateQuery(e.target.value);
                  setActiveIndex(-1);
                }}
                onKeyDown={handleKeyDown}
                placeholder={searchPlaceholder}
                className="flex-1 bg-transparent border-none outline-none text-sm text-[var(--color-on-surface)] placeholder:text-[var(--color-outline)]"
                aria-label={searchPlaceholder}
              />
              {query && (
                <button
                  type="button"
                  onClick={() => updateQuery('')}
                  className="text-[var(--color-on-surface-variant)] hover:text-[var(--color-on-surface)] p-2 min-w-9 min-h-9 border-none bg-transparent cursor-pointer rounded-lg hover:bg-[var(--color-surface-container-low)]"
                  aria-label="مسح البحث"
                >
                  <X size={16} />
                </button>
              )}
            </div>

            {/* Options list */}
            <ul
              ref={listRef}
              role="listbox"
              aria-label={label || ariaLabel || 'الخيارات'}
              className="max-h-60 overflow-auto p-1 m-0 list-none"
            >
              {loading ? (
                <li className="px-3 py-2 text-sm text-[var(--color-on-surface-variant)] text-center">
                  جاري التحميل...
                </li>
              ) : filtered.length === 0 ? (
                <li className="px-3 py-2 text-sm text-[var(--color-on-surface-variant)] text-center">
                  {emptyMessage}
                </li>
              ) : (
                filtered.map((opt, index) => (
                  <li
                    key={opt.value}
                    role="option"
                    aria-selected={opt.value === value}
                    aria-disabled={opt.disabled}
                    onClick={() => {
                      if (!opt.disabled) handleSelect(opt.value);
                    }}
                    onMouseEnter={() => setActiveIndex(index)}
                    className={cn(
                      'flex items-center justify-between gap-3 px-3 py-2 text-sm rounded-lg cursor-pointer transition-colors duration-100',
                      opt.disabled && 'opacity-50 cursor-not-allowed',
                      opt.value === value
                        ? 'bg-[var(--color-surface-container-low)] text-[var(--color-primary)] font-medium'
                        : activeIndex === index
                          ? 'bg-[var(--color-surface-container-low)]'
                          : 'text-[var(--color-on-surface)] hover:bg-[var(--color-surface-container-low)]'
                    )}
                  >
                    <span className="whitespace-nowrap">{opt.label}</span>
                    {opt.value === value && (
                      <Check size={16} className="text-[var(--color-primary)] shrink-0" aria-hidden="true" />
                    )}
                  </li>
                ))
              )}
            </ul>
          </div>
        )}
      </div>
      {error && (
        <p id={errorId} role="alert" className="text-body-sm text-[var(--color-error)]">
          {error}
        </p>
      )}
    </div>
  );
}
