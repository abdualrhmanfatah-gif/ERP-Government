import type {
  SecurityRoleDto,
  SecurityPermissionDto,
  RolePermissionDto,
  UserPermissionDto,
  CreateRoleCommand,
  UpdateRoleCommand,
  AssignRolePermissionCommand,
  AssignUserPermissionCommand,
} from './types';
import { api } from '@/shared/api';

const BASE_ROLES = '/api/Roles';
const BASE_USERS = '/api/Users';

// Roles
export const rolesClient = {
  async list(): Promise<SecurityRoleDto[]> {
    return api.get<SecurityRoleDto[]>(BASE_ROLES);
  },

  async getById(id: number): Promise<SecurityRoleDto> {
    return api.get<SecurityRoleDto>(`${BASE_ROLES}/${id}`);
  },

  async create(data: CreateRoleCommand): Promise<void> {
    await api.post(BASE_ROLES, data);
  },

  async update(data: UpdateRoleCommand): Promise<void> {
    await api.put(`${BASE_ROLES}/${data.id}`, data);
  },

  async delete(id: number): Promise<void> {
    await api.delete(`${BASE_ROLES}/${id}`);
  },
};

// RolePermissions
export const rolePermissionsClient = {
  async list(roleId: number): Promise<RolePermissionDto[]> {
    return api.get<RolePermissionDto[]>(`${BASE_ROLES}/${roleId}/permissions`);
  },

  async assign(data: AssignRolePermissionCommand): Promise<void> {
    await api.post(`${BASE_ROLES}/${data.roleId}/permissions`, data);
  },

  async remove(roleId: number, permissionId: number): Promise<void> {
    await api.delete(`${BASE_ROLES}/${roleId}/permissions/${permissionId}`);
  },
};

// Permissions (read-only)
export const permissionsClient = {
  async list(): Promise<SecurityPermissionDto[]> {
    return api.get<SecurityPermissionDto[]>('/api/Permissions');
  },
};

// UserPermissions
export const userPermissionsClient = {
  async list(userId: number): Promise<UserPermissionDto[]> {
    return api.get<UserPermissionDto[]>(`${BASE_USERS}/${userId}/permissions`);
  },

  async assign(data: AssignUserPermissionCommand & { userId: number }): Promise<void> {
    await api.post(`${BASE_USERS}/${data.userId}/permissions`, {
      permissionId: data.permissionId,
      isGranted: data.isGranted,
      effectiveFrom: data.effectiveFrom,
      effectiveTo: data.effectiveTo,
      reason: data.reason,
    });
  },

  async remove(userId: number, permissionId: number): Promise<void> {
    await api.delete(`${BASE_USERS}/${userId}/permissions/${permissionId}`);
  },
};
