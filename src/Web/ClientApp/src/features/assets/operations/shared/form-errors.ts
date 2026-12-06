import { ApiError } from '@/shared/api';

/** Normalize server field keys (`LocationId`) to form state keys (`locationId`). */
export function fieldErrorsFrom(error: unknown): Record<string, string> {
  if (!(error instanceof ApiError) || !error.errors) return {};
  const result: Record<string, string> = {};
  for (const [key, messages] of Object.entries(error.errors)) {
    const field = key.length > 0 ? key.charAt(0).toLowerCase() + key.slice(1) : key;
    if (messages.length > 0) result[field] = messages[0];
  }
  return result;
}
