# Sign-in with Firebase Authentication

FindBack signs people in through the Firebase project **`find-back-app`**
(console: https://console.firebase.google.com/project/find-back-app/overview).
Firebase owns the credentials. FindBack still owns the accounts, roles and sessions.

## How it fits together

```
 browser / app                         Firebase Auth                      FindBack API
 ─────────────                         ─────────────                      ────────────
 email+password, Google,   ───────▶   checks the credential,
 Facebook or phone (SMS)              sends verification /
                                       reset emails and SMS
                           ◀───────   Firebase ID token (1 h)
 POST /api/auth/firebase   ─────────────────────────────────────────▶   checks the token against Google's keys
   { idToken, [name, phone, consent] }                                    (issuer/audience = find-back-app),
                           ◀─────────────────────────────────────────    finds or creates the FindBack account,
 FindBack access token + refresh token (cookie on the web)               issues the usual FindBack session
```

- **Firebase does:** passwords, Google, Facebook and phone sign-in, email verification, password reset, and the
  abuse protection on those (reCAPTCHA for SMS, rate limits).
- **FindBack does:** accounts (`AspNetUsers`), roles (`User`, `Admin`), deactivation, consent, the 15-minute access
  token and the rotating 30-day refresh token. Every other endpoint is unchanged.
- **The link** between them is a row in `AspNetUserLogins` (`LoginProvider = "Firebase"`, `ProviderKey` = the Firebase
  user ID). No migration was needed; that table was already part of the Identity schema.
- **No secret is needed on the server.** The API reads Google's public signing keys from
  `https://securetoken.google.com/find-back-app/.well-known/openid-configuration` and caches them
  (`FirebaseTokenVerifier`). The only setting is `Firebase:ProjectId` (default `find-back-app` in `appsettings.json`).

### What the exchange answers

| Answer | Meaning | What the clients do |
|---|---|---|
| 200 + session | Signed in | Open the desk |
| 409 `registration_required` | A valid Firebase user with no FindBack account yet | Ask for name, phone number and privacy consent, then send them with the token |
| 403 `email_not_verified` | The Firebase email is not confirmed (password sign-up, some Facebook accounts) | Firebase sends a verification link; the person opens it and presses Continue |
| 403 `email_required` | The Firebase user has no email (phone sign-in) | Ask for an email; Firebase sends a link that sets and confirms it |
| 403 (deactivated) | An administrator deactivated the account | Show the message |
| 401 `invalid_firebase_token` | Expired, forged, or for another project | Sign in again |

Rules the API enforces:

- Every FindBack account has a **confirmed email address**, because account-deletion notices go there and it is what an accepted claim shares.
- A Firebase identity whose **verified** email matches an existing account is linked to it. This is how the seeded
  administrator, accounts from before Firebase, and the same person signing in another way all reach one account.
  An unverified email never links.
- Deleting an account needs an ID token from a sign-in **made in the last 5 minutes** (`Firebase:RecentSignInMinutes`)
  that belongs to the same account. The Firebase link is removed with the account; the client then deletes the Firebase
  user too.
- The exchange still needs the proof-of-work bot check (`X-FindBack-Proof`), like the old sign-in form did.

### Where the Firebase session lives

Nowhere persistent. Both clients use Firebase's **in-memory** persistence: the Firebase user exists only between
signing in and the exchange (and for the confirm-your-email step). The lasting session is FindBack's own: an HttpOnly
cookie on the web and in the console. Nothing of Firebase's is written to
localStorage or IndexedDB.

## Firebase console checklist (one time)

Open https://console.firebase.google.com/project/find-back-app and do the following.

1. **Authentication → Sign-in method**, enable:
   - **Email/Password** (leave "Email link" off).
   - **Google**. Set the public-facing name to *FindBack* and a support email.
   - **Phone**. Optional: add test phone numbers for development under "Phone numbers for testing".
   - **Facebook**. Needs a Facebook app (https://developers.facebook.com → Create app → *Authenticate and request data
     from users with Facebook Login*). Copy its **App ID** and **App secret** into Firebase. Then copy the **OAuth
     redirect URI** Firebase shows (`https://find-back-app.firebaseapp.com/__/auth/handler`) into the Facebook app under
     *Facebook Login → Settings → Valid OAuth Redirect URIs*, and switch the Facebook app to *Live*.
2. **Authentication → Settings → Authorized domains**: add the web app and admin console domains
   (for example `app.yourdomain.com`, `admin.yourdomain.com`). `localhost` is there by default. Pop-up sign-in, phone
   sign-in and the links in emails only work from these domains.
3. **Authentication → Settings → Password policy**: require at least **10 characters**. This matches the rule the
   FindBack forms already check.
4. **Authentication → Settings → User account linking**: keep **"Link accounts that use the same email"**. Then signing in
   with Google after signing up with a password reaches the same Firebase user.
5. **Authentication → Templates**: set the sender name to *FindBack* and adjust the verification, password-reset and
   SMS texts. To send from your own domain, set up a **custom domain** for the templates (needs DNS records).
6. **Authentication → Settings → SMS region policy**: allow only the countries you expect (for example Nepal). This
   limits SMS fraud. Phone sign-in needs the Blaze plan beyond the free SMS quota.
7. **Google Cloud console → APIs & Services → Credentials → the "Browser key" (auto created by Firebase)**: under
   *Application restrictions* choose *Websites* and list the app and admin domains plus `localhost:5173` and
   `localhost:5174`. Under *API restrictions*, allow at least *Identity Toolkit API* and *Token Service API*.
8. **Project settings → Users and permissions**: make sure only the people who should manage sign-in have access.

## First administrator

`Seed__AdminEmail` (no password any more) creates the administrator account on first start. The person then signs in
**with Firebase using that exact email**, either Google with that address, or *Create account* on the web app with that
address and confirming the email. The first sign-in links the Firebase user to the seeded account, which already has
the Admin role. After that, the admin console accepts the same sign-in (email/password or Google).
`Seed__AdminEmail` can stay set: it does nothing once the account exists.

## Changing the project

The web app and the admin console read the public Firebase config from `frontend/shared/firebase-config.ts`. The web and admin
builds can override it with `VITE_FIREBASE_API_KEY`, `VITE_FIREBASE_AUTH_DOMAIN`, `VITE_FIREBASE_PROJECT_ID` and
`VITE_FIREBASE_APP_ID`. The API needs `Firebase__ProjectId`. The CSP in `frontend/web/index.html` and `frontend/admin/index.html`
names the auth domain (`find-back-app.firebaseapp.com`) in `frame-src`; change it there too.

These values are **not secrets**. Firebase documents the web config as safe to publish. The protection is items 2, 3
and 7 of the checklist, plus the API's own token checks.

## Development

- Sign-in uses the real `find-back-app` project, also locally. Create a test account with *Create account* (a real
  inbox is needed for the confirmation link), or use Google.
- To be an administrator locally, set your own email as the seed admin:
  `dotnet user-secrets set "Seed:AdminEmail" "you@example.com" --project src/FindBack.Api`, then sign in with that
  email.
- The demo accounts (`alice@findback.test` …) still own the demo reports but **cannot sign in**: `.test` addresses
  cannot receive the confirmation email.
