import { useState, type FormEvent } from 'react';
import type { User } from 'firebase/auth';
import { useAuth } from '../lib/auth';
import { signInWithGoogle, signInWithPassword } from '../lib/firebase';
import { ErrorBanner, ThemeToggle } from '../lib/ui';

export function LoginPage() {
  const { login } = useAuth();
  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');
  const [error, setError] = useState<unknown>(null);
  const [busy, setBusy] = useState<'password' | 'google' | null>(null);

  const run = async (which: 'password' | 'google', signIn: () => Promise<User>) => {
    setBusy(which);
    setError(null);
    try {
      await login(await signIn());
    } catch (err) {
      const code = (err as { code?: string }).code;
      if (code !== 'auth/popup-closed-by-user' && code !== 'auth/cancelled-popup-request') setError(err);
    } finally {
      setBusy(null);
    }
  };

  const submit = (e: FormEvent) => {
    e.preventDefault();
    void run('password', () => signInWithPassword(email.trim(), password));
  };

  return (
    <main className="login">
      <ThemeToggle className="login-theme" />
      <form className="card login-card" onSubmit={submit}>
        <img src="/favicon.svg" alt="" width={48} height={48} />
        <h1>FindBack moderation desk</h1>
        <p className="muted">Administrator accounts only. Every action here is recorded in the audit log.</p>
        <ErrorBanner error={error} />
        <label>
          Email
          <input type="email" autoComplete="username" value={email} onChange={(e) => setEmail(e.target.value)} required />
        </label>
        <label>
          Password
          <input type="password" autoComplete="current-password" value={password} onChange={(e) => setPassword(e.target.value)} required />
        </label>
        <button className="btn btn-primary" type="submit" disabled={busy !== null}>
          {busy === 'password' ? 'Signing in…' : 'Sign in'}
        </button>
        <button className="btn" type="button" disabled={busy !== null} onClick={() => void run('google', signInWithGoogle)}>
          {busy === 'google' ? 'Waiting for Google…' : 'Sign in with Google'}
        </button>
        <p className="muted small">Sign-in goes through Firebase. Forgot the password? Use “Forgot your password?” on the FindBack web app.</p>
      </form>
    </main>
  );
}
