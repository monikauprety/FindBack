import { initializeApp } from 'firebase/app';
import {
  FacebookAuthProvider, GoogleAuthProvider, PhoneAuthProvider, RecaptchaVerifier, browserPopupRedirectResolver, createUserWithEmailAndPassword,
  inMemoryPersistence, initializeAuth, sendEmailVerification, sendPasswordResetEmail, signInWithEmailAndPassword,
  signInWithPhoneNumber, signInWithPopup, signOut, updatePhoneNumber, updateProfile, verifyBeforeUpdateEmail,
  type Auth, type User,
} from 'firebase/auth';
import { findBackFirebase } from '@shared/firebase-config';

/*
 * Firebase is only the identity check. The FindBack session itself is the API's (access token in memory, refresh
 * token in an HttpOnly cookie), so Firebase keeps its user in memory only: nothing of Firebase's is written to
 * localStorage or IndexedDB where a script on the page could read it. After a reload the Firebase user is gone, which
 * is fine: it is needed again only to confirm sensitive actions, and those ask the person to sign in again anyway.
 */
const env = import.meta.env;
const config = {
  apiKey: (env.VITE_FIREBASE_API_KEY as string | undefined) || findBackFirebase.apiKey,
  authDomain: (env.VITE_FIREBASE_AUTH_DOMAIN as string | undefined) || findBackFirebase.authDomain,
  projectId: (env.VITE_FIREBASE_PROJECT_ID as string | undefined) || findBackFirebase.projectId,
  appId: (env.VITE_FIREBASE_APP_ID as string | undefined) || findBackFirebase.appId,
  messagingSenderId: findBackFirebase.messagingSenderId,
};

let auth: Auth | null = null;

export function firebaseAuth(): Auth {
  if (!auth) {
    auth = initializeAuth(initializeApp(config), { persistence: inMemoryPersistence, popupRedirectResolver: browserPopupRedirectResolver });
    auth.useDeviceLanguage(); // verification, reset and SMS messages in the visitor's language
  }
  return auth;
}

export const currentFirebaseUser = (): User | null => firebaseAuth().currentUser;

/**
 * Firebase's emailed links bring the person back to this page afterwards. That works only when this site is on the
 * project's Authorized domains list; if it is not, send the email without the way back rather than not at all.
 */
async function withContinue(path: string, send: (settings?: { url: string }) => Promise<void>): Promise<void> {
  try {
    await send({ url: `${window.location.origin}${path}` });
  } catch (e) {
    const code = (e as { code?: string }).code;
    if (code === 'auth/unauthorized-continue-uri' || code === 'auth/invalid-continue-uri') await send();
    else throw e;
  }
}

export async function signInWithPassword(email: string, password: string): Promise<User> {
  return (await signInWithEmailAndPassword(firebaseAuth(), email, password)).user;
}

export async function createPasswordUser(email: string, password: string, fullName: string): Promise<User> {
  const { user } = await createUserWithEmailAndPassword(firebaseAuth(), email, password);
  await updateProfile(user, { displayName: fullName }).catch(() => undefined);
  await resendVerification(user).catch(() => undefined); // the confirm page offers "send again"
  return user;
}

export async function signInWithGoogle(): Promise<User> {
  const provider = new GoogleAuthProvider();
  provider.setCustomParameters({ prompt: 'select_account' });
  return (await signInWithPopup(firebaseAuth(), provider)).user;
}

export async function signInWithFacebook(): Promise<User> {
  const provider = new FacebookAuthProvider();
  provider.addScope('email');
  return (await signInWithPopup(firebaseAuth(), provider)).user;
}

export type SendPhoneCode = (phoneNumber: string, recaptchaHost: HTMLElement) => Promise<{ confirm: (code: string) => Promise<User>; reset: () => void }>;

/** Texts a code that signs the person in with the number. */
export const sendPhoneCode: SendPhoneCode = (phoneNumber, host) => withRecaptcha(host, async (verifier) => {
  const confirmation = await signInWithPhoneNumber(firebaseAuth(), phoneNumber, verifier);
  return async (code) => (await confirmation.confirm(code)).user;
});

/** Texts a code that links the number to someone who is already signed in, or replaces the number they had. */
export const linkPhoneCode = (user: User): SendPhoneCode => (phoneNumber, host) => withRecaptcha(host, async (verifier) => {
  const verificationId = await new PhoneAuthProvider(firebaseAuth()).verifyPhoneNumber(phoneNumber, verifier);
  return async (code) => {
    await updatePhoneNumber(user, PhoneAuthProvider.credential(verificationId, code));
    return user;
  };
});

/** The invisible reCAPTCHA is Firebase's own abuse check for text messages. */
async function withRecaptcha(recaptchaHost: HTMLElement, send: (verifier: RecaptchaVerifier) => Promise<(code: string) => Promise<User>>) {
  // A fresh element per attempt: a cleared verifier cannot render into the same element again.
  const el = recaptchaHost.appendChild(document.createElement('div'));
  const verifier = new RecaptchaVerifier(firebaseAuth(), el, { size: 'invisible' });
  const reset = () => {
    verifier.clear();
    el.remove();
  };
  try {
    return { confirm: await send(verifier), reset };
  } catch (e) {
    reset();
    throw e;
  }
}

export const resendVerification = (user: User) => withContinue('/verify', (s) => sendEmailVerification(user, s));

/** For a phone or Facebook sign-in without a usable email: Firebase sets the address once the person opens the link. */
export const addEmail = (user: User, email: string) => withContinue('/verify', (s) => verifyBeforeUpdateEmail(user, email, s));

export const sendPasswordReset = (email: string) => withContinue('/sign-in', (s) => sendPasswordResetEmail(firebaseAuth(), email, s));

/** A fresh ID token, after re-reading the user so a just-confirmed email shows as verified. */
export async function freshIdToken(user: User): Promise<string> {
  await user.reload();
  return user.getIdToken(true);
}

export const firebaseSignOut = () => (auth ? signOut(auth) : Promise.resolve());

/** Details from the sign-up form, kept while the person confirms their email in another tab. Never stored. */
export interface Registration {
  fullName: string;
  phoneNumber: string;
  acceptPrivacyNotice: boolean;
  consentVersion: string;
}

let pending: Registration | null = null;
export const pendingRegistration = {
  set: (r: Registration | null) => { pending = r; },
  get: () => pending,
};
