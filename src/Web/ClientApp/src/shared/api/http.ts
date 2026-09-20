import { getToken, removeToken } from '@/shared/utils/auth-token';

/**
 * Authoritative HTTP transport for the frontend API layer.
 *
 * Responsibilities:
 * - attach Authorization / Accept headers from the token store
 * - delegate response/error interpretation to the caller (json wrapper or NSwag client)
 * - trigger the single session-expiry flow on 401
 *
 * Exceptions that cannot use this transport (auth lifecycle endpoints) may call
 * the global fetch directly; the installed interceptor applies the same rules.
 */

let sessionExpiryHandled = false;

function getBasePath(): string {
  const base = document.getElementsByTagName('base')[0]?.getAttribute('href') ?? '/';
  const normalized = base.replace(/\/+$/, '');
  return normalized === '' ? '' : normalized;
}

/**
 * Single session-expiry handler. Concurrent 401 responses collapse into one
 * redirect; the guard resets on full page load.
 */
export function handleSessionExpired(): void {
  removeToken();

  const loginPath = `${getBasePath()}/login`;
  if (window.location.pathname === loginPath) return;
  if (sessionExpiryHandled) return;
  sessionExpiryHandled = true;

  const pathname = window.location.pathname;
  const base = getBasePath();
  const relativePath = base && pathname.startsWith(base) ? pathname.slice(base.length) : pathname;
  const returnPath = `${relativePath || '/'}${window.location.search}`;
  window.location.assign(`${loginPath}?return=${encodeURIComponent(returnPath)}`);
}

export function buildAuthHeaders(init?: RequestInit): Headers {
  const headers = new Headers(init?.headers);
  const token = getToken();
  if (token && !headers.has('Authorization')) {
    headers.set('Authorization', `Bearer ${token}`);
  }
  if (!headers.has('Accept')) {
    headers.set('Accept', 'application/json');
  }
  return headers;
}

/**
 * Authenticated fetch. Use for all /api/ requests that are not issued through
 * a generated client's transport.
 */
export async function apiFetch(url: string, init?: RequestInit): Promise<Response> {
  const response = await fetch(url, { ...init, headers: buildAuthHeaders(init) });
  if (response.status === 401) {
    handleSessionExpired();
  }
  return response;
}

/**
 * NSwag transport adapter:
 *   new SomeClient(undefined, apiFetchFn)
 */
export const apiFetchFn: { fetch(url: RequestInfo, init?: RequestInit): Promise<Response> } = {
  fetch: apiFetch,
};

