/**
 * Firebase project used for sign-in by the web app and the admin console.
 *
 * These values identify the project to Firebase; they are not secrets (Firebase documents them as safe to ship in
 * client code). What protects the project is configured in the Firebase console: the Authentication "Authorized
 * domains" list, the API key's application restrictions in Google Cloud, and the sign-in providers that are enabled.
 * The API checks every ID token itself against this project ID (backend Firebase:ProjectId).
 *
 * A build can point at another project with VITE_FIREBASE_* variables (see frontend/web/.env.example); otherwise these are used.
 */
export interface FirebaseWebConfig {
  apiKey: string;
  authDomain: string;
  projectId: string;
  appId: string;
  messagingSenderId: string;
}

export const findBackFirebase: FirebaseWebConfig = {
  apiKey: 'AIzaSyAbtUc6hNQN1c3fgYv0UKNaDNQqLJley4o',
  authDomain: 'find-back-app.firebaseapp.com',
  projectId: 'find-back-app',
  appId: '1:917265763264:web:ae4222ae50a63ccba71625',
  messagingSenderId: '917265763264',
};

/** Sign-in methods each client offers. Every one must also be enabled under Authentication → Sign-in method. */
export type SignInMethod = 'password' | 'google' | 'facebook' | 'phone';

/** Firebase error codes turned into sentences a person can act on. Unknown codes get a general sentence. */
export function firebaseErrorText(code: string | undefined): string {
  switch (code) {
    case 'auth/invalid-credential':
    case 'auth/wrong-password':
    case 'auth/user-not-found':
    case 'auth/invalid-login-credentials':
      return 'The email or password is incorrect.';
    case 'auth/email-already-in-use':
      return 'This email already has an account. Sign in instead, or reset the password.';
    case 'auth/weak-password':
    case 'auth/password-does-not-meet-requirements':
      return 'Choose a longer password: at least 10 characters, not all the same.';
    case 'auth/invalid-email':
      return 'Enter a valid email address.';
    case 'auth/too-many-requests':
      return 'Too many attempts in a short time. Wait a few minutes or reset your password.';
    case 'auth/user-disabled':
      return 'This sign-in has been disabled. Contact support if you believe this is a mistake.';
    case 'auth/popup-closed-by-user':
    case 'auth/cancelled-popup-request':
    case 'auth/user-cancelled':
      return 'The sign-in window was closed before it finished.';
    case 'auth/popup-blocked':
      return 'The browser blocked the sign-in window. Allow pop-ups for this site and try again.';
    case 'auth/account-exists-with-different-credential':
      return 'This email already signs in another way. Use that method first; you can then add this one.';
    case 'auth/credential-already-in-use':
      return 'That phone number already belongs to another account.';
    case 'auth/invalid-phone-number':
      return 'Enter the phone number with its country code, for example +977 98XXXXXXXX.';
    case 'auth/invalid-verification-code':
      return 'The SMS code is incorrect. Check it and try again.';
    case 'auth/code-expired':
      return 'The SMS code has expired. Request a new one.';
    case 'auth/missing-phone-number':
      return 'Enter your phone number.';
    case 'auth/requires-recent-login':
      return 'For your safety, sign in again and then repeat this.';
    case 'auth/network-request-failed':
      return 'Sign-in could not reach Firebase. Check your connection and try again.';
    case 'auth/operation-not-allowed':
      return 'This sign-in method is not switched on for FindBack yet.';
    case 'auth/unauthorized-domain':
      return 'This address is not on Firebase’s list of authorized domains for FindBack.';
    default:
      return 'Sign-in did not work. Please try again.';
  }
}
