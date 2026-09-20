import { BankAccountsClient } from '../../../../web-api-client';
import { apiFetchFn } from '@/shared/api/http';

const client = new BankAccountsClient(undefined, apiFetchFn);

export const bankAccountsClient = {
  list: () => client.bankAccountsAll(),
  getById: (id: number) => client.bankAccountsGET(id),
  create: (cmd: unknown) => client.bankAccountsPOST(cmd as never),
  update: (id: number, cmd: unknown) => client.bankAccountsPUT(id, cmd as never),
  activate: (id: number, cmd: unknown) => client.activatePOST3(id, cmd as never),
  deactivate: (id: number, cmd: unknown) => client.deactivatePOST5(id, cmd as never),
};
