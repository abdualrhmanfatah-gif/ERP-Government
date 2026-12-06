import { notify } from '@/components/ui/Toast';
import type { UseFormSetError, FieldValues, Path } from 'react-hook-form';
import { normalizeError } from './query-error';

export function handleApiError<T extends FieldValues>(
  err: unknown,
  setError: UseFormSetError<T>,
): void {
  const normalized = normalizeError(err);

  if (normalized.kind === 'cancelled') return;

  if (normalized.kind === 'network') {
    notify({
      type: 'error',
      title: 'خطأ في الاتصال',
      message: normalized.message,
    });
    return;
  }

  if (normalized.status && normalized.status >= 500) {
    notify({
      type: 'error',
      title: 'خطأ في الخادم',
      message: normalized.message || 'حدث خطأ في الخادم. يرجى المحاولة لاحقاً.',
    });
    return;
  }

  if (normalized.errors && Object.keys(normalized.errors).length > 0) {
    // الخادم يعيد إما مصفوفة رسائل مسطحة (Result errors) أو قاموس حقول (ModelState).
    if (Array.isArray(normalized.errors)) {
      const messages = normalized.errors.filter((m) => typeof m === 'string' && m.length > 0);
      if (messages.length > 0) {
        setError('root' as Path<T>, { message: messages.join('\n') });
        return;
      }
    } else {
      let mapped = false;
      for (const [field, value] of Object.entries(normalized.errors)) {
        const messages = typeof value === 'string' ? [value] : Array.isArray(value) ? value : [];
        if (messages.length === 0) continue;
        setError(field as Path<T>, { message: messages.join(', ') });
        mapped = true;
      }
      if (mapped) return;
    }
  }

  if (normalized.message) {
    setError('root' as Path<T>, { message: normalized.message });
    return;
  }

  setError('root' as Path<T>, { message: 'حدث خطأ أثناء الحفظ' });
}

export function handleLifecycleError(err: unknown): void {
  const normalized = normalizeError(err);

  if (normalized.kind === 'cancelled') return;

  if (normalized.kind === 'network') {
    notify({
      type: 'error',
      title: 'خطأ في الاتصال',
      message: normalized.message,
    });
    return;
  }

  if (normalized.status && normalized.status >= 500) {
    notify({
      type: 'error',
      title: 'خطأ في الخادم',
      message: normalized.message || 'حدث خطأ في الخادم. يرجى المحاولة لاحقاً.',
    });
    return;
  }

  const messages = normalized.errors
    ? (Array.isArray(normalized.errors)
        ? normalized.errors.filter((m) => typeof m === 'string')
        : Object.values(normalized.errors).flat()
      ).filter((m) => typeof m === 'string' && m.length > 0)
    : [normalized.message || 'حدث خطأ غير متوقع'];

  notify({
    type: 'error',
    title: 'فشل الإجراء',
    message: messages.join('\n'),
  });
}
