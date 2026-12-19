import { initializeApp } from 'firebase/app';
import {
  GoogleAuthProvider, browserPopupRedirectResolver, inMemoryPersistence, initializeAuth, signInWithEmailAndPassword, signInWithPopup, signOut,
  type Auth, type User,
} from 'firebase/auth';
import { findBackFirebase } from '@shared/firebase-config';

/*
 * The console signs administrators in with the same Firebase project as the public app. Firebase keeps its user in
 * memory only; the console's own session is the API's (HttpOnly cookie), and the API decides who is an administrator.
 */
const env = import.meta.env;
let auth: Auth | null = null;

function firebaseAuth(): Auth {
  if (!auth) {
    const app = initializeApp({
      apiKey: (env.VITE_FIREBASE_API_KEY as string | undefined) || findBackFirebase.apiKey,
      authDomain: (env.VITE_FIREBASE_AUTH_DOMAIN as string | undefined) || findBackFirebase.authDomain,
      projectId: (env.VITE_FIREBASE_PROJECT_ID as string | undefined) || findBackFirebase.projectId,
      appId: (env.VITE_FIREBASE_APP_ID as string | undefined) || findBackFirebase.appId,
    }, 'findback-admin');
    auth = initializeAuth(app, { persistence: inMemoryPersistence, popupRedirectResolver: browserPopupRedirectResolver });
  }
  return auth;
}

export async function signInWithPassword(email: string, password: string): Promise<User> {
  return (await signInWithEmailAndPassword(firebaseAuth(), email, password)).user;
}

export async function signInWithGoogle(): Promise<User> {
  const provider = new GoogleAuthProvider();
  provider.setCustomParameters({ prompt: 'select_account' });
  return (await signInWithPopup(firebaseAuth(), provider)).user;
}

export const firebaseSignOut = () => (auth ? signOut(auth) : Promise.resolve());
