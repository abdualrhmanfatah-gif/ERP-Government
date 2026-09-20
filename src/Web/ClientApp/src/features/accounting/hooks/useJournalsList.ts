import { useQuery } from '@tanstack/react-query';
import { JournalsClient, JournalType } from '../../../web-api-client';
import { apiFetchFn } from '@/shared/api/http';

const client = new JournalsClient(undefined, apiFetchFn);

export function useJournalsList(filters?: { isActive?: boolean; type?: JournalType }) {
  return useQuery({
    queryKey: ['journals', filters],
    queryFn: () => client.journalsAll(filters?.isActive, filters?.type ?? null),
  });
}
