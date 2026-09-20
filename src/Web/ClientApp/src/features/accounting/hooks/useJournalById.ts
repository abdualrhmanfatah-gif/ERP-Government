import { useQuery } from '@tanstack/react-query';
import { JournalsClient } from '../../../web-api-client';
import { apiFetchFn } from '@/shared/api/http';

const client = new JournalsClient(undefined, apiFetchFn);

export function useJournalById(id: number | null) {
  return useQuery({
    queryKey: ['journal', id],
    queryFn: () => client.journalsGET(id!),
    enabled: id !== null && id > 0,
  });
}
