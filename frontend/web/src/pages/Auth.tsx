import { useRef, useState, type ReactNode } from 'react';
import { Link, useLocation, useNavigate, useSearchParams } from 'react-router-dom';
import { useForm } from 'react-hook-form';
import { zodResolver } from '@hookform/resolvers/zod';
import { useQuery } from '@tanstack/react-query';
import { z } from 'zod';
import type { User } from 'firebase/auth';
import { ApiError, firebaseCode } from '../lib/api';
import { useAuth } from '../lib/auth';
import { authApi, type RegistrationDetails } from '../lib/endpoints';
import {
  addEmail, createPasswordUser, currentFirebaseUser, freshIdToken, pendingRegistration, resendVerification, sendPasswordReset,
  sendPhoneCode, signInWithFacebook, signInWithGoogle, signInWithPassword, type SendPhoneCode,
} from '../lib/firebase';
import { emailOnlySchema, finishSchema, phoneSignInSchema, registerSchema, signInSchema, smsCodeSchema } from '../lib/validation';
import { Button, FormAlert, Notice, Steps, TextInput, useTitle } from '../components/ui';
import { Icon } from '../components/Icon';
import { safeNext } from '../components/Layout';

const BOT_CHECK_NOTE = 'runs a short automatic check that you are not a bot. It needs no clicks and sets no tracking cookies.';

type Stage = 'checking' | 'sending' | null;

/**
 * Runs a submit handler at most once at a time. react-hook-form disables nothing by itself, so a fast double click or
 * Enter key repeat could otherwise send the same sign-up twice.
 */
function useSingleFlight() {
  const busy = useRef(false);
  return async (fn: () => Promise<void>) => {
    if (busy.current) return;
    busy.current = true;
    try {
      await fn();
    } finally {
      busy.current = false;
    }
  };
}

/** Two-column frame for the account pages: the form, and a short "what happens" panel beside or below it. */
function AuthShell({ children, aside }: { children: ReactNode; aside?: ReactNode }) {
  return (
    <div className="auth-shell">
      <div className="auth-main">{children}</div>
      {aside ? <aside className="auth-aside">{aside}</aside> : null}
    </div>
  );
}

function PrivacyAside() {
  return (
    <div className="aside-note">
      <h2>Who sees your details</h2>
      <p>Your email and phone number are never shown on a listing. They go to one person only: the other side of a claim that has been accepted.</p>
      <p>FindBack does not track your location, and location data inside photos is removed when they are uploaded. You can delete your reports and your account at any time.</p>
      <p>Sign-in itself is handled by Google Firebase. FindBack never sees your Google or Facebook password.</p>
      <p className="small"><Link to="/privacy">Privacy in short</Link> · <Link to="/how-it-works">How FindBack works</Link></p>
    </div>
  );
}

const stageLabel = (stage: Stage, idle: string, sending: string) =>
  stage === 'checking' ? 'Running the security check' : stage === 'sending' ? sending : idle;

/** Where the visitor was heading before being asked to sign in, carried through every step of the flow. */
function useNext() {
  const [params] = useSearchParams();
  const location = useLocation();
  const next = safeNext(params.get('next')) ?? safeNext((location.state as { from?: string } | null)?.from);
  return { next, nextQs: next ? `?next=${encodeURIComponent(next)}` : '' };
}

/**
 * Hands a Firebase sign-in to the API, which answers with the FindBack session, or says what is still missing:
 * a confirmed email address, or (on a first sign-in) the account details.
 */
function useCompleteSignIn() {
  const { signIn } = useAuth();
  const navigate = useNavigate();
  const { next, nextQs } = useNext();
  const [stage, setStage] = useState<Stage>(null);

  const complete = async (user: User, registration?: RegistrationDetails) => {
    try {
      const idToken = await freshIdToken(user);
      signIn(await authApi.firebase(idToken, registration ?? pendingRegistration.get() ?? undefined, setStage));
      pendingRegistration.set(null);
      navigate(next ?? '/desk', { replace: true });
    } catch (e) {
      if (e instanceof ApiError && e.code === 'registration_required') return navigate(`/finish${nextQs}`);
      if (e instanceof ApiError && e.code === 'email_required') return navigate(`/add-email${nextQs}`);
      if (e instanceof ApiError && e.code === 'email_not_verified') {
        await resendVerification(user).catch(() => undefined);
        return navigate(`/verify${nextQs}`);
      }
      throw e;
    } finally {
      setStage(null);
    }
  };
  return { complete, stage };
}

/** Google, Facebook and phone, as one row of buttons; phone opens its own two-step form underneath. */
function OtherMethods({ onUser, verb }: { onUser: (user: User) => Promise<void>; verb: string }) {
  const once = useSingleFlight();
  const [busy, setBusy] = useState<'google' | 'facebook' | null>(null);
  const [phoneOpen, setPhoneOpen] = useState(false);
  const [error, setError] = useState<unknown>(null);

  const popup = (which: 'google' | 'facebook') => once(async () => {
    setError(null);
    setBusy(which);
    try {
      await onUser(await (which === 'google' ? signInWithGoogle() : signInWithFacebook()));
    } catch (e) {
      // Closing the window is a choice, not a failure worth a red box.
      if (firebaseCode(e) !== 'auth/popup-closed-by-user' && firebaseCode(e) !== 'auth/cancelled-popup-request') setError(e);
    } finally {
      setBusy(null);
    }
  });

  return (
    <div className="stack">
      <p className="or-rule"><span>or {verb} with</span></p>
      <div className="method-row">
        <Button type="button" variant="outline" busy={busy === 'google'} disabled={busy !== null} onClick={() => void popup('google')}>Google</Button>
        <Button type="button" variant="outline" busy={busy === 'facebook'} disabled={busy !== null} onClick={() => void popup('facebook')}>Facebook</Button>
        <Button type="button" variant="outline" aria-expanded={phoneOpen} onClick={() => setPhoneOpen((v) => !v)}><Icon name="phone" size={18} />Phone number</Button>
      </div>
      <FormAlert error={error} kept={false} />
      {phoneOpen ? <PhoneForm onUser={onUser} /> : null}
    </div>
  );
}

/** A text message with a 6-digit code: to sign in, or with `send` to confirm a number for someone already signed in. */
export function PhoneForm({ onUser, send = sendPhoneCode, defaultNumber }: { onUser: (user: User) => Promise<void>; send?: SendPhoneCode; defaultNumber?: string }) {
  const once = useSingleFlight();
  const recaptchaHost = useRef<HTMLDivElement>(null);
  const [sent, setSent] = useState<{ number: string; confirm: (code: string) => Promise<User>; reset: () => void } | null>(null);
  const [error, setError] = useState<unknown>(null);
  const numberForm = useForm<z.infer<typeof phoneSignInSchema>>({ resolver: zodResolver(phoneSignInSchema), defaultValues: { phoneNumber: defaultNumber } });
  const codeForm = useForm<z.infer<typeof smsCodeSchema>>({ resolver: zodResolver(smsCodeSchema) });

  const sendCode = numberForm.handleSubmit(({ phoneNumber }) => once(async () => {
    setError(null);
    const e164 = phoneNumber.replace(/[^\d+]/g, '');
    try {
      setSent({ number: phoneNumber.trim(), ...(await send(e164, recaptchaHost.current!)) });
    } catch (e) {
      setError(e);
    }
  }));

  const confirm = codeForm.handleSubmit(({ code }) => once(async () => {
    setError(null);
    try {
      await onUser(await sent!.confirm(code.trim()));
    } catch (e) {
      setError(e);
    }
  }));

  const restart = () => {
    sent?.reset();
    setSent(null);
    setError(null);
    codeForm.reset();
  };

  return (
    <div className="sheet form-sheet stack">
      {sent ? (
        <form className="stack" onSubmit={confirm} noValidate>
          <p className="small">We texted a 6-digit code to <strong className="break">{sent.number}</strong>.</p>
          <TextInput id="sms-code" label="Code from the text message" inputMode="numeric" autoComplete="one-time-code" maxLength={6} className="mono code-input"
            error={codeForm.formState.errors.code?.message} {...codeForm.register('code')} />
          <FormAlert error={error} kept={false} />
          <div className="row">
            <Button type="submit" busy={codeForm.formState.isSubmitting}>Confirm</Button>
            <Button type="button" variant="plain" onClick={restart}>Use a different number</Button>
          </div>
        </form>
      ) : (
        <form className="stack" onSubmit={sendCode} noValidate>
          <TextInput id="phone-signin" label="Mobile number" type="tel" autoComplete="tel" inputMode="tel" hint="With the country code, for example +977 98XXXXXXXX. Standard SMS rates may apply."
            error={numberForm.formState.errors.phoneNumber?.message} {...numberForm.register('phoneNumber')} />
          <FormAlert error={error} kept={false} />
          <div><Button type="submit" busy={numberForm.formState.isSubmitting}>Text me a code</Button></div>
        </form>
      )}
      {/* Firebase's invisible reCAPTCHA for phone sign-in renders here. */}
      <div ref={recaptchaHost} />
    </div>
  );
}

/**
 * Every way to sign in, in one panel: the sign-in page uses it, and so does any action that must first confirm who
 * is at the keyboard (deleting the account).
 */
export function SignInPanel({ onUser, submitLabel = 'Sign in', showForgot = true }: { onUser: (user: User) => Promise<void>; submitLabel?: string; showForgot?: boolean }) {
  const once = useSingleFlight();
  const [error, setError] = useState<unknown>(null);
  const { register, handleSubmit, formState: { errors, isSubmitting }, getValues } = useForm<z.infer<typeof signInSchema>>({ resolver: zodResolver(signInSchema) });

  const submit = handleSubmit(({ email, password }) => once(async () => {
    setError(null);
    try {
      await onUser(await signInWithPassword(email.trim(), password));
    } catch (e) {
      setError(e);
    }
  }));

  return (
    <div className="stack">
      <form className="sheet form-sheet stack" onSubmit={submit} noValidate>
        <TextInput id="email" label="Email" type="email" autoComplete="email" error={errors.email?.message} {...register('email')} />
        <TextInput id="password" label="Password" type="password" autoComplete="current-password" error={errors.password?.message} {...register('password')} />
        <FormAlert error={error} onRetry={() => void submit()} retrying={isSubmitting} />
        <div className="row">
          <Button type="submit" busy={isSubmitting}>{submitLabel}</Button>
          {showForgot ? <Link to={`/forgot-password?email=${encodeURIComponent(getValues('email') ?? '')}`}>Forgot your password?</Link> : null}
        </div>
      </form>
      <OtherMethods onUser={onUser} verb="continue" />
    </div>
  );
}

export function SignInPage() {
  useTitle('Sign in');
  const { complete, stage } = useCompleteSignIn();
  const { nextQs } = useNext();
  return (
    <AuthShell aside={<PrivacyAside />}>
      <h1>Sign in to your desk</h1>
      <p className="lede-sm">Your reports, possible matches and claims are waiting where you left them.</p>
      {stage ? <Notice>{stageLabel(stage, '', 'Opening your desk')}…</Notice> : null}
      <SignInPanel onUser={complete} />
      <p className="small muted">Signing in {BOT_CHECK_NOTE}</p>
      <p className="auth-switch">New to FindBack? <Link to={`/register${nextQs}`}>Create a free account</Link></p>
    </AuthShell>
  );
}

/** Where the person is heading after confirming their email, in words for the progress bar. */
function nextStepLabel(next: string | null): string {
  if (next?.startsWith('/report/lost')) return 'Describe what you lost';
  if (next?.startsWith('/report/found')) return 'Describe what you found';
  if (next?.startsWith('/search')) return 'Search the register';
  return 'Open your desk';
}

export function RegisterPage() {
  useTitle('Create an account');
  const navigate = useNavigate();
  const { next, nextQs } = useNext();
  const consent = useQuery({ queryKey: ['consent'], queryFn: authApi.consent });
  const { complete } = useCompleteSignIn();
  const once = useSingleFlight();
  const [error, setError] = useState<unknown>(null);
  const [showPw, setShowPw] = useState(false);
  const { register, handleSubmit, setError: setFieldError, formState: { errors, isSubmitting } } = useForm<z.infer<typeof registerSchema>>({
    resolver: zodResolver(registerSchema),
    defaultValues: { acceptPrivacyNotice: false },
  });

  const submit = handleSubmit((v) => once(async () => {
    setError(null);
    try {
      // The consent version normally loads with the page; fetch it again if that failed (for example, the API was down).
      const consentData = consent.data ?? (await authApi.consent());
      await createPasswordUser(v.email.trim(), v.password, v.fullName.trim());
      // Sent to the API once the email is confirmed (the account is created then).
      pendingRegistration.set({
        fullName: v.fullName.trim(), phoneNumber: v.phoneNumber.trim(), acceptPrivacyNotice: v.acceptPrivacyNotice, consentVersion: consentData.version,
      });
      navigate(`/verify${nextQs}`);
    } catch (e) {
      if (firebaseCode(e) === 'auth/email-already-in-use') setFieldError('email', { message: 'This email already has an account.' });
      if (firebaseCode(e) === 'auth/weak-password' || firebaseCode(e) === 'auth/password-does-not-meet-requirements')
        setFieldError('password', { message: 'Choose a longer password: at least 10 characters, not all the same.' });
      setError(e);
    }
  }));

  const taken = firebaseCode(error) === 'auth/email-already-in-use';

  return (
    <AuthShell aside={<PrivacyAside />}>
      <Steps steps={['Your details', 'Confirm your email', nextStepLabel(next)]} current={1} />
      <h1>Create your account</h1>
      <p className="lede-sm">Free, and about a minute. Every field below is needed so the other person can reach you once a claim is accepted.</p>
      {consent.isError && !error ? <FormAlert error={consent.error} onRetry={() => void consent.refetch()} retrying={consent.isFetching} /> : null}
      <form className="sheet form-sheet stack" onSubmit={submit} noValidate>
        <fieldset className="group">
          <legend><span className="group-n">1</span>About you</legend>
          <TextInput id="fullName" label="Your name" autoComplete="name" hint="Shown only to someone whose claim you accept." error={errors.fullName?.message} {...register('fullName')} />
        </fieldset>

        <fieldset className="group">
          <legend><span className="group-n">2</span>How we reach you</legend>
          <TextInput id="email" label="Email" type="email" autoComplete="email" inputMode="email" hint="We email a link here to confirm it is yours." error={errors.email?.message} {...register('email')} />
          <TextInput id="phoneNumber" label="Phone number" type="tel" autoComplete="tel" inputMode="tel" hint="Include the country code if you have one, for example +977." error={errors.phoneNumber?.message} {...register('phoneNumber')} />
          <p className="private-note"><Icon name="shield" size={16} />Neither appears on a listing. They are shared with one person only, after a claim between you is accepted.</p>
        </fieldset>

        <fieldset className="group">
          <legend><span className="group-n">3</span>Choose a password</legend>
          <TextInput id="password" label="Password" type={showPw ? 'text' : 'password'} autoComplete="new-password" hint="At least 10 characters, not all the same. A short phrase works well." error={errors.password?.message} {...register('password')} />
          <TextInput id="confirmPassword" label="Password again" type={showPw ? 'text' : 'password'} autoComplete="new-password" error={errors.confirmPassword?.message} {...register('confirmPassword')} />
          <label className="checkline small"><input type="checkbox" checked={showPw} onChange={(e) => setShowPw(e.target.checked)} /><span>Show passwords</span></label>
        </fieldset>

        <ConsentBox error={errors.acceptPrivacyNotice?.message} checkbox={<input type="checkbox" {...register('acceptPrivacyNotice')} aria-invalid={errors.acceptPrivacyNotice ? true : undefined} aria-describedby={errors.acceptPrivacyNotice ? 'consent-err' : undefined} />} />

        <FormAlert error={error} onRetry={() => void submit()} retrying={isSubmitting} />
        {taken ? <p className="small"><Link to={`/sign-in${nextQs}`}>Sign in instead</Link> or <Link to="/forgot-password">reset your password</Link>.</p> : null}
        <Button type="submit" busy={isSubmitting} className="btn btn-wide">{isSubmitting ? 'Creating your account' : 'Create account'}</Button>
      </form>
      <OtherMethods onUser={complete} verb="sign up" />
      <p className="auth-switch">Already registered? <Link to={`/sign-in${nextQs}`}>Sign in</Link></p>
    </AuthShell>
  );
}

function ConsentBox({ checkbox, error }: { checkbox: ReactNode; error?: string }) {
  return (
    <div className="consent-box">
      <strong>What we keep and why</strong>
      <p className="small">Your name, email and phone run your account. Reports and photos are shown to signed-in users and used to suggest matches. We do not track your location. You can delete everything from the Account page.</p>
      <label className="checkline">
        {checkbox}
        <span>I have read the privacy notice and agree to my information being used as described. <Link to="/privacy">Read it</Link></span>
      </label>
      {error ? <span className="field"><span className="error" id="consent-err" role="alert"><Icon name="cross" size={14} />{error}</span></span> : null}
    </div>
  );
}

/** Shown when a step needs the Firebase sign-in from this tab, but the page was reloaded or opened from an email. */
function LostSignIn({ confirmed }: { confirmed?: boolean }) {
  const { nextQs } = useNext();
  return (
    <AuthShell>
      <div className="stack">
        {confirmed ? (
          <Notice tone="ok" title="If you opened the link from our email, your address is confirmed">
            Go back to the FindBack tab where you started and press Continue, or sign in here.
          </Notice>
        ) : (
          <Notice title="Please sign in again">This step lost track of your sign-in, for example because the page was reloaded.</Notice>
        )}
        <p><Link to={`/sign-in${nextQs}`} className="btn">Sign in</Link></p>
      </div>
    </AuthShell>
  );
}

export function VerifyPage() {
  useTitle('Confirm your email');
  const [params] = useSearchParams();
  const { next } = useNext();
  const user = currentFirebaseUser();
  const { complete, stage } = useCompleteSignIn();
  const once = useSingleFlight();
  const [error, setError] = useState<unknown>(null);
  const [info, setInfo] = useState<string | null>(null);
  const [busy, setBusy] = useState<'continue' | 'resend' | null>(null);
  if (!user) return <LostSignIn confirmed />;
  const email = params.get('email') ?? user.email ?? '';

  const proceed = () => once(async () => {
    setBusy('continue');
    setError(null);
    setInfo(null);
    try {
      await freshIdToken(user);
      // Check here first: asking the API would only send yet another email.
      if (!user.emailVerified || !user.email) setInfo('Not confirmed yet. Open the link in the email, then press Continue.');
      else await complete(user);
    } catch (e) {
      setError(e);
    } finally {
      setBusy(null);
    }
  });

  const resend = () => once(async () => {
    setBusy('resend');
    setError(null);
    setInfo(null);
    try {
      if (params.get('email') && user.email !== params.get('email')) await addEmail(user, params.get('email')!);
      else await resendVerification(user);
      setInfo('A new link is on its way. Earlier links stop working.');
    } catch (e) {
      setError(e);
    } finally {
      setBusy(null);
    }
  });

  return (
    <AuthShell aside={
      <div className="aside-note">
        <h2>Nothing arrived?</h2>
        <p>Check the spam or promotions folder. The email comes from Firebase on FindBack’s behalf (noreply@find-back-app.firebaseapp.com unless a custom sender is set).</p>
        <p>Wrong address? <Link to="/register">Start again</Link> with the right one.</p>
      </div>
    }>
      <Steps steps={['Your details', 'Confirm your email', nextStepLabel(next)]} current={2} />
      <h1>Check your email</h1>
      <p className="lede-sm">
        We sent a link to <strong className="break">{email || 'your email address'}</strong>. Open it to confirm the address is yours,
        then come back here and press Continue. It can take a minute to arrive.
      </p>
      <div className="sheet form-sheet stack">
        {info ? <Notice tone="info">{info}</Notice> : null}
        {stage ? <Notice>{stageLabel(stage, '', 'Opening your desk')}…</Notice> : null}
        <FormAlert error={error} kept={false} />
        <div className="row">
          <Button type="button" busy={busy === 'continue'} onClick={() => void proceed()}>I have confirmed it, continue</Button>
          <Button type="button" variant="outline" busy={busy === 'resend'} onClick={() => void resend()}>Send the link again</Button>
        </div>
      </div>
    </AuthShell>
  );
}

/** A phone (or Facebook) sign-in without an email address: FindBack needs one for match and claim notices. */
export function AddEmailPage() {
  useTitle('Add your email');
  const navigate = useNavigate();
  const { nextQs } = useNext();
  const user = currentFirebaseUser();
  const once = useSingleFlight();
  const [error, setError] = useState<unknown>(null);
  const { register, handleSubmit, formState: { errors, isSubmitting } } = useForm<z.infer<typeof emailOnlySchema>>({ resolver: zodResolver(emailOnlySchema) });
  if (!user) return <LostSignIn />;

  const submit = handleSubmit(({ email }) => once(async () => {
    setError(null);
    try {
      await addEmail(user, email.trim());
      navigate(`/verify${nextQs ? `${nextQs}&` : '?'}email=${encodeURIComponent(email.trim())}`);
    } catch (e) {
      setError(e);
    }
  }));

  return (
    <AuthShell aside={<PrivacyAside />}>
      <h1>Add your email address</h1>
      <p className="lede-sm">FindBack tells you about possible matches and claims by email, so every account needs an address that is confirmed as yours.</p>
      <form className="sheet form-sheet stack" onSubmit={submit} noValidate>
        <TextInput id="email" label="Email" type="email" autoComplete="email" inputMode="email" hint="We email a link here; opening it confirms the address." error={errors.email?.message} {...register('email')} />
        <FormAlert error={error} onRetry={() => void submit()} retrying={isSubmitting} />
        <div><Button type="submit" busy={isSubmitting}>Send the link</Button></div>
      </form>
    </AuthShell>
  );
}

/** The first sign-in with Google, Facebook or a phone: the details FindBack needs that Firebase does not have. */
export function FinishPage() {
  useTitle('Finish your account');
  const user = currentFirebaseUser();
  const consent = useQuery({ queryKey: ['consent'], queryFn: authApi.consent });
  const { complete, stage } = useCompleteSignIn();
  const once = useSingleFlight();
  const [error, setError] = useState<unknown>(null);
  const { register, handleSubmit, setError: setFieldError, formState: { errors, isSubmitting } } = useForm<z.infer<typeof finishSchema>>({
    resolver: zodResolver(finishSchema),
    defaultValues: { fullName: user?.displayName ?? '', phoneNumber: user?.phoneNumber ?? '', acceptPrivacyNotice: false },
  });
  if (!user) return <LostSignIn />;

  const submit = handleSubmit((v) => once(async () => {
    setError(null);
    try {
      const consentData = consent.data ?? (await authApi.consent());
      await complete(user, { fullName: v.fullName.trim(), phoneNumber: v.phoneNumber.trim(), acceptPrivacyNotice: v.acceptPrivacyNotice, consentVersion: consentData.version });
    } catch (e) {
      if (e instanceof ApiError) {
        for (const f of ['fullName', 'phoneNumber', 'acceptPrivacyNotice'] as const) {
          const m = e.fieldError(f);
          if (m) setFieldError(f, { message: m });
        }
        if (e.fieldError('consentVersion')) void consent.refetch();
      }
      setError(e);
    }
  }));

  return (
    <AuthShell aside={<PrivacyAside />}>
      <h1>One more step</h1>
      <p className="lede-sm">
        You are signed in as <strong className="break">{user.email ?? user.phoneNumber}</strong>. FindBack needs your name and a phone number so the other
        person can reach you once a claim is accepted.
      </p>
      <form className="sheet form-sheet stack" onSubmit={submit} noValidate>
        <TextInput id="fullName" label="Your name" autoComplete="name" hint="Shown only to someone whose claim you accept." error={errors.fullName?.message} {...register('fullName')} />
        <TextInput id="phoneNumber" label="Phone number" type="tel" autoComplete="tel" inputMode="tel" hint="Include the country code if you have one, for example +977." error={errors.phoneNumber?.message} {...register('phoneNumber')} />
        <ConsentBox error={errors.acceptPrivacyNotice?.message} checkbox={<input type="checkbox" {...register('acceptPrivacyNotice')} aria-invalid={errors.acceptPrivacyNotice ? true : undefined} aria-describedby={errors.acceptPrivacyNotice ? 'consent-err' : undefined} />} />
        <FormAlert error={error} onRetry={() => void submit()} retrying={isSubmitting} />
        <Button type="submit" busy={isSubmitting} className="btn btn-wide">{isSubmitting ? stageLabel(stage, 'Creating account', 'Creating your account') : 'Create account'}</Button>
        <p className="small muted">Creating an account {BOT_CHECK_NOTE}</p>
      </form>
    </AuthShell>
  );
}

export function ForgotPage() {
  useTitle('Reset your password');
  const [params] = useSearchParams();
  const once = useSingleFlight();
  const [error, setError] = useState<unknown>(null);
  const [sentTo, setSentTo] = useState<string | null>(null);
  const { register, handleSubmit, formState: { errors, isSubmitting } } = useForm<z.infer<typeof emailOnlySchema>>({
    resolver: zodResolver(emailOnlySchema),
    defaultValues: { email: params.get('email') ?? '' },
  });
  const submit = handleSubmit(({ email }) => once(async () => {
    setError(null);
    try {
      await sendPasswordReset(email.trim());
      setSentTo(email.trim());
    } catch (e) {
      // Do not reveal whether the address has an account.
      if (firebaseCode(e) === 'auth/user-not-found') setSentTo(email.trim());
      else setError(e);
    }
  }));
  if (sentTo) {
    return (
      <AuthShell>
        <div className="stack">
          <Notice tone="ok" title="Check your email">
            If <strong className="break">{sentTo}</strong> has an account, we have sent it a link to choose a new password. After that, sign in with the new password.
          </Notice>
          <p><Link to="/sign-in" className="btn">Sign in</Link></p>
        </div>
      </AuthShell>
    );
  }
  return (
    <AuthShell>
      <h1>Reset your password</h1>
      <p className="lede-sm">Enter the email address of your account. If there is an account, we email a link to choose a new password.</p>
      <form className="sheet form-sheet stack" onSubmit={submit} noValidate>
        <TextInput id="email" label="Email" type="email" autoComplete="email" error={errors.email?.message} {...register('email')} />
        <FormAlert error={error} onRetry={() => void submit()} retrying={isSubmitting} />
        <Button type="submit" busy={isSubmitting}>Send the link</Button>
      </form>
      <p className="small muted">Signed up with Google, Facebook or your phone? There is no FindBack password to reset: sign in the same way again.</p>
      <p className="auth-switch">Remembered it? <Link to="/sign-in">Sign in</Link></p>
    </AuthShell>
  );
}
