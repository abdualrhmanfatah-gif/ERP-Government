// Financial Settings Shared Client — generated NSwag clients on the canonical
// apiFetchFn transport, plus the shared API wrapper for date-format-sensitive
// query endpoints (ExchangeRates list/lookup).

import {
  ClosingEntriesClient,
  CurrenciesClient,
  DocumentSequencesClient,
  ExchangeRatesClient,
  FiscalPeriodsClient,
  FiscalYearsClient,
} from '../../../web-api-client';
import { apiFetchFn } from '@/shared/api/http';
import { api } from '@/shared/api';
import type {
  FiscalYearDto,
  FiscalPeriodDto,
  DocumentSequenceDto,
  CurrencyDto,
  Iso4217CodeDto,
  ExchangeRateDto,
  ExchangeRateLookupDto,
  ClosingEntryDto,
  CreateFiscalYearCommand,
  UpdateFiscalYearCommand,
  CreateFiscalPeriodCommand,
  BulkGeneratePeriodsCommand,
  CreateDocumentSequenceCommand,
  UpdateDocumentSequenceCommand,
  CreateCurrencyCommand,
  UpdateCurrencyCommand,
  CreateExchangeRateCommand,
  UpdateExchangeRateCommand,
  GenerateYearEndClosingCommand,
  ReverseClosingEntryCommand,
  ActivateDeactivateCommand,
} from './types';

const fiscalYears = new FiscalYearsClient("", apiFetchFn);
const fiscalPeriods = new FiscalPeriodsClient("", apiFetchFn);
const documentSequences = new DocumentSequencesClient("", apiFetchFn);
const currencies = new CurrenciesClient("", apiFetchFn);
const exchangeRates = new ExchangeRatesClient("", apiFetchFn);
const closingEntries = new ClosingEntriesClient("", apiFetchFn);

// Command objects are plain feature types; the generated processors serialize the
// runtime shape, so extra/renamed optional fields (e.g. rowVersion) are preserved.
function asRequest<T>(value: unknown): T {
  return value as T;
}

// Generated processors convert date-only wire fields to Date objects; the feature
// contract exposes them as "yyyy-MM-dd" strings, so normalize at this boundary.
function dateOnly(value: unknown): string {
  if (value instanceof Date) return value.toISOString().slice(0, 10);
  return value === undefined || value === null ? (value as unknown as string) : String(value).slice(0, 10);
}

function asFiscalYear(dto: unknown): FiscalYearDto {
  const data = dto as Record<string, unknown>;
  return { ...data, startDate: dateOnly(data.startDate), endDate: dateOnly(data.endDate) } as unknown as FiscalYearDto;
}

function asFiscalPeriod(dto: unknown): FiscalPeriodDto {
  const data = dto as Record<string, unknown>;
  return { ...data, startDate: dateOnly(data.startDate), endDate: dateOnly(data.endDate) } as unknown as FiscalPeriodDto;
}

function asExchangeRate(dto: unknown): ExchangeRateDto {
  const data = dto as Record<string, unknown>;
  return { ...data, rateDate: dateOnly(data.rateDate) } as unknown as ExchangeRateDto;
}

function asClosingEntry(dto: unknown): ClosingEntryDto {
  const data = dto as Record<string, unknown>;
  return { ...data, closingDate: dateOnly(data.closingDate) } as unknown as ClosingEntryDto;
}

// ─── Cache Key Factory ────────────────────────────────────────────────────────

const FS_KEY = 'financial-settings';

export const financialSettingsKeys = {
  all: [FS_KEY] as const,

  fiscalYears: {
    all: [FS_KEY, 'fiscal-years'] as const,
    list: (filters?: Record<string, unknown>) => [FS_KEY, 'fiscal-years', 'list', filters] as const,
    detail: (id: number) => [FS_KEY, 'fiscal-years', 'detail', id] as const,
  },

  fiscalPeriods: {
    all: [FS_KEY, 'fiscal-periods'] as const,
    list: (fiscalYearId: number) => [FS_KEY, 'fiscal-periods', 'list', fiscalYearId] as const,
    detail: (id: number) => [FS_KEY, 'fiscal-periods', 'detail', id] as const,
  },

  documentSequences: {
    all: [FS_KEY, 'document-sequences'] as const,
    list: (filters?: Record<string, unknown>) => [FS_KEY, 'document-sequences', 'list', filters] as const,
    detail: (id: number) => [FS_KEY, 'document-sequences', 'detail', id] as const,
  },

  currencies: {
    all: [FS_KEY, 'currencies'] as const,
    list: (filters?: Record<string, unknown>) => [FS_KEY, 'currencies', 'list', filters] as const,
    detail: (id: number) => [FS_KEY, 'currencies', 'detail', id] as const,
    iso4217: (query?: string) => [FS_KEY, 'currencies', 'iso4217', query] as const,
  },

  exchangeRates: {
    all: [FS_KEY, 'exchange-rates'] as const,
    list: (filters?: Record<string, unknown>) => [FS_KEY, 'exchange-rates', 'list', filters] as const,
    detail: (id: number) => [FS_KEY, 'exchange-rates', 'detail', id] as const,
    lookup: (params: Record<string, unknown>) => [FS_KEY, 'exchange-rates', 'lookup', params] as const,
  },

  closingEntries: {
    all: [FS_KEY, 'closing-entries'] as const,
    list: (fiscalYearId: number) => [FS_KEY, 'closing-entries', 'list', fiscalYearId] as const,
    detail: (id: number) => [FS_KEY, 'closing-entries', 'detail', id] as const,
  },
};

// ─── Fiscal Years Client ─────────────────────────────────────────────────────

export const fiscalYearsClient = {
  async list(isActive?: boolean): Promise<FiscalYearDto[]> {
    return (await fiscalYears.fiscalYearsAll(isActive)).map(asFiscalYear);
  },

  async getById(id: number): Promise<FiscalYearDto> {
    return asFiscalYear(await fiscalYears.fiscalYearsGET(id));
  },

  async create(data: CreateFiscalYearCommand): Promise<void> {
    await fiscalYears.fiscalYearsPOST(asRequest({
      ...data,
      yearNumber: Number(data.startDate.slice(0, 4)),
    }));
  },

  async update(id: number, data: UpdateFiscalYearCommand): Promise<void> {
    await fiscalYears.fiscalYearsPUT(id, asRequest(data));
  },

  async open(id: number): Promise<void> {
    await fiscalYears.open(id);
  },

  async close(id: number): Promise<void> {
    await fiscalYears.closePOST(id);
  },

  async createNextYearOpeningEntry(id: number): Promise<number> {
    return fiscalYears.openingEntry(id);
  },

  async byDate(date: string): Promise<{ fiscalYearId: number; fiscalYearCode?: string; fiscalYearName?: string; fiscalPeriodId: number; fiscalPeriodName?: string }> {
    return (await fiscalYears.byDate(new Date(date))) as unknown as {
      fiscalYearId: number;
      fiscalYearCode?: string;
      fiscalYearName?: string;
      fiscalPeriodId: number;
      fiscalPeriodName?: string;
    };
  },
};

// ─── Fiscal Periods Client ───────────────────────────────────────────────────

export const fiscalPeriodsClient = {
  async list(fiscalYearId: number): Promise<FiscalPeriodDto[]> {
    return (await fiscalPeriods.fiscalPeriodsAll(fiscalYearId)).map(asFiscalPeriod);
  },

  async getById(id: number): Promise<FiscalPeriodDto> {
    return asFiscalPeriod(await fiscalPeriods.fiscalPeriodsGET(id));
  },

  async create(data: CreateFiscalPeriodCommand): Promise<void> {
    await fiscalPeriods.fiscalPeriodsPOST(asRequest(data));
  },

  async lock(id: number): Promise<void> {
    await fiscalPeriods.lock(id);
  },

  async unlock(id: number): Promise<void> {
    await fiscalPeriods.unlock(id);
  },

  async bulkGenerate(data: BulkGeneratePeriodsCommand): Promise<void> {
    await fiscalPeriods.bulkGenerate(asRequest(data));
  },
};

// ─── Document Sequences Client ───────────────────────────────────────────────

export const documentSequencesClient = {
  async list(isActive?: boolean): Promise<DocumentSequenceDto[]> {
    return (await documentSequences.documentSequencesAll(isActive)) as unknown as DocumentSequenceDto[];
  },

  async getById(id: number): Promise<DocumentSequenceDto> {
    return (await documentSequences.documentSequencesGET(id)) as unknown as DocumentSequenceDto;
  },

  async create(data: CreateDocumentSequenceCommand): Promise<void> {
    await documentSequences.documentSequencesPOST(asRequest(data));
  },

  async update(id: number, data: UpdateDocumentSequenceCommand): Promise<void> {
    await documentSequences.documentSequencesPUT(id, asRequest(data));
  },

  // Backend endpoint accepts the id only; rowVersion was never bound (kept in the
  // signature for API compatibility with existing hook consumers).
  async deactivate(id: number, _rowVersion: string): Promise<void> {
    await documentSequences.documentSequences_DeactivateDocumentSequence(id);
  },
};

// ─── Currencies Client ───────────────────────────────────────────────────────

export const currenciesClient = {
  async list(isActive?: boolean): Promise<CurrencyDto[]> {
    return (await currencies.currenciesAll(isActive)) as unknown as CurrencyDto[];
  },

  async getById(id: number): Promise<CurrencyDto> {
    return (await currencies.currenciesGET(id)) as unknown as CurrencyDto;
  },

  async getIso4217(query?: string): Promise<Iso4217CodeDto[]> {
    return (await currencies.iso4217(query)) as unknown as Iso4217CodeDto[];
  },

  async create(data: CreateCurrencyCommand): Promise<void> {
    await currencies.currenciesPOST(asRequest(data));
  },

  async update(id: number, data: UpdateCurrencyCommand): Promise<void> {
    await currencies.currenciesPUT(id, asRequest(data));
  },

  async activate(data: ActivateDeactivateCommand): Promise<void> {
    await currencies.currencies_ActivateCurrency(data.id, asRequest(data));
  },

  async deactivate(data: ActivateDeactivateCommand): Promise<void> {
    await currencies.currencies_DeactivateCurrency(data.id, asRequest(data));
  },
};

// ─── Exchange Rates Client ───────────────────────────────────────────────────
// list/lookup stay on the shared API wrapper: the generated client requires Date
// objects for the DateOnly query parameters and serializes them as ISO date-time,
// changing the wire format the backend has accepted so far.

export const exchangeRatesClient = {
  async list(filters?: {
    currencyId?: number;
    rateType?: number;
    fromDate?: string;
    toDate?: string;
    isActive?: boolean;
  }): Promise<ExchangeRateDto[]> {
    return api.get<ExchangeRateDto[]>('/api/ExchangeRates', { params: filters });
  },

  async getById(id: number): Promise<ExchangeRateDto> {
    return asExchangeRate(await exchangeRates.exchangeRatesGET(id));
  },

  async lookup(params: {
    baseCurrencyId: number;
    currencyId: number;
    date: string;
  }): Promise<ExchangeRateLookupDto> {
    return api.get<ExchangeRateLookupDto>('/api/ExchangeRates/lookup', { params });
  },

  async create(data: CreateExchangeRateCommand): Promise<void> {
    await exchangeRates.exchangeRatesPOST(asRequest(data));
  },

  async update(id: number, data: UpdateExchangeRateCommand): Promise<void> {
    await exchangeRates.exchangeRatesPUT(id, asRequest(data));
  },

  async activate(data: ActivateDeactivateCommand): Promise<void> {
    await exchangeRates.exchangeRates_ActivateExchangeRate(data.id, asRequest(data));
  },

  async deactivate(data: ActivateDeactivateCommand): Promise<void> {
    await exchangeRates.exchangeRates_DeactivateExchangeRate(data.id, asRequest(data));
  },
};

// ─── Closing Entries Client ──────────────────────────────────────────────────

export const closingEntriesClient = {
  async listByFiscalYear(fiscalYearId: number): Promise<ClosingEntryDto[]> {
    return (await closingEntries.byFiscalYear(fiscalYearId)).map(asClosingEntry);
  },

  async getById(id: number): Promise<ClosingEntryDto> {
    return asClosingEntry(await closingEntries.closingEntries(id));
  },

  async generate(data: GenerateYearEndClosingCommand): Promise<number> {
    return closingEntries.generate(asRequest(data));
  },

  async approve(id: number): Promise<void> {
    await closingEntries.closingEntries_ApproveClosingEntry(id);
  },

  async post(id: number): Promise<number> {
    return closingEntries.closingEntries_PostClosingEntry(id);
  },

  async reverse(id: number, data: ReverseClosingEntryCommand): Promise<number> {
    return closingEntries.closingEntries_ReverseClosingEntry(id, asRequest(data));
  },
};
