import { PartyType } from '../../../web-api-client';
export { PartyType };
export type {
  PartyResponse,
  PartyDocumentResponse,
  TaxNumberCheckResponse,
} from '../../../web-api-client';

export const PARTY_TYPE_LABELS: Record<PartyType, string> = {
  [PartyType.Supplier]: 'مورد',
  [PartyType.Customer]: 'عميل',
  [PartyType.GovEntity]: 'جهة حكومية',
  [PartyType.TaxAuthority]: 'جهة ضريبية',
  [PartyType.Other]: 'أخرى',
};

export interface CreatePartyCommand {
  partyType: PartyType;
  nameAr: string;
  nameEn?: string;
  taxNumber?: string;
  nationalId?: string;
  phone?: string;
  email?: string;
  address?: string;
  notes?: string;
}

export interface UpdatePartyCommand {
  partyType: PartyType;
  nameAr: string;
  nameEn?: string;
  taxNumber?: string;
  nationalId?: string;
  phone?: string;
  email?: string;
  address?: string;
  notes?: string;
}

export interface PartyFilters {
  partyType?: PartyType;
  isActive?: boolean;
  search?: string;
}
