# FindBack setup guide

Step-by-step instructions to get the API, database, user web app and admin console running on a development machine, followed by tests and common problems.

Contents:
1. Prerequisites
2. Get the code
3. Backend API and database (three options)
4. User web app
5. Admin console
6. Signing in with the demo data
7. Running the tests
8. Configuration reference
9. Troubleshooting

---

## 1. Prerequisites

| Tool | Version | Needed for | Check with |
|---|---|---|---|
| Git | any recent | everything | `git --version` |
| .NET SDK | **10.0.x** (LTS) | API, tests | `dotnet --list-sdks` |
| Node.js | **22.12 or newer** (24 LTS recommended) | web app, admin console | `node --version` |
| SQL Server | 2019 or newer, **one of**: LocalDB (Windows) or any local or remote SQL Server | API database | see section 3 |

Operating systems: Windows, macOS and Linux all work for the API and web apps. LocalDB is Windows-only; use another SQL Server elsewhere, or the SQLite option.

Ports used locally:

| Port | What |
|---|---|
| 5080 | API (`http://localhost:5080`, Swagger at `/swagger`) |
| 5174 | User web app (Vite dev server) |
| 5173 | Admin console (Vite dev server) |

---

## 2. Get the code

```bash
git clone <repository-url> FindBack
cd FindBack
```

Repository layout:

```
backend/          ASP.NET Core API and matching engine (FindBack.slnx)
frontend/web/     User web app (React + Vite)
frontend/admin/   Admin / moderation console (React + Vite)
frontend/shared/  TypeScript API types, Firebase config and proof-of-work solver used by both apps
database/   Idempotent SQL script of all migrations
backend/tools/  Matching evaluation (writes docs/evaluation/)
docs/       Architecture, API, security, privacy and evaluation documents
```

---

## 3. Backend API and database

Pick **one** option.

### Option A: .NET on your machine + SQL Server LocalDB (Windows)

1. Install **SQL Server Express LocalDB** (it comes with Visual Studio's "Data storage and processing" workload, or as a stand-alone installer from Microsoft). Check with `sqllocaldb info`; it should list `MSSQLLocalDB`.
2. Run the API:
   ```bash
   cd backend
   dotnet tool restore            # installs dotnet-ef (pinned in dotnet-tools.json)
   dotnet run --project src/FindBack.Api
   ```
3. In the `Development` environment (set by `Properties/launchSettings.json`) the API:
   - connects to `(localdb)\MSSQLLocalDB`, database `FindBack`;
   - applies migrations and seeds the synthetic demo data;
   - writes its own emails to **`backend/src/FindBack.Api/App_Data/dev-outbox/`** as `.txt` files. The only emails it sends itself are the account-deletion link and the "account deleted" notice; match and claim notices appear in the app, not by email. Sign-in emails come from Firebase (see section 6).
4. The API is at `http://localhost:5080`; Swagger is at `http://localhost:5080/swagger`.

### Option B: .NET on your machine + any SQL Server

Point the API at your server with **user secrets** (stored outside the repository):

```bash
cd backend
dotnet user-secrets set "ConnectionStrings:FindBack" "Server=localhost,1433;Database=FindBack;User Id=sa;Password=<your password>;TrustServerCertificate=True" --project src/FindBack.Api
dotnet tool restore
dotnet run --project src/FindBack.Api
```

To apply migrations yourself instead of on startup:

```bash
dotnet ef database update -p src/FindBack.Infrastructure -s src/FindBack.Api --connection "<the same connection string>"
```

`--connection` is required: `dotnet ef` builds its context from `DesignTimeDbContextFactory`, which does not read user secrets.

A DBA can instead run the idempotent script `database/migrations.sql`.

### Option C: no database server at all (SQLite, quick demo)

**Use this if you don't have SQL Server or LocalDB installed.** The API stores everything in a local SQLite file instead. This works **only in Development**: the API refuses to start with it in any other environment.

```bash
cd backend
dotnet run --project src/FindBack.Api --launch-profile sqlite
```

The schema and demo data are created on the first start, in `backend/src/FindBack.Api/App_Data/dev-sqlite/`. Delete that folder to start again. **Also delete it after pulling a change to the database model** (the API then reports `no such column`): SQLite databases are created from the model, not migrated.

### Check that the API is up

```bash
curl http://localhost:5080/health/live     # → Healthy
curl http://localhost:5080/health/ready    # → Healthy once the database is reachable
```

Notes:
- `appsettings.Development.json` contains **public development-only keys** (`DEV-ONLY-…`). The API refuses to start with them in any environment other than Development.
- Uploaded photos are stored under `backend/src/FindBack.Api/App_Data/images/` (ignored by git).

---

## 4. User web app

```bash
cd frontend/web
cp .env.example .env.local        # VITE_API_BASE_URL=http://localhost:5080
npm ci
npm run dev                        # http://localhost:5174
```

- The API allows this origin in Development (`Cors:WebOrigins`). If you change the port, add the new origin there.
- Sessions use an HttpOnly cookie from the API, so open the app at `http://localhost:5174`, not `127.0.0.1`. The page and the API must be on the same site for the cookie to be sent.
- Production build: `npm run build` puts static files in `frontend/web/dist/`.

---

## 5. Admin console

```bash
cd frontend/admin
cp .env.example .env.local        # VITE_API_BASE_URL=http://localhost:5080
npm ci
npm run dev                        # http://localhost:5173
```

Sign in with an administrator account (section 6). Non-admin accounts are refused.

---

## 6. Signing in with the demo data

The Development seed creates **synthetic** accounts and reports (no real personal data):

| Email | Role |
|---|---|
| `admin@findback.test` | Administrator (admin console) |
| `alice@findback.test` | User with lost reports |
| `bob@findback.test` | User with found reports (a wallet and a phone that match Alice's) |
| `carol@findback.test` | User |

These accounts own the demo reports, but **nobody can sign in as them**: sign-in goes through Firebase (project `find-back-app`), and `.test` addresses cannot receive its confirmation email.

To try the full flow, create an account in the web app with an email address you can open, or use Google. Firebase emails the confirmation link. To use the admin console locally, make your own address the seed administrator before the first start, then sign in with it:

```powershell
dotnet user-secrets set "Seed:AdminEmail" "you@example.com" --project src/FindBack.Api
```

See `docs/firebase-auth.md` for how sign-in works and the Firebase console settings.

Every sign-in, sign-up and reset runs a short automatic bot check (proof-of-work) before the request is sent. It needs no input from you.

---

## 7. Running the tests

```bash
# API (needs only the .NET SDK; each test uses its own temporary SQLite database)
cd backend && dotnet test --solution FindBack.slnx

# User web app
cd frontend/web && npm run typecheck && npm test && npm run build

# Admin console
cd frontend/admin && npm run typecheck && npm test && npm run build
```

The web tests cover the API client's error handling, the proof-of-work solver (`frontend/shared/pow.ts`), form and report helpers, and the match-board animation. The admin tests cover the matching-settings validation. The API tests (`backend/tests/FindBack.Api.Tests`) send real HTTP requests through the whole API and cover contact sharing, claim questions and retries, serial number checks, messages, hand-over codes, spam limits, deactivation, typed places, the admin policy, proxy settings, photo sanitising and that the migrations match the model. They run on SQLite, not SQL Server, and start signed in, because sign-in needs Firebase.

---

## 7a. Sending real email (optional)

In Development the API **does not send email**: every message it sends itself (the account-deletion link and the "account deleted" notice) is saved as a `.txt` file in `backend/src/FindBack.Api/App_Data/dev-outbox/`. Sign-in emails are sent by Firebase, not by the API.

To receive real emails while developing, give the API an SMTP account through **user secrets**. They are stored in your Windows profile, never in the repository. Example with a Gmail account (it needs 2-step verification and an **app password** from Google Account → Security → App passwords):

```bash
cd backend/src/FindBack.Api
dotnet user-secrets set "Email:Provider" "Smtp"
dotnet user-secrets set "Email:SmtpHost" "smtp.gmail.com"
dotnet user-secrets set "Email:SmtpPort" "587"
dotnet user-secrets set "Email:SmtpSecurity" "StartTls"
dotnet user-secrets set "Email:SmtpUser" "<your Gmail address>"
dotnet user-secrets set "Email:SmtpPassword" "<the 16-character app password>"
dotnet user-secrets set "Email:FromAddress" "<your Gmail address>"
```

Restart the API. Any SMTP provider works the same way: use its host, port and credentials, with `StartTls` on port 587 or `SslOnConnect` on port 465. To go back to the file outbox, run `dotnet user-secrets remove "Email:Provider"`. If an email does not arrive, check the spam folder and the API console for `could not be delivered after retries`. Personal mailboxes are fine for testing; a real service needs a proper sending service and its own domain.

---

## 8. Configuration reference

Configuration is ASP.NET Core standard: `appsettings.json` → `appsettings.{Environment}.json` → user secrets (Development) → environment variables (`Section__Key`).

| Key | Purpose | Development default |
|---|---|---|
| `ConnectionStrings:FindBack` | SQL Server connection | LocalDB |
| `Jwt:SigningKey` | Token signing key (≥ 32 bytes) | dev placeholder |
| `Security:IdentifierHmacKey` | Key for hashing serial/IMEI numbers, codes and tokens (≥ 32 chars) | dev placeholder |
| `Email:Provider` | `File` (outbox folder) or `Smtp` | `File` |
| `Email:SmtpHost`, `SmtpPort`, `SmtpSecurity`, `SmtpUser`, `SmtpPassword` | SMTP relay | — |
| `Cors:WebOrigins`, `Cors:AdminOrigins` | Browser origins allowed to call the API | `http://localhost:5174`, `http://localhost:5173` |
| `BotProtection:ProofOfWorkEnabled`, `MaxNumber` | Bot check on auth forms and its difficulty | on, 50000 |
| `BotProtection:BlockedUserAgents` | AI crawlers / scrapers refused with 403 | built-in list |
| `RateLimits:*` | Request limits per IP / user | see `appsettings.json` |
| `Abuse:*` | Limits on claims, reports, messages, alerts and flags, lower limits for new accounts, lifetime of hand-over codes. An office that files many found items needs higher `MaxReportsPerDay` and `MaxOpenReportsPerUser` | see `appsettings.json` |
| `ReverseProxy:Enabled` | Read the client address from `X-Forwarded-For`. The API refuses to start if this is on and no proxy is listed; set it to `false` when clients connect directly | off (on elsewhere) |
| `ReverseProxy:KnownProxies`, `ReverseProxy:KnownNetworks` | Exact addresses, or networks such as `10.0.0.0/24`, of your proxy. Only these may set the client address | — |
| `Retention:ClosedReportRetentionDays` | Anonymise closed reports after N days (owner decision) | 365 |
| `DevSeed:Enabled` | Synthetic demo data (Development only) | on |
| `Seed:AdminEmail` | Creates the first administrator in any environment; linked when that person signs in with Firebase | — |
| `Firebase:ProjectId` | Firebase project whose ID tokens the API accepts | `find-back-app` |

Client settings:

| Where | Setting |
|---|---|
| `frontend/web/.env.local`, `frontend/admin/.env.local` | `VITE_API_BASE_URL` |

Never commit real secrets, `.env` files or production connection strings.

---

## 9. Troubleshooting

| Symptom | Cause / fix |
|---|---|
| API exits with `Development placeholder keys must not be used outside Development` | `ASPNETCORE_ENVIRONMENT` isn't `Development`. Run with the `http` launch profile, or set real keys for that environment |
| `A network-related or instance-specific error… (provider: SQL Network Interfaces…)` | SQL Server isn't reachable. Start LocalDB (`sqllocaldb start MSSQLLocalDB`), or fix the connection string. For `dotnet ef`, pass `--connection` (section 3, option B) |
| Sign-up or sign-in: "FindBack could not be reached" (older builds: "Something went wrong. Please try again.", "The FindBack server is not answering" or "The privacy notice version could not be loaded") | The API isn't running. Usually it stopped at startup because SQL Server/LocalDB isn't installed (the console says `Cannot reach SQL Server`). Start it with `dotnet run --project src/FindBack.Api --launch-profile sqlite` (Option C) |
| Browser console: CORS error | The page's origin isn't in `Cors:WebOrigins` / `Cors:AdminOrigins`, or you used `127.0.0.1` instead of `localhost` |
| Web app keeps returning to the sign-in page after reload | The refresh cookie isn't being sent: open the app on `localhost` (same site as the API) and don't block cookies for localhost |
| "The security check did not complete" | The bot check failed or expired (challenges last 5 minutes). Try again. If you call the API from scripts, solve `GET /api/challenge` first (see `docs/security.md`) |
| API returns 403 "Automated access… is not permitted" | Your HTTP client's User-Agent is on the blocked list (e.g. `python-requests`). Use a normal client or adjust `BotProtection:BlockedUserAgents` locally |
| API exits with `ReverseProxy__Enabled is true but no proxy is listed` | Set `ReverseProxy__KnownProxies__0` to your proxy's address, or `ReverseProxy__Enabled=false` if there is no proxy |
| 429 Too Many Requests | A rate limit was hit; wait a minute. Locally you can raise `RateLimits:*` in user secrets |
| Your own headless-browser script gets CORS errors | The API refuses `HeadlessChrome` and other automation user agents (403 without CORS headers). Use a normal desktop user agent |
| No confirmation email after sign-up | Firebase sends it (from `noreply@find-back-app.firebaseapp.com`) to the real inbox: check spam and promotions, then press "Send the link again" on the confirm page, which shows any Firebase error. The API's own emails (account deletion only) are in `backend/src/FindBack.Api/App_Data/dev-outbox/`; for real delivery see section 7a |
