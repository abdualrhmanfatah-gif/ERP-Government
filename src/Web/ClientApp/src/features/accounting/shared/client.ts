import { JournalEntriesClient, TemplatesClient, AccountGroupsClient } from '../../../web-api-client';
import { apiFetchFn } from '@/shared/api/http';

export const journalEntriesClient = new JournalEntriesClient(undefined, apiFetchFn);
export const templatesClient = new TemplatesClient(undefined, apiFetchFn);
export const accountGroupsClient = new AccountGroupsClient(undefined, apiFetchFn);
