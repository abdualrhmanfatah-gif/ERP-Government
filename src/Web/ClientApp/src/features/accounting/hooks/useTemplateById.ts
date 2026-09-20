import { useQuery } from '@tanstack/react-query';
import { TemplatesClient } from '../../../web-api-client';
import { apiFetchFn } from '@/shared/api/http';

const client = new TemplatesClient(undefined, apiFetchFn);

export function useTemplateById(id: number | null) {
  return useQuery({
    queryKey: ['template', id],
    queryFn: () => client.templatesGET(id!),
    enabled: id !== null && id > 0,
  });
}
