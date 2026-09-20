import { useMemo } from 'react';
import { moduleGroups, type ModuleGroup } from './navigation';
import { useEffectivePermissions } from '@/shared/hooks/usePermission';

/**
 * Pure filtering rule shared by the sidebar and the top navigation: items
 * without a permission are always visible; items with a permission require a
 * granted code; groups with no remaining items are hidden entirely.
 */
export function filterNavigation(
  groups: ModuleGroup[],
  grantedCodes: ReadonlySet<string>,
): ModuleGroup[] {
  return groups
    .map((group) => ({
      ...group,
      items: group.items.filter((item) => !item.permission || grantedCodes.has(item.permission)),
    }))
    .filter((group) => group.items.length > 0);
}

/**
 * Permission-filtered navigation. While permissions are loading the filtered
 * list is empty, so no unauthorized items flash in the UI.
 */
export function useVisibleNavigation(): { groups: ModuleGroup[]; isLoading: boolean } {
  const { permissions, isLoading } = useEffectivePermissions();

  const groups = useMemo(() => {
    const granted = new Set(
      permissions.filter((permission) => permission.isGranted).map((permission) => permission.code),
    );
    return filterNavigation(moduleGroups, granted);
  }, [permissions]);

  return { groups, isLoading };
}
