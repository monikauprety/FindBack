import { createContext, useCallback, useContext, useEffect, useMemo, useState, type ReactNode } from 'react';
import type { User } from 'firebase/auth';
import type { AuthResult, UserProfile } from '@shared/api-types';
import { api, API_BASE_URL, ApiError, botCheckHeader, session, tryRefresh } from './api';
import { firebaseSignOut } from './firebase';

interface AuthState {
  user: UserProfile | null;
  restoring: boolean;
  /** Exchanges a Firebase sign-in for a console session; refuses accounts without the Admin role. */
  login: (firebaseUser: User) => Promise<void>;
  logout: () => Promise<void>;
}

const AuthContext = createContext<AuthState | null>(null);

export function AuthProvider({ children }: { children: ReactNode }) {
  const [user, setUser] = useState<UserProfile | null>(null);
  const [restoring, setRestoring] = useState(true);

  useEffect(() => {
    session.onEnded(() => {
      session.clear();
      setUser(null);
    });
    tryRefresh()
      .then((r) => setUser(r && r.user.roles.includes('Admin') ? r.user : null))
      .finally(() => setRestoring(false));
  }, []);

  const login = useCallback(async (firebaseUser: User) => {
    const idToken = await firebaseUser.getIdToken(true);
    let result: AuthResult;
    try {
      result = await api<AuthResult>('/api/auth/firebase', { method: 'POST', json: { idToken }, headers: await botCheckHeader() }, false);
    } catch (e) {
      // A Firebase user with no FindBack account, or one whose email is unconfirmed, is not an administrator either.
      if (e instanceof ApiError && (e.problem.code === 'registration_required' || e.problem.code === 'email_required'))
        throw new ApiError(403, { title: 'This account does not have administrator access.' });
      if (e instanceof ApiError && e.problem.code === 'email_not_verified')
        throw new ApiError(403, { title: 'Confirm this email address first (use the FindBack web app), then sign in here.' });
      throw e;
    } finally {
      void firebaseSignOut();
    }
    if (!result.user.roles.includes('Admin')) {
      // Do not keep a non-admin session in the console: revoke it immediately (the API would refuse admin calls anyway).
      await fetch(`${API_BASE_URL}/api/auth/logout`, {
        method: 'POST',
        credentials: 'include',
        headers: { 'Content-Type': 'application/json', 'X-FindBack-Client': 'admin', Authorization: `Bearer ${result.accessToken}` },
        body: '{}',
      }).catch(() => undefined);
      throw new ApiError(403, { title: 'This account does not have administrator access.' });
    }
    session.set(result);
    setUser(result.user);
  }, []);

  const logout = useCallback(async () => {
    try {
      await api('/api/auth/logout', { method: 'POST', json: {} }, false);
    } catch {
      /* best effort */
    }
    session.clear();
    setUser(null);
  }, []);

  const value = useMemo(() => ({ user, restoring, login, logout }), [user, restoring, login, logout]);
  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>;
}

export function useAuth(): AuthState {
  const ctx = useContext(AuthContext);
  if (!ctx) throw new Error('useAuth must be used inside AuthProvider');
  return ctx;
}
