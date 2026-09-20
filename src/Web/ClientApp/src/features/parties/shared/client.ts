import { PartiesClient } from '../../../web-api-client';
import type { CreatePartyRequest, UpdatePartyRequest } from '../../../web-api-client';
import { apiFetchFn } from '@/shared/api/http';
import type { PartyFilters, CreatePartyCommand, UpdatePartyCommand } from './types';

const client = new PartiesClient(undefined, apiFetchFn);

export const partiesKeys = {
  all: ['parties'] as const,
  lists: () => [...partiesKeys.all, 'list'] as const,
  list: (filters?: PartyFilters) => [...partiesKeys.lists(), filters] as const,
  details: () => [...partiesKeys.all, 'detail'] as const,
  detail: (id: number) => [...partiesKeys.details(), id] as const,
  documents: (id: number) => [...partiesKeys.detail(id), 'documents'] as const,
};

export const partiesClient = {
  list: (filters?: PartyFilters) =>
    client.partiesAll(filters?.partyType, filters?.isActive, filters?.search),

  getById: (id: number) => client.partiesGET(id),

  create: (data: CreatePartyCommand) =>
    client.partiesPOST(data as unknown as CreatePartyRequest),

  update: (id: number, data: UpdatePartyCommand) =>
    client.partiesPUT(id, data as unknown as UpdatePartyRequest).then(() => undefined),

  toggleActive: (id: number) =>
    client.toggleActivePATCH4(id).then(() => undefined),

  getDocuments: (id: number) => client.documents(id),

  checkDuplicateTaxNumber: (taxNumber: string, excludeId?: number) =>
    client.checkTaxNumber(taxNumber, excludeId).then((r: { exists: boolean }) => r.exists),
};
