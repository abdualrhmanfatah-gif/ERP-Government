import {
  type AccrualEntryDto,
  ApproveDisbursementRequestRequest,
  CancelDisbursementRequestRequest,
  CreateAccrualEntryRequest,
  CreateDisbursementRequestRequest,
  DisbursementRequestsClient,
  RejectDisbursementRequestRequest,
  UpdateDisbursementRequestRequest,
  type DisbursementRequestStatus,
} from '../../../../web-api-client';
import { apiFetchFn } from '@/shared/api/http';
import { normalizeError } from '@/shared/api/query-error';
import { partiesClient } from '@/features/parties/shared/client';
import type { PartyFilters } from '@/features/parties/shared/types';
import type {
  ApprovalStep,
  DisbursementRequestListItem,
} from './types';

const client = new DisbursementRequestsClient(undefined, apiFetchFn);

// Generated processors convert date fields to Date; the feature contract exposes
// "yyyy-MM-dd" strings, so normalize at this boundary.
function dateOnly(value: unknown): string | null {
  if (value === undefined || value === null) return null;
  if (value instanceof Date) return value.toISOString().slice(0, 10);
  return String(value).slice(0, 10);
}

function asListItem(dto: unknown): DisbursementRequestListItem {
  const data = dto as Record<string, unknown>;
  return {
    ...data,
    requestDate: dateOnly(data.requestDate) ?? '',
    paymentDate: dateOnly(data.paymentDate),
  } as unknown as DisbursementRequestListItem;
}

export const disbursementRequestsClient = {
  async list(filters?: { status?: DisbursementRequestStatus; requestedById?: number }): Promise<DisbursementRequestListItem[]> {
    const items = await client.disbursementRequestsAll(
      filters?.status,
      filters?.requestedById,
    );
    return items.map((item) => asListItem(item));
  },

  async getById(id: number): Promise<DisbursementRequestListItem> {
    return asListItem(await client.disbursementRequestsGET(id));
  },

  async create(cmd: {
    beneficiaryName: string;
    requestedAmount: number;
    currencyId: number;
    purpose: string;
    financialYearId: number;
    notes?: string;
  }): Promise<DisbursementRequestListItem> {
    const created = await client.disbursementRequestsPOST(new CreateDisbursementRequestRequest({
      beneficiaryName: cmd.beneficiaryName,
      requestedAmount: cmd.requestedAmount,
      currencyId: cmd.currencyId,
      purpose: cmd.purpose,
      financialYearId: cmd.financialYearId,
      notes: cmd.notes,
    }));
    return asListItem(created);
  },

  async update(id: number, cmd: {
    beneficiaryName?: string;
    requestedAmount?: number;
    currencyId?: number;
    purpose?: string;
    financialYearId?: number;
    notes?: string;
    accrualJournalEntryId?: number;
    rowVersion: string;
  }): Promise<DisbursementRequestListItem> {
    const updated = await client.disbursementRequestsPATCH(id, new UpdateDisbursementRequestRequest({
      beneficiaryName: cmd.beneficiaryName,
      requestedAmount: cmd.requestedAmount,
      currencyId: cmd.currencyId,
      purpose: cmd.purpose,
      financialYearId: cmd.financialYearId,
      notes: cmd.notes,
      accrualJournalEntryId: cmd.accrualJournalEntryId,
      rowVersion: cmd.rowVersion,
    }));
    return asListItem(updated);
  },

  async submit(id: number): Promise<void> {
    await client.submitPATCH8(id);
  },

  async approve(id: number, cmd: { approvedAmount?: number; reason?: string; rowVersion: string }): Promise<void> {
    await client.approvePATCH6(id, new ApproveDisbursementRequestRequest({
      approvedAmount: cmd.approvedAmount,
      reason: cmd.reason,
      rowVersion: cmd.rowVersion,
    }));
  },

  async reject(id: number, cmd: { reason: string; rowVersion: string }): Promise<void> {
    await client.rejectPATCH5(id, new RejectDisbursementRequestRequest({
      reason: cmd.reason,
      rowVersion: cmd.rowVersion,
    }));
  },

  async cancel(id: number, cmd: { reason: string; rowVersion: string }): Promise<void> {
    await client.cancelPATCH7(id, new CancelDisbursementRequestRequest({
      reason: cmd.reason,
      rowVersion: cmd.rowVersion,
    }));
  },

  async createAccrualEntry(id: number, cmd: {
    expenseAccountId: number;
    liabilityAccountId: number;
    amount: number;
    currencyId: number;
    costCenterId?: number;
    narration?: string;
  }): Promise<number> {
    const result = await client.accrualEntryPOST(id, new CreateAccrualEntryRequest({
      expenseAccountId: cmd.expenseAccountId,
      liabilityAccountId: cmd.liabilityAccountId,
      amount: cmd.amount,
      currencyId: cmd.currencyId,
      costCenterId: cmd.costCenterId,
      narration: cmd.narration,
    }));
    return result.value ?? 0;
  },

  // Preserves the existing contract: no accrual entry yet is a null result, not an error.
  async getAccrualEntry(id: number): Promise<AccrualEntryDto | null> {
    try {
      return await client.accrualEntryGET(id);
    } catch (error) {
      if (normalizeError(error).status === 404) return null;
      throw error;
    }
  },
};

export const partiesForBeneficiaryClient = {
  search: (filters?: PartyFilters) => partiesClient.list(filters),
};

export type { ApprovalStep };
