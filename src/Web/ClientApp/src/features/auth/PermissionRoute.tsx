import { type ReactNode } from 'react';
import { Navigate, useLocation } from 'react-router-dom';
import { useAuth } from '../../shared/hooks/useAuth';
import { usePermission } from '../../shared/hooks/usePermission';
import { Loading } from '@/components/ui/Loading';
import { AccessDenied } from './AccessDenied';

interface PermissionRouteProps {
  permission: string;
  children: ReactNode;
}

/**
 * Centralized route guard for routes that declare `requiredPermission`.
 * Unauthenticated users are redirected to login with a return path; authenticated
 * users without the permission see an access-denied state (no redirect loop).
 */
export function PermissionRoute({ permission, children }: PermissionRouteProps) {
  const { isAuthenticated, isLoading: authLoading } = useAuth();
  const { hasPermission, isLoading, isError } = usePermission(permission);
  const location = useLocation();

  if (authLoading || isLoading) {
    return <Loading fullPage />;
  }

  if (!isAuthenticated) {
    return (
      <Navigate
        to="/login"
        state={{ returnUrl: location.pathname }}
        replace
      />
    );
  }

  if (isError) {
    return <AccessDenied message="تعذر التحقق من الصلاحيات. يرجى إعادة المحاولة." />;
  }

  if (!hasPermission) {
    return <AccessDenied />;
  }

  return <>{children}</>;
}
