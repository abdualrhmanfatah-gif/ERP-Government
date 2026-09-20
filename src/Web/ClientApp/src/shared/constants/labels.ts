/**
 * Shared Arabic labels for common status values.
 * Use these instead of hardcoding Arabic strings in pages.
 */

/** Active/inactive status labels — use for isActive boolean fields */
export const activeStatusLabels = {
  active: 'نشط',
  inactive: 'غير نشط',
  disabled: 'معطل',
} as const;

/** Boolean yes/no labels */
export const booleanLabels = {
  true: 'نعم',
  false: 'لا',
} as const;

/** Get active status label from boolean */
export function getActiveStatusLabel(isActive: boolean): string {
  return isActive ? activeStatusLabels.active : activeStatusLabels.inactive;
}
