import { createContext, useCallback, useContext, useEffect, useMemo, useState, type ReactNode } from 'react';
import { useQueryClient } from '@tanstack/react-query';
import type { AuthResult, UserProfile } from '@shared/api-types';
import { refreshSession, session } from './api';
import { authApi } from './endpoints';

type Status = 'restoring' | 'signedOut' | 'signedIn';

interface AuthState {
  status: Status;
  user: UserProfile | null;
  signIn: (r: AuthResult) => void;
  signOut: (allDevices?: boolean) => Promise<void>;
  setUser: (u: UserProfile) => void;
  forget: () => void;
}

const Ctx = createContext<AuthState | null>(null);

export function AuthProvider({ children }: { children: ReactNode }) {
  const qc = useQueryClient();
  const [status, setStatus] = useState<Status>('restoring');
  const [user, setUser] = useState<UserProfile | null>(null);

  const forget = useCallback(() => {
    session.clear();
    // Also drop the in-memory Firebase user, if this tab loaded the sign-in pages at all.
    void import('./firebase').then((m) => m.firebaseSignOut()).catch(() => undefined);
    qc.clear();
    setUser(null);
    setStatus('signedOut');
  }, [qc]);

  useEffect(() => {
    session.onEnded(forget);
    refreshSession()
      .then((r) => {
        if (r) {
          setUser(r.user);
          setStatus('signedIn');
        } else setStatus('signedOut');
      })
      .catch(() => setStatus('signedOut'));
  }, [forget]);

  const signIn = useCallback((r: AuthResult) => {
    session.set(r);
    setUser(r.user);
    setStatus('signedIn');
  }, []);

  const signOut = useCallback(async (allDevices = false) => {
    await authApi.logout(allDevices).catch(() => undefined);
    forget();
  }, [forget]);

  const value = useMemo(() => ({ status, user, signIn, signOut, setUser, forget }), [status, user, signIn, signOut, forget]);
  return <Ctx.Provider value={value}>{children}</Ctx.Provider>;
}

export function useAuth(): AuthState {
  const c = useContext(Ctx);
  if (!c) throw new Error('useAuth outside AuthProvider');
  return c;
}
