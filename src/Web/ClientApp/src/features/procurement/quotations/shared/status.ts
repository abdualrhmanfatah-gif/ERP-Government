import type { BadgeVariant } from '@/components/ui/StatusBadge';
import { quotationStatusLabels, type QuotationStatus } from './types';

const QUOTATION_STATUS_ROLES: Record<QuotationStatus, BadgeVariant> = {
  Draft: 'draft',
  Submitted: 'pending',
  UnderEvaluation: 'active',
  Evaluated: 'pending',
  Selected: 'approved',
  Awarded: 'approved',
  Rejected: 'rejected',
  Expired: 'closed',
};

export function getQuotationStatusBadge(status: string | null | undefined): { variant: BadgeVariant; label: string } {
  if (status && status in QUOTATION_STATUS_ROLES) {
    return {
      variant: QUOTATION_STATUS_ROLES[status as QuotationStatus],
      label: quotationStatusLabels[status as QuotationStatus],
    };
  }
  return { variant: 'draft', label: status ?? '—' };
}
