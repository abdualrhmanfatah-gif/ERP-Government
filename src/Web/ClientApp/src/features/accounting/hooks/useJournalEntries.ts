import { useQuery, useMutation, useQueryClient } from '@tanstack/react-query';
import { handleLifecycleError } from '@/shared/api/result-to-ui';
import { api } from '@/shared/api';
import { journalEntriesClient as client } from '../shared/client';
import {
  UpdateJournalEntryCommand,
  SubmitJournalEntryCommand,
  ApproveJournalEntryCommand,
  PostJournalEntryCommand,
  ReverseJournalEntryCommand,
  CancelJournalEntryCommand,
} from '../../../web-api-client';
import type {
  CreateJournalEntryCommand,
  UpdateJournalEntryCommand as UpdateJournalEntryCommandData,
  SubmitJournalEntryCommand as SubmitJournalEntryCommandData,
  ApproveJournalEntryCommand as ApproveJournalEntryCommandData,
  PostJournalEntryCommand as PostJournalEntryCommandData,
  ReverseJournalEntryCommand as ReverseJournalEntryCommandData,
  CancelJournalEntryCommand as CancelJournalEntryCommandData,
} from '../types';

export interface ProblemDetails {
  type?: string;
  title?: string;
  status?: number;
  detail?: string;
}

export interface JournalEntryFilters {
  entryStatus?: string;
  journalId?: number;
  fromDate?: string;
  toDate?: string;
}

export function useJournalEntriesList(filters?: JournalEntryFilters) {
  return useQuery({
    queryKey: ['journalEntries', filters],
    queryFn: () =>
      client.journalEntriesAll(
        filters?.entryStatus,
        filters?.journalId,
        filters?.fromDate ? new Date(filters.fromDate) : undefined,
        filters?.toDate ? new Date(filters.toDate) : undefined,
      ),
  });
}

export function useJournalEntry(id: number) {
  return useQuery({
    queryKey: ['journalEntry', id],
    queryFn: () => client.journalEntriesGET(id),
    enabled: id > 0,
  });
}

export function useCreateJournalEntry() {
  const queryClient = useQueryClient();

  return useMutation({
    // The generated journalEntriesPOST returns void (no response schema in the
    // OpenAPI document), so the id is read through the shared api wrapper.
    mutationFn: async (command: CreateJournalEntryCommand) => {
      const data = await api.post<{ id: number }>('/api/JournalEntries', command);
      return data.id;
    },
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ['journalEntries'] });
    },
    onError: handleLifecycleError,
  });
}

export function useUpdateJournalEntry() {
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: ({ id, command }: { id: number; command: UpdateJournalEntryCommandData }) =>
      client.journalEntriesPUT(id, new UpdateJournalEntryCommand({
        id,
        narration: command.narration ?? undefined,
        ref: command.ref ?? undefined,
        rowVersion: command.rowVersion,
      })),
    onSuccess: (_data, variables) => {
      queryClient.invalidateQueries({ queryKey: ['journalEntries'] });
      queryClient.invalidateQueries({ queryKey: ['journalEntry', variables.id] });
    },
    onError: handleLifecycleError,
  });
}

export function useSubmitJournalEntry() {
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: ({ id, command }: { id: number; command?: SubmitJournalEntryCommandData }) =>
      client.journalEntries_SubmitJournalEntry(id, new SubmitJournalEntryCommand({ id, ...command })),
    onSuccess: (_data, variables) => {
      queryClient.invalidateQueries({ queryKey: ['journalEntries'] });
      queryClient.invalidateQueries({ queryKey: ['journalEntry', variables.id] });
    },
    onError: handleLifecycleError,
  });
}

export function useApproveJournalEntry() {
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: ({ id, command }: { id: number; command?: ApproveJournalEntryCommandData }) =>
      client.journalEntries_ApproveJournalEntry(id, new ApproveJournalEntryCommand({ id, ...command })),
    onSuccess: (_data, variables) => {
      queryClient.invalidateQueries({ queryKey: ['journalEntries'] });
      queryClient.invalidateQueries({ queryKey: ['journalEntry', variables.id] });
    },
    onError: handleLifecycleError,
  });
}

export function usePostJournalEntry() {
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: ({ id, command }: { id: number; command?: PostJournalEntryCommandData }) =>
      client.journalEntries_PostJournalEntry(id, new PostJournalEntryCommand({ id, ...command })),
    onSuccess: (_data, variables) => {
      queryClient.invalidateQueries({ queryKey: ['journalEntries'] });
      queryClient.invalidateQueries({ queryKey: ['journalEntry', variables.id] });
    },
    onError: handleLifecycleError,
  });
}

export function useReverseJournalEntry() {
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: ({ id, command }: { id: number; command: ReverseJournalEntryCommandData }) =>
      client.journalEntries_ReverseJournalEntry(id, new ReverseJournalEntryCommand({ id, ...command })),
    onSuccess: (_data, variables) => {
      queryClient.invalidateQueries({ queryKey: ['journalEntries'] });
      queryClient.invalidateQueries({ queryKey: ['journalEntry', variables.id] });
    },
    onError: handleLifecycleError,
  });
}

export function useCancelJournalEntry() {
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: ({ id, command }: { id: number; command?: CancelJournalEntryCommandData }) =>
      client.journalEntries_CancelJournalEntry(id, new CancelJournalEntryCommand({ id, ...command })),
    onSuccess: (_data, variables) => {
      queryClient.invalidateQueries({ queryKey: ['journalEntries'] });
      queryClient.invalidateQueries({ queryKey: ['journalEntry', variables.id] });
    },
    onError: handleLifecycleError,
  });
}
