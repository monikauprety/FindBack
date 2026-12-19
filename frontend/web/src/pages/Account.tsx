import { useState } from 'react';
import { useForm } from 'react-hook-form';
import { zodResolver } from '@hookform/resolvers/zod';
import { z } from 'zod';
import type { User } from 'firebase/auth';
import { API_BASE_URL, errorText } from '../lib/api';
import { useAuth } from '../lib/auth';
import { accountApi } from '../lib/endpoints';
import { formatDate } from '../lib/format';
import { profileSchema } from '../lib/validation';
import { sendPasswordReset } from '../lib/firebase';
import { SignInPanel } from './Auth';
import { Button, FormAlert, Notice, TextInput, useTitle } from '../components/ui';
import { Icon } from '../components/Icon';

export function AccountPage() {
  useTitle('Account');
  const { user } = useAuth();
  if (!user) return null;
  return (
    <div className="stack" style={{ maxWidth: 760 }}>
      <h1>Account</h1>
      <p className="mono small muted">Member since {formatDate(user.createdAt)} · {user.email}</p>
      <ProfileForm />
      <PasswordForm />
      <Sessions />
      <DeleteAccount />
    </div>
  );
}

function ProfileForm() {
  const { user, setUser } = useAuth();
  const [msg, setMsg] = useState<{ ok: boolean; text: string } | null>(null);
  const { register, handleSubmit, formState: { errors, isSubmitting } } = useForm<z.infer<typeof profileSchema>>({
    resolver: zodResolver(profileSchema),
    defaultValues: { fullName: user?.fullName ?? '', phoneNumber: user?.phoneNumber ?? '' },
  });
  const submit = handleSubmit(async (v) => {
    try {
      setUser(await accountApi.update(v.fullName.trim(), v.phoneNumber.trim()));
      setMsg({ ok: true, text: 'Saved.' });
    } catch (e) {
      setMsg({ ok: false, text: errorText(e) });
    }
  });
  return (
    <form className="sheet stack" onSubmit={submit} noValidate>
      <h2>Your details</h2>
      <p className="small muted">Never shown on listings. Shared with one other person only after a claim between you is accepted.</p>
      {msg ? <Notice tone={msg.ok ? 'ok' : 'bad'}>{msg.text}</Notice> : null}
      <div className="form-grid">
        <TextInput id="fullName" label="Name" autoComplete="name" error={errors.fullName?.message} {...register('fullName')} />
        <TextInput id="phoneNumber" label="Phone number" type="tel" autoComplete="tel" error={errors.phoneNumber?.message} {...register('phoneNumber')} />
      </div>
      <p className="small muted">Changing the email address is not available yet.</p>
      <div><Button type="submit" busy={isSubmitting}>Save</Button></div>
    </form>
  );
}

/** Passwords live in Firebase: FindBack can only ask Firebase to email a link for choosing a new one. */
function PasswordForm() {
  const { user } = useAuth();
  const [msg, setMsg] = useState<{ ok: boolean; text: string } | null>(null);
  const [busy, setBusy] = useState(false);
  const send = async () => {
    if (!user) return;
    setBusy(true);
    setMsg(null);
    try {
      await sendPasswordReset(user.email);
      setMsg({ ok: true, text: `We emailed a link to ${user.email}. Open it to choose a new password.` });
    } catch (e) {
      setMsg({ ok: false, text: errorText(e) });
    } finally {
      setBusy(false);
    }
  };
  return (
    <div className="sheet stack">
      <h2>Password</h2>
      <p className="small muted">Sign-in is handled by Google Firebase. If you sign in with an email and password, we can email you a link to choose a new one. It also lets you add a password if you only use Google, Facebook or your phone.</p>
      {msg ? <Notice tone={msg.ok ? 'ok' : 'bad'}>{msg.text}</Notice> : null}
      <div><Button type="button" variant="outline" busy={busy} onClick={() => void send()}>Email me a password link</Button></div>
    </div>
  );
}

function Sessions() {
  const { signOut } = useAuth();
  return (
    <div className="sheet stack">
      <h2>Signing out</h2>
      <div className="row">
        <Button variant="outline" onClick={() => void signOut(false)}><Icon name="logout" size={18} />Sign out here</Button>
        <Button variant="outline" onClick={() => { if (window.confirm('Sign out on every device, including the app?')) void signOut(true); }}>Sign out everywhere</Button>
      </div>
    </div>
  );
}

/**
 * Deleting needs a fresh sign-in, so someone at an unlocked computer cannot do it. The API checks that the Firebase
 * sign-in is this account's and only minutes old; the Firebase user is then deleted too.
 */
function DeleteAccount() {
  const { forget } = useAuth();
  const [sure, setSure] = useState(false);
  const [confirming, setConfirming] = useState(false);
  const [error, setError] = useState<unknown>(null);

  const deleteWith = async (firebaseUser: User) => {
    setError(null);
    try {
      await accountApi.remove(await firebaseUser.getIdToken(true));
      await firebaseUser.delete().catch(() => undefined); // the FindBack account is gone either way
      forget();
    } catch (e) {
      setError(e);
    }
  };

  return (
    <div className="sheet stack" style={{ borderColor: 'var(--lost)' }}>
      <h2>Delete account</h2>
      <ul className="small">
        <li>Your name, email and phone number are removed, and your sign-in is deleted.</li>
        <li>Your reports, their photos and private details are deleted. Open claims are closed.</li>
        <li>Internal security records keep only an ID, an action and a time. Backups expire on their normal schedule.</li>
      </ul>
      <label className="checkline"><input type="checkbox" checked={sure} onChange={(e) => setSure(e.target.checked)} /><span>I understand this cannot be undone.</span></label>
      {!confirming ? (
        <div className="row">
          <Button type="button" variant="danger" disabled={!sure} onClick={() => setConfirming(true)}>Delete my account</Button>
          <a href={`${API_BASE_URL}/account-deletion`} className="small">Cannot sign in? Request deletion by email</a>
        </div>
      ) : (
        <div className="stack">
          <p><strong>Sign in once more to confirm it is you.</strong> The account is deleted as soon as you do.</p>
          <FormAlert error={error} kept={false} />
          <SignInPanel onUser={deleteWith} submitLabel="Confirm and delete" showForgot={false} />
          <div><Button type="button" variant="plain" onClick={() => setConfirming(false)}>Keep my account</Button></div>
        </div>
      )}
    </div>
  );
}
