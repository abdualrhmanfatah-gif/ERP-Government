export const statusMap: Record<string, { label: string; variant: 'approved' | 'pending' | 'draft' | 'reversed' | 'cancelled' }> = {
  posted: { label: 'مرحل', variant: 'approved' },
  pending: { label: 'معلق', variant: 'pending' },
  draft: { label: 'مسودة', variant: 'draft' },
  reversed: { label: 'معكوس', variant: 'reversed' },
  cancelled: { label: 'ملغي', variant: 'cancelled' },
};
