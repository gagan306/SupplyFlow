import { createContext, useCallback, useContext, useEffect, useState, type ReactNode } from 'react';
import { apiRequest, setActiveContextHeaders } from '@/shared/api/httpClient';
import type { AuthSession, SystemInfo } from './types';

interface AuthContextValue {
  session: AuthSession | null;
  systemInfo: SystemInfo | null;
  isLoading: boolean;
  login: (email: string, password: string) => Promise<void>;
  logout: () => Promise<void>;
  refreshSession: () => Promise<void>;
  switchUnitContext: (orgId: number | null, unitId: number | null) => Promise<void>;
  hasPermission: (permission?: string) => boolean;
  isModuleEnabled: (moduleKey: string) => boolean;
}

const AuthContext = createContext<AuthContextValue | null>(null);

export function AuthProvider({ children }: { children: ReactNode }) {
  const [session, setSession] = useState<AuthSession | null>(null);
  const [systemInfo, setSystemInfo] = useState<SystemInfo | null>(null);
  const [isLoading, setIsLoading] = useState(true);

  const loadBootstrap = useCallback(async () => {
    setIsLoading(true);
    try {
      const info = await apiRequest<SystemInfo>('/api/v1/system/info');
      setSystemInfo(info);
    } catch {
      // ignore info failure
    }

    try {
      const me = await apiRequest<AuthSession>('/api/v1/auth/me');
      setSession(me);
    } catch {
      setSession(null);
    } finally {
      setIsLoading(false);
    }
  }, []);

  useEffect(() => {
    void loadBootstrap();
  }, [loadBootstrap]);

  const login = useCallback(async (email: string, password: string) => {
    setActiveContextHeaders(null, null);
    const data = await apiRequest<AuthSession>('/api/v1/auth/login', {
      method: 'POST',
      body: JSON.stringify({ email, password }),
    });
    setSession(data);
  }, []);

  const logout = useCallback(async () => {
    try {
      await apiRequest<void>('/api/v1/auth/logout', { method: 'POST' });
    } finally {
      setActiveContextHeaders(null, null);
      setSession(null);
    }
  }, []);

  const refreshSession = useCallback(async () => {
    const me = await apiRequest<AuthSession>('/api/v1/auth/me');
    setSession(me);
  }, []);

  const switchUnitContext = useCallback(async (orgId: number | null, unitId: number | null) => {
    setActiveContextHeaders(orgId, unitId);
    const me = await apiRequest<AuthSession>('/api/v1/auth/me');
    setSession(me);
  }, []);

  const hasPermission = useCallback(
    (permission?: string) => {
      if (!permission) return true;
      if (!session) return false;
      return session.permissions.includes(permission);
    },
    [session]
  );

  const isModuleEnabled = useCallback(
    (moduleKey: string) => {
      if (!systemInfo) return true;
      const found = systemInfo.modules.find(
        (m) => m.name.toLowerCase() === moduleKey.toLowerCase()
      );
      return found ? found.enabled : true;
    },
    [systemInfo]
  );

  return (
    <AuthContext.Provider
      value={{
        session,
        systemInfo,
        isLoading,
        login,
        logout,
        refreshSession,
        switchUnitContext,
        hasPermission,
        isModuleEnabled,
      }}
    >
      {children}
    </AuthContext.Provider>
  );
}

export function useAuth() {
  const ctx = useContext(AuthContext);
  if (!ctx) {
    throw new Error('useAuth must be used inside AuthProvider');
  }
  return ctx;
}
