import { apiFetch } from '@/shared/api/http';

interface ApiOptions {
  params?: Record<string, unknown>;
  signal?: AbortSignal;
}

export class ApiError extends Error {
  constructor(
    public readonly status: number,
    message: string,
    public readonly body?: unknown,
    public readonly code?: string,
    public readonly traceId?: string,
    public readonly errors?: Record<string, string[]>,
  ) {
    super(message);
    this.name = 'ApiError';
  }
}

interface ErrorBody {
  code?: string;
  traceId?: string;
  errors?: Record<string, string[]>;
}

function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null;
}

function parseProblemDetails(body: unknown): ErrorBody {
  if (!isRecord(body)) return {};
  const code = typeof body.code === 'string' ? body.code : undefined;
  const traceId = typeof body.traceId === 'string' ? body.traceId : undefined;
  const errors = isRecord(body.errors)
    ? Object.fromEntries(
        Object.entries(body.errors).map(([field, messages]) => [
          field,
          Array.isArray(messages) ? messages.map((message) => String(message)) : [String(messages)],
        ]),
      )
    : undefined;
  return { code, traceId, errors };
}

function buildUrl(url: string, params?: Record<string, unknown>): string {
  if (!params) return url;

  const searchParams = new URLSearchParams();
  for (const [key, value] of Object.entries(params)) {
    if (value !== undefined && value !== null && value !== '') {
      searchParams.set(key, String(value));
    }
  }
  const qs = searchParams.toString();
  return qs ? `${url}?${qs}` : url;
}

async function parseBody(response: Response): Promise<unknown> {
  const text = await response.text();
  if (!text) return undefined;
  try {
    return JSON.parse(text);
  } catch {
    return text;
  }
}

function toApiError(status: number, body: unknown, fallbackMessage: string): ApiError {
  const { code, traceId, errors } = parseProblemDetails(body);
  const message = typeof body === 'string' && body ? body : fallbackMessage;
  return new ApiError(status, message, body, code, traceId, errors);
}

async function request<T>(method: string, url: string, data?: unknown, options?: ApiOptions): Promise<T> {
  const init: RequestInit = { method, headers: {}, signal: options?.signal };
  if (data !== undefined) {
    (init.headers as Record<string, string>)['Content-Type'] = 'application/json';
    init.body = JSON.stringify(data);
  }

  const response = await apiFetch(buildUrl(url, options?.params), init);
  if (!response.ok) {
    throw toApiError(response.status, await parseBody(response), `HTTP ${response.status}`);
  }
  const text = await response.text();
  if (!text) return undefined as T;
  const contentType = response.headers.get('content-type');
  if (contentType && contentType.includes('text/html')) {
    throw new ApiError(response.status, 'تعذر الحصول على بيانات صالحة من الخادم. يرجى التأكد من تشغيل الخدمة الخلفية.', text);
  }
  try {
    return JSON.parse(text) as T;
  } catch {
    throw new ApiError(response.status, 'تعذر الحصول على بيانات صالحة من الخادم. يرجى التأكد من تشغيل الخدمة الخلفية.', text);
  }
}

/**
 * Multipart upload through the shared transport. Errors normalize to {@link ApiError}
 * with `status`, `code`, `traceId`, and field `errors` preserved for form binding.
 */
async function upload<T>(
  url: string,
  file: File | Blob,
  options?: ApiOptions & { fieldName?: string; fileName?: string },
): Promise<T> {
  const formData = new FormData();
  const fileName = options?.fileName ?? (file instanceof File ? file.name : 'upload.bin');
  formData.append(options?.fieldName ?? 'file', file, fileName);

  const response = await apiFetch(buildUrl(url, options?.params), {
    method: 'POST',
    body: formData,
    signal: options?.signal,
  });
  if (!response.ok) {
    throw toApiError(response.status, await parseBody(response), `HTTP ${response.status}`);
  }

  const text = await response.text();
  if (!text) return undefined as T;
  try {
    return JSON.parse(text) as T;
  } catch {
    throw new ApiError(response.status, 'تعذر الحصول على بيانات صالحة من الخادم.', text);
  }
}

export interface DownloadResult {
  blob: Blob;
  fileName?: string;
}

function fileNameFromDisposition(disposition: string | null): string | undefined {
  if (!disposition) return undefined;
  const utf8 = /filename\*=UTF-8''([^;]+)/i.exec(disposition);
  if (utf8?.[1]) {
    try {
      return decodeURIComponent(utf8[1].trim());
    } catch {
      return utf8[1].trim();
    }
  }
  const plain = /filename="?([^";]+)"?/i.exec(disposition);
  return plain?.[1]?.trim();
}

/**
 * Binary download through the shared transport (for example the count import template).
 * A non-2xx response is parsed as ProblemDetails and thrown as {@link ApiError}.
 */
async function download(url: string, options?: ApiOptions): Promise<DownloadResult> {
  const response = await apiFetch(buildUrl(url, options?.params), {
    method: 'GET',
    signal: options?.signal,
  });
  if (!response.ok) {
    throw toApiError(response.status, await parseBody(response), `HTTP ${response.status}`);
  }

  return {
    blob: await response.blob(),
    fileName: fileNameFromDisposition(response.headers.get('content-disposition')),
  };
}

export const api = {
  get: <T>(url: string, options?: ApiOptions) => request<T>('GET', url, undefined, options),
  post: <T>(url: string, data?: unknown, options?: ApiOptions) => request<T>('POST', url, data, options),
  put: <T>(url: string, data?: unknown, options?: ApiOptions) => request<T>('PUT', url, data, options),
  patch: <T>(url: string, data?: unknown, options?: ApiOptions) => request<T>('PATCH', url, data, options),
  delete: <T>(url: string, options?: ApiOptions) => request<T>('DELETE', url, undefined, options),
  upload,
  download,
};
