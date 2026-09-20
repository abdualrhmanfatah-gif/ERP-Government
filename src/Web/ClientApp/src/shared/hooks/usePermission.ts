import { useQuery } from '@tanstack/react-query';
import { getAuthUser } from '../utils/auth-token';
import { apiFetch } from '@/shared/api/http';

export interface UsePermissionResult {
  hasPermission: boolean;
  isLoading: boolean;
  isError: boolean;
}

export interface EffectivePermissionDto {
  permissionId: number;
  code: string;
  name: string;
  source: string;
  isGranted: boolean;
  reason?: string;
}

async function fetchUserPermissions(userId: number): Promise<EffectivePermissionDto[]> {
  const response = await apiFetch(`/api/Users/${userId}/permissions`);

  if (!response.ok) {
    throw new Error('Failed to fetch permissions');
  }

  return response.json();
}

/**
 * Single source of the effective-permission query. Every consumer shares the
 * same React Query cache entry, so route guards and navigation filtering never
 * trigger duplicate permission requests.
 */
export function useEffectivePermissions(): {
  permissions: EffectivePermissionDto[];
  isLoading: boolean;
  isError: boolean;
} {
  const authUser = getAuthUser();
  const userId = authUser?.userId;

  const { data: permissions = [], isLoading, isError } = useQuery({
    queryKey: ['user-permissions', userId],
    queryFn: () => fetchUserPermissions(userId!),
    enabled: !!userId,
    staleTime: 5 * 60 * 1000, // 5 minutes
  });

  return { permissions, isLoading, isError };
}

/**
 * Permission hook — fetches real permissions from backend API.
 *
 * @param policy - Permission policy string (e.g., 'Currencies.Create')
 * @returns { hasPermission, isLoading, isError }
 */
export function usePermission(policy?: string): UsePermissionResult {
  const { permissions, isLoading, isError } = useEffectivePermissions();

  if (!policy) {
    return { hasPermission: true, isLoading, isError };
  }

  const hasPermission = permissions.some((p) => p.code === policy && p.isGranted);

  return { hasPermission, isLoading, isError };
}
