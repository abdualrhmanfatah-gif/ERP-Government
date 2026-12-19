/**
 * Canonical authenticated binary download utility (blob exports).
 * Handles auth via the shared transport → blob → filename resolution →
 * download link → click → object URL cleanup.
 */

import { apiFetch } from '@/shared/api/http';
import { ApiError } from '@/shared/api';

const EXTENSION_BY_CONTENT_TYPE: Record<string, string> = {
  'application/pdf': 'pdf',
  'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet': 'xlsx',
  'application/vnd.ms-excel': 'xls',
  'text/csv': 'csv',
};

function filenameFromContentDisposition(header: string | null): string | null {
  if (!header) return null;
  const match = /filename\*?=(?:UTF-8'')?"?([^";]+)"?/i.exec(header);
  if (!match) return null;
  try {
    return decodeURIComponent(match[1].trim());
  } catch {
    return match[1].trim();
  }
}

function extensionFromContentType(contentType: string | null): string {
  if (!contentType) return 'bin';
  const mime = contentType.split(';')[0].trim().toLowerCase();
  return EXTENSION_BY_CONTENT_TYPE[mime] ?? 'bin';
}

function ensureExtension(name: string, extension: string): string {
  return /\.[a-z0-9]{2,5}$/i.test(name) ? name : `${name}.${extension}`;
}

export async function downloadBlobExport(url: string, filename?: string): Promise<void> {
  const response = await apiFetch(url, { headers: { Accept: '*/*' } });

  if (!response.ok) {
    const text = await response.text();
    let body: unknown;
    try {
      body = JSON.parse(text);
    } catch {
      body = text;
    }
    const problem = typeof body === 'object' && body !== null
      ? body as Record<string, unknown>
      : undefined;
    const problemMessage = [problem?.detail, problem?.message, problem?.title]
      .find((value): value is string => typeof value === 'string' && value.trim().length > 0);
    const plainTextMessage = typeof body === 'string' && body.trim() && !/<\s*(!doctype|html|head|body)\b/i.test(body)
      ? body.trim()
      : undefined;
    const message = problemMessage ?? plainTextMessage ?? `فشل التصدير من الخادم (رمز ${response.status}).`;
    throw new ApiError(response.status, message, body);
  }

  const contentType = response.headers.get('content-type');
  const extension = extensionFromContentType(contentType);
  if (extension === 'bin') {
    throw new ApiError(response.status, 'استجابة التصدير ليست ملفًا صالحًا.');
  }

  const blob = await response.blob();
  if (blob.size === 0) {
    throw new ApiError(response.status, 'الملف المستلم فارغ. يرجى المحاولة لاحقاً.');
  }

  const fromHeader = filenameFromContentDisposition(response.headers.get('content-disposition'));
  const base = fromHeader ?? filename ?? `export-${new Date().toISOString().slice(0, 10)}`;
  const resolved = ensureExtension(base, extension);

  const blobUrl = URL.createObjectURL(blob);
  try {
    const anchor = document.createElement('a');
    anchor.href = blobUrl;
    anchor.download = resolved;
    document.body.appendChild(anchor);
    anchor.click();
    anchor.remove();
  } finally {
    URL.revokeObjectURL(blobUrl);
  }
}

export function buildExportUrl(
  baseEndpoint: string,
  params: Record<string, string | number | boolean | undefined>,
): string {
  const qs = new URLSearchParams();
  for (const [key, value] of Object.entries(params)) {
    if (value !== undefined && value !== '') {
      qs.set(key, String(value));
    }
  }
  return `${baseEndpoint}?${qs.toString()}`;
}
