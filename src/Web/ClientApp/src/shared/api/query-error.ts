import { NormalizedError, ProblemDetails } from './types';

const GENERIC_INVALID_RESPONSE =
  'تعذر الحصول على بيانات صالحة من الخادم. يرجى التأكد من تشغيل الخدمة الخلفية.';

function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null;
}

function looksLikeProblemDetails(value: unknown): boolean {
  if (!isRecord(value)) return false;
  return (
    'title' in value ||
    'detail' in value ||
    'type' in value ||
    'errors' in value ||
    'code' in value ||
    'traceId' in value
  );
}

export function normalizeError(err: unknown): NormalizedError {
  if (err instanceof DOMException && err.name === 'AbortError') {
    return { kind: 'cancelled', message: '' };
  }

  if (err instanceof TypeError && err.message === 'Failed to fetch') {
    return {
      kind: 'network',
      message: 'تعذر الاتصال بالخادم. تحقق من اتصال الشبكة وأعد المحاولة.',
    };
  }

  if (isRecord(err) && 'status' in err && 'response' in err) {
    const ex = err as { status: number; response: string | object };
    return parseSwaggerException(ex.status, ex.response);
  }

  if (isRecord(err) && 'status' in err && 'problemDetails' in err) {
    const ex = err as { status: number; problemDetails: Partial<ProblemDetails> };
    return fromProblemDetails(ex.status, ex.problemDetails ?? {});
  }

  if (isRecord(err) && 'status' in err && 'body' in err) {
    const ex = err as { status: number; body: unknown };
    if (typeof ex.body === 'string' || isRecord(ex.body)) {
      return parseSwaggerException(ex.status, ex.body as string | object);
    }
    return { kind: 'http', status: ex.status, message: String(ex.body ?? 'خطأ غير معروف') };
  }

  // NSwag generated clients throw the typed Anonymous ProblemDetails DTO directly
  // for declared error statuses (400/401/403/429). It carries no `response` field.
  if (isRecord(err) && 'status' in err && looksLikeProblemDetails(err)) {
    const status = typeof err.status === 'number' ? err.status : undefined;
    return fromProblemDetails(status, err as Partial<ProblemDetails>);
  }

  if (err instanceof Error) {
    try {
      const parsed = JSON.parse(err.message) as Partial<ProblemDetails>;
      if (parsed && typeof parsed === 'object' && typeof parsed.status === 'number') {
        return fromProblemDetails(parsed.status, parsed as ProblemDetails);
      }
    } catch {
      // Not JSON — fall through
    }
    if (err.message.includes('<!DOCTYPE') || err.message.includes('Unexpected token') || err.message.includes('Invalid JSON')) {
      return { kind: 'invalid-response', message: GENERIC_INVALID_RESPONSE };
    }
    return {
      kind: 'invalid-response',
      message: err.message || 'خطأ غير معروف',
    };
  }

  return {
    kind: 'invalid-response',
    message: 'خطأ غير معروف',
  };
}

function parseSwaggerException(status: number, response: string | object): NormalizedError {
  if (typeof response === 'string') {
    const trimmed = response.trim();
    if (!trimmed || trimmed.startsWith('<')) {
      return { kind: 'invalid-response', status, message: GENERIC_INVALID_RESPONSE };
    }
    try {
      const body = JSON.parse(trimmed) as Partial<ProblemDetails>;
      return fromProblemDetails(status, body);
    } catch {
      return { kind: 'http', status, message: trimmed };
    }
  }
  if (isRecord(response)) {
    return fromProblemDetails(status, response as Partial<ProblemDetails>);
  }
  return { kind: 'http', status, message: 'خطأ غير معروف' };
}

function fromProblemDetails(status: number | undefined, body: Partial<ProblemDetails>): NormalizedError {
  // Server faults keep the safe generic title; never surface raw server detail,
  // except in development where the server already includes the exception message.
  const message = status !== undefined && status >= 500
    ? (import.meta.env.DEV && body.detail) || body.title || 'خطأ في الخادم. يرجى المحاولة لاحقاً.'
    : body.detail || body.title || 'خطأ غير معروف';

  return {
    kind: 'http',
    status,
    code: body.code,
    traceId: body.traceId,
    message,
    errors: body.errors,
  };
}

export function getQueryErrorMessage(error: unknown): string {
  const normalized = normalizeError(error);
  if (normalized.kind === 'cancelled') return '';
  if (normalized.kind === 'network') return normalized.message;
  if (normalized.errors) {
    const messages = (
      Array.isArray(normalized.errors) ? normalized.errors : Object.values(normalized.errors)
    ).flat();
    const first = messages.find((m) => typeof m === 'string' && m.length > 0);
    if (first) return first;
  }
  if (normalized.status === 403) return 'ليس لديك صلاحية للوصول إلى هذا المورد';
  if (normalized.status === 401) return 'يجب تسجيل الدخول أولاً';
  if (normalized.status === 404) return 'المورد المطلوب غير موجود';
  if (normalized.status === 409) return 'تم تعديل البيانات من مستخدم آخر. يرجى إعادة التحميل والمحاولة';
  if (normalized.status === 429) return 'تم تجاوز الحد المسموح من الطلبات. يرجى المحاولة لاحقاً';
  if (normalized.status && normalized.status >= 500) return 'خطأ في الخادم. يرجى المحاولة لاحقاً';
  return normalized.message || 'فشل تحميل البيانات';
}
