import type {
  UserDto,
  UserDetailDto,
  EffectivePermissionDto,
  UserSessionDto,
  AuditEntryDto,
  CreateUserCommand,
  UpdateUserCommand,
  SetUserRoleCommand,
  AssignUserPermissionCommand,
} from './types';
import { api } from '@/shared/api';

const BASE = '/api/Users';

function qs(params?: Record<string, unknown>): { params?: Record<string, unknown> } | undefined {
  if (!params) return undefined;
  const filtered = Object.fromEntries(
    Object.entries(params).filter(([, v]) => v !== undefined && v !== null && v !== '')
  );
  return Object.keys(filtered).length > 0 ? { params: filtered } : undefined;
}

// Users — CRUD
export const usersClient = {
  async list(params?: { search?: string; status?: string; departmentId?: number; page?: number; pageSize?: number }): Promise<UserDto[]> {
    return api.get<UserDto[]>(BASE, qs({
      search: params?.search,
      status: params?.status,
      departmentId: params?.departmentId,
      page: params?.page,
      pageSize: params?.pageSize,
    }));
  },

  async getById(id: number): Promise<UserDetailDto> {
    return api.get<UserDetailDto>(`${BASE}/${id}`);
  },

  async create(data: CreateUserCommand): Promise<number> {
    return api.post<number>(BASE, data);
  },

  async update(data: UpdateUserCommand): Promise<void> {
    await api.put(`${BASE}/${data.id}`, data);
  },
};

// Users — Lifecycle
export const usersLifecycleClient = {
  async deactivate(id: number): Promise<void> {
    await api.post(`${BASE}/${id}/deactivate`);
  },

  async reactivate(id: number): Promise<void> {
    await api.post(`${BASE}/${id}/reactivate`);
  },

  async resetFailedLoginAttempts(id: number): Promise<void> {
    await api.post(`${BASE}/${id}/reset-failed-login-attempts`);
  },
};

// Users — Role (single)
export const usersRoleClient = {
  async set(userId: number, data: SetUserRoleCommand): Promise<void> {
    await api.put(`${BASE}/${userId}/role`, { ...data, userId });
  },
};

// Users — Permissions
export const usersPermissionsClient = {
  async list(userId: number): Promise<EffectivePermissionDto[]> {
    return api.get<EffectivePermissionDto[]>(`${BASE}/${userId}/permissions`);
  },

  async assign(userId: number, data: AssignUserPermissionCommand): Promise<void> {
    await api.post(`${BASE}/${userId}/permissions`, { ...data, userId });
  },

  async remove(userId: number, permissionId: number): Promise<void> {
    await api.delete(`${BASE}/${userId}/permissions/${permissionId}`);
  },
};

// Users — Sessions
export const usersSessionsClient = {
  async list(userId: number): Promise<UserSessionDto[]> {
    return api.get<UserSessionDto[]>(`${BASE}/${userId}/sessions`);
  },

  async create(userId: number, deviceFingerprint?: string): Promise<number> {
    return api.post<number>(`${BASE}/${userId}/sessions`, { deviceFingerprint });
  },

  async createCurrent(deviceFingerprint?: string): Promise<number> {
    return api.post<number>(`${BASE}/sessions`, { deviceFingerprint });
  },

  async revoke(userId: number, sessionId: number): Promise<void> {
    await api.post(`${BASE}/${userId}/sessions/${sessionId}/revoke`);
  },

  async revokeAll(userId: number): Promise<void> {
    await api.post(`${BASE}/${userId}/sessions/revoke-all`);
  },
};

// Users — Audit (entity-change history)
export const usersAuditClient = {
  async list(userId: number): Promise<AuditEntryDto[]> {
    return api.get<AuditEntryDto[]>(`${BASE}/${userId}/audit`);
  },
};
