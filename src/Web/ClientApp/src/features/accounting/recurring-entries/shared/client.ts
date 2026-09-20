import { RecurringEntriesClient } from '../../../../web-api-client';
import { apiFetchFn } from '@/shared/api/http';

export const recurringEntriesClient = new RecurringEntriesClient(undefined, apiFetchFn);

export interface RecurringEntryListFilters {
  isActive?: boolean;
  journalId?: number;
  frequency?: string;
  status?: string;
}
