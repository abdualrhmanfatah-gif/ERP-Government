import { createContext, useContext, useState, useCallback, type ReactNode } from 'react';
import {
  setToken, removeToken,
  setAuthUser, isAuthenticated as checkTokenValid,
} from '../utils/auth-token';
import { apiFetch } from '../api/http';

interface AuthContextValue {
  isAuthenticated: boolean;
  isLoading: boolean;
  login: (email: string, password: string) => Promise<void>;
  register: (email: string, password: string) => Promise<void>;
  logout: () => Promise<void>;
  clearAuth: () => void;
}

const AuthContext = createContext<AuthContextValue | null>(null);

export function AuthProvider({ children }: { children: ReactNode }) {
  const [isAuthenticated, setIsAuthenticated] = useState(() => checkTokenValid());
  const [isLoading] = useState(() => false);

  const clearAuth = useCallback(() => {
    removeToken();
    setIsAuthenticated(false);
  }, []);

  const login = async (email: string, password: string) => {
    const res = await fetch('/api/Users/login', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json', Accept: 'application/json' },
      body: JSON.stringify({ email, password }),
    });

    const contentType = res.headers.get('content-type') ?? '';
    const isJson = contentType.includes('application/json');
    const text = await res.text();
    let body: { error?: string; token?: string; userId?: number; role?: string } | undefined;
    if (isJson && text) {
      try {
        body = JSON.parse(text) as { error?: string; token?: string; userId?: number; role?: string };
      } catch {
        body = undefined;
      }
    }

    if (!res.ok) {
      throw new Error(body?.error || `Login failed (${res.status})`);
    }

    if (!body?.token || typeof body.userId !== 'number' || typeof body.role !== 'string') {
      throw new Error('استجابة غير متوقعة من الخادم (ليست JSON). تأكد من تشغيل الـ API.');
    }

    setToken(body.token);
    setAuthUser({ userId: body.userId, role: body.role });
    setIsAuthenticated(true);
  };

  const logout = async () => {
    try {
      await apiFetch('/api/Users/logout', { method: 'POST' });
    } catch {
      // ignore — token is cleared regardless
    }
    clearAuth();
  };

  const register = async (_email: string, _password: string) => {
    throw new Error('Registration is not supported. Contact your administrator.');
  };

  return (
    <AuthContext.Provider value={{ isAuthenticated, isLoading, login, register, logout, clearAuth }}>
      {children}
    </AuthContext.Provider>
  );
}

export function useAuth(): AuthContextValue {
  const ctx = useContext(AuthContext);
  if (!ctx) throw new Error('useAuth must be used within AuthProvider');
  return ctx;
}
