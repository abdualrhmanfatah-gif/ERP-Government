// Budgeting Shared Client — generated NSwag clients on the canonical apiFetchFn
// transport for the sub-clients consumed by feature hooks.

import {
  BudgetClassificationToggleActiveRequest,
  BudgetClassificationsClient,
  BudgetTypeToggleActiveRequest,
  BudgetTypesClient,
  CreateBudgetClassificationRequest,
  CreateBudgetTypeRequest,
  CreateFundRequest,
  FundToggleActiveRequest,
  FundsClient,
  UpdateBudgetClassificationRequest,
  UpdateBudgetTypeRequest,
  UpdateFundRequest,
} from '../../../web-api-client';
import { apiFetchFn } from '@/shared/api/http';
import type {
  BudgetTypeDto,
  FundDto,
  BudgetClassificationDto,
  BudgetClassificationTreeDto,
  CreateBudgetTypeCommand,
  UpdateBudgetTypeCommand,
  ToggleBudgetTypeActiveCommand,
  CreateFundCommand,
  UpdateFundCommand,
} from './types';

const budgetTypes = new BudgetTypesClient(undefined, apiFetchFn);
const funds = new FundsClient(undefined, apiFetchFn);
const classifications = new BudgetClassificationsClient(undefined, apiFetchFn);



// ─── Cache Key Factory ────────────────────────────────────────────────────────

const BUDGETING_KEY = 'budgeting';

export const budgetingKeys = {
  all: [BUDGETING_KEY] as const,

  budgetTypes: {
    all: [BUDGETING_KEY, 'budget-types'] as const,
    list: (filters?: Record<string, unknown>) => [BUDGETING_KEY, 'budget-types', 'list', filters] as const,
    detail: (id: number) => [BUDGETING_KEY, 'budget-types', 'detail', id] as const,
  },

  funds: {
    all: [BUDGETING_KEY, 'funds'] as const,
    list: (filters?: Record<string, unknown>) => [BUDGETING_KEY, 'funds', 'list', filters] as const,
    detail: (id: number) => [BUDGETING_KEY, 'funds', 'detail', id] as const,
  },

  budgetClassifications: {
    all: [BUDGETING_KEY, 'budget-classifications'] as const,
    tree: () => [BUDGETING_KEY, 'budget-classifications', 'tree'] as const,
    detail: (id: number) => [BUDGETING_KEY, 'budget-classifications', 'detail', id] as const,
  },

  budgets: {
    all: [BUDGETING_KEY, 'budgets'] as const,
    list: (filters?: Record<string, unknown>) => [BUDGETING_KEY, 'budgets', 'list', filters] as const,
    detail: (id: number) => [BUDGETING_KEY, 'budgets', 'detail', id] as const,
    tree: (id: number) => [BUDGETING_KEY, 'budgets', 'tree', id] as const,
  },

  encumbrances: {
    all: [BUDGETING_KEY, 'encumbrances'] as const,
    list: (filters?: Record<string, unknown>) => [BUDGETING_KEY, 'encumbrances', 'list', filters] as const,
    detail: (id: number) => [BUDGETING_KEY, 'encumbrances', 'detail', id] as const,
  },
};

// ─── BudgetTypes Client ───────────────────────────────────────────────────────

export const budgetTypesClient = {
  // The backend list endpoint exposes no filter parameter; callers filter locally.
  async list(_isActive?: boolean): Promise<BudgetTypeDto[]> {
    return (await budgetTypes.budgetTypesAll()) as unknown as BudgetTypeDto[];
  },

  async getById(id: number): Promise<BudgetTypeDto> {
    return (await budgetTypes.budgetTypesGET(id)) as unknown as BudgetTypeDto;
  },

  async create(data: CreateBudgetTypeCommand): Promise<number> {
    return budgetTypes.budgetTypesPOST(new CreateBudgetTypeRequest({
      code: data.code,
      name: data.name,
      description: data.description,
      controlMethod: data.controlMethod,
      allowOverrun: data.allowOverrun,
    }));
  },

  async update(id: number, data: UpdateBudgetTypeCommand): Promise<void> {
    await budgetTypes.budgetTypesPUT(id, new UpdateBudgetTypeRequest({
      code: data.code,
      name: data.name,
      description: data.description,
      controlMethod: data.controlMethod,
      allowOverrun: data.allowOverrun,
      rowVersion: data.rowVersion,
    }));
  },

  async toggleActive(id: number, data: ToggleBudgetTypeActiveCommand): Promise<void> {
    await budgetTypes.toggleActivePATCH2(id, new BudgetTypeToggleActiveRequest({
      rowVersion: data.rowVersion,
    }));
  },
};

// ─── Funds Client ─────────────────────────────────────────────────────────────

export const fundsClient = {
  // The backend list endpoint exposes no filter parameter; callers filter locally.
  async list(_isActive?: boolean): Promise<FundDto[]> {
    return (await funds.fundsAll()) as unknown as FundDto[];
  },

  async getById(id: number): Promise<FundDto> {
    return (await funds.fundsGET(id)) as unknown as FundDto;
  },

  // NOTE: the backend request field is DefaultRevenueAccountId; the feature type
  // keeps its historical DefaultRevenueDebitAccountId name and is mapped here.
  async create(data: CreateFundCommand): Promise<number> {
    return funds.fundsPOST(new CreateFundRequest({
      fundNumber: data.fundNumber,
      fundName: data.fundName,
      fundType: data.fundType,
      fundCategory: data.fundCategory,
      legalAuthority: data.legalAuthority,
      description: data.description,
      defaultRevenueAccountId: data.defaultRevenueDebitAccountId,
      currencyId: undefined,
    }));
  },

  async update(id: number, data: UpdateFundCommand): Promise<void> {
    await funds.fundsPUT(id, new UpdateFundRequest({
      fundNumber: data.fundNumber,
      fundName: data.fundName,
      fundType: data.fundType,
      fundCategory: data.fundCategory,
      legalAuthority: data.legalAuthority,
      description: data.description,
      defaultRevenueAccountId: data.defaultRevenueDebitAccountId,
      currencyId: undefined,
      rowVersion: data.rowVersion,
    }));
  },

  async toggleActive(id: number, rowVersion: string): Promise<void> {
    await funds.toggleActivePATCH3(id, new FundToggleActiveRequest({ rowVersion }));
  },
};

// ─── BudgetClassifications Client ─────────────────────────────────────────────

export const budgetClassificationsClient = {
  async tree(): Promise<BudgetClassificationTreeDto[]> {
    return (await classifications.tree()) as unknown as BudgetClassificationTreeDto[];
  },

  async getById(id: number): Promise<BudgetClassificationDto> {
    return (await classifications.budgetClassificationsGET(id)) as unknown as BudgetClassificationDto;
  },

  async create(data: { code: string; name: string; parentId?: number }): Promise<number> {
    return classifications.budgetClassificationsPOST(new CreateBudgetClassificationRequest({
      code: data.code,
      name: data.name,
      parentId: data.parentId,
    }));
  },

  async update(id: number, data: { id: number; rowVersion: string; code: string; name: string; parentId?: number }): Promise<void> {
    await classifications.budgetClassificationsPUT(id, new UpdateBudgetClassificationRequest({
      code: data.code,
      name: data.name,
      parentId: data.parentId,
      rowVersion: data.rowVersion,
    }));
  },

  async toggleActive(id: number, data: { id: number; rowVersion: string; isActive: boolean }): Promise<void> {
    await classifications.toggleActivePATCH(id, new BudgetClassificationToggleActiveRequest({
      rowVersion: data.rowVersion,
    }));
  },
};
