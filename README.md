![FindBack logo](docs/screenshots/logo.png)

# FindBack

**A lost-and-found register that matches lost reports with found ones, and explains why.**

People report what they lost or found, get explainable match suggestions, and share contact details only after a claim is accepted.

![ASP.NET Core](https://img.shields.io/badge/ASP.NET_Core_10-512BD4?logo=dotnet&logoColor=white)
![React](https://img.shields.io/badge/React_19-20232a?logo=react&logoColor=61DAFB)
![TypeScript](https://img.shields.io/badge/TypeScript-3178C6?logo=typescript&logoColor=white)
![SQL Server](https://img.shields.io/badge/SQL_Server-EF_Core_10-CC2927?logo=microsoftsqlserver&logoColor=white)
![Firebase](https://img.shields.io/badge/Sign--in-Firebase_Auth-FFCA28?logo=firebase&logoColor=black)

![FindBack home page: report something you lost or found](docs/screenshots/web-home.png)

A lost-and-found platform: people report items they lost or found, search reports, get **explainable possible-match suggestions**, and contact each other **only after a claim is accepted**. FindBack never decides who owns an item.

Built from the master's project proposal.

## Why it's different

- **Explainable matches, not a black box.** Each suggestion shows its evidence (same category, found two days after the loss, 300 m apart, same brand) instead of a bare score.
- **Privacy first.** Phone numbers and emails never appear on a listing. Contact details are shared only after the finder accepts a claim, and serial numbers are stored only as a keyed hash.
- **Checks before a hand-over.** Claimants answer the finder's questions, serial numbers are compared, and a single-use code confirms the hand-over. FindBack never decides who owns an item.
- **Two clients, one API.** The web app and the admin console share the same API contract.
- **No trackers, no third-party CAPTCHA.** Self-hosted proof-of-work bot checks, rate limits and AI-crawler opt-outs.

## Screenshots

| Your desk: possible matches, with the reasons | Possible matches for one report |
| --- | --- |
| ![Desk showing two suggested matches, each with the evidence behind it](docs/screenshots/web-desk-matches.png) | ![Possible matches for a lost wallet, with the reasons it was suggested](docs/screenshots/web-report-matches.png) |

| Search the register | How it works |
| --- | --- |
| ![Search page with lost and found reports and filters](docs/screenshots/web-search.png) | ![How FindBack works: suggested matches, claims and safe hand-over](docs/screenshots/web-how-it-works.png) |

| Sign in (Firebase: email, Google, Facebook, phone) | Create an account |
| --- | --- |
| ![Sign-in page with email and password, Google, Facebook and phone options](docs/screenshots/web-sign-in.png) | ![Registration form](docs/screenshots/web-register.png) |

| Dark mode (switch at the top right) | Admin moderation desk |
| --- | --- |
| ![Start page in dark mode](docs/screenshots/web-home-dark.png) | ![Admin console overview with platform activity tiles and a chart of new reports](docs/screenshots/admin-overview.png) |

**On a phone**

![The start page and the desk with possible matches on a phone](docs/screenshots/mobile-pair.png)

**Demo video:** [submission/FindBack_demo.mp4](submission/FindBack_demo.mp4) (3.5 minutes, captions, no sound). It uses demo data on a local computer and skips the Firebase sign-in.

Screens use the synthetic demo data.

## Architecture

| Part | Folder | Stack |
|---|---|---|
| API | `backend/` | ASP.NET Core 10 (LTS), EF Core 10, SQL Server, ASP.NET Core Identity + JWT, sign-in via Firebase Authentication |
| Matching engine | `backend/src/FindBack.Matching` | Deterministic rule- and score-based matcher |
| User web app | `frontend/web/` | React 19 + Vite + TypeScript, responsive from 320 px |
| Admin console | `frontend/admin/` | React 19 + Vite + TypeScript |
| Shared client code | `frontend/shared/` | API contract types and the proof-of-work bot-check solver used by both clients |
| Database scripts | `database/migrations.sql` | Idempotent script of all EF Core migrations |
| Documentation | `docs/` | Architecture, database, API, security, privacy, evaluation |

## Quick start (local development)

**Full step-by-step instructions, prerequisites and troubleshooting: [SETUP.md](SETUP.md).** The short version:

### API
Prerequisites: .NET 10 SDK; SQL Server (LocalDB on Windows, or any local or remote instance).
```bash
cd backend
dotnet tool restore
# Development uses (localdb)\MSSQLLocalDB by default; override if needed:
#   dotnet user-secrets set "ConnectionStrings:FindBack" "<connection string>" --project src/FindBack.Api
dotnet run --project src/FindBack.Api          # http://localhost:5080, Swagger at /swagger
```
**No SQL Server or LocalDB on your machine?** The command above then stops at startup, and the web app cannot reach the API (sign-up says "FindBack could not be reached"). Use the development-only SQLite profile instead:
```bash
dotnet run --project src/FindBack.Api --launch-profile sqlite
```
In Development the API applies migrations, seeds **synthetic** demo data, and writes its own emails to `backend/src/FindBack.Api/App_Data/dev-outbox/`. The only emails it sends itself are the account-deletion link and the "account deleted" notice; match and claim notices appear in the app, not by email.
Sign-in goes through the Firebase project `find-back-app`, also locally (see `docs/firebase-auth.md`). To be an administrator locally, set your email as `Seed:AdminEmail` and sign in with it.

### User web app
```bash
cd frontend/web && cp .env.example .env.local && npm ci && npm run dev                 # http://localhost:5174
```

### Admin console
```bash
cd frontend/admin && cp .env.example .env.local && npm ci && npm run dev               # http://localhost:5173 (sign in with your Seed:AdminEmail account)
```

## Tests
```bash
cd backend && dotnet test --solution FindBack.slnx         # 51 tests: the API on SQLite
cd frontend/web && npm test                                # 22 tests
cd frontend/admin && npm test                              # 6 tests
```
What they cover: SETUP.md, section 7. GitHub Actions (`.github/workflows/ci.yml`) runs all of them, the type checks, the builds and the dependency audits on every push and pull request.

## Features
- Accounts: sign-in with Firebase Authentication (email and password, Google, Facebook, phone), registration with consent, email confirmation and password reset by Firebase, rotating FindBack sessions, profile, account deletion.
- Lost and found reports: category, description, structured details, optional unique number (stored only as a keyed hash), date, approximate place, photos with privacy guidance and metadata stripping, holding place and a private verification detail for found items; edit, withdraw, reopen, mark recovered, delete, status history.
- Search: keyword relevance, type/category/place/date/status filters, sorting, paging.
- Matching: blocking by category group and date window; TF-IDF text + edit distance, category, haversine/name location, date proximity, attribute agreement; renormalised weighted score; unique-identifier override; evidence shown instead of a bare score; background processing; admin-configurable weights and threshold.
- Claims: one to three questions with a match/no-match decision for each answer; serial and document numbers compared by keyed hash; one retry after a rejection, a day later; claimant history; messages in the app; hand-over code; reporting a claim; contact exchange only after acceptance, ending when the claim ends, the report is deleted, or two weeks after the item is returned.
- Spam control: near-duplicate reports refused, caps on reports and open claims (lower for new accounts), limited match alerts, reports hidden for review after three people flag them.
- Notifications: in-app with unread count (push abstraction ready but disabled).
- Moderation: flags, claims, report removal/restore, unsafe-image removal, users, categories, places, statistics, audit log, background jobs.
- Bot and AI-crawler protection: self-hosted proof-of-work check on sign-up/sign-in/reset forms, honeypots, rate limits, AI-crawler user-agent blocking, robots.txt / TDMRep / ai.txt opt-outs, `noai` robots headers. No third-party CAPTCHA or trackers.
- Light and dark mode on the web app and the admin console: follows the system setting until someone picks one with the button at the top right; the choice is remembered.
- Distinct visual identity: the web app uses a "study notes" look for its young audience (highlighter pink for lost, green for found, an interactive example of matching on the start page); the admin console uses the "lost-property office" look (manila, ink, rubber stamps, luggage tags). Both use a custom icon set.

## Documentation
| Document | Contents |
|---|---|
| [docs/architecture.md](docs/architecture.md) | Layers, flows, matching configuration, client library choices |
| [docs/database.md](docs/database.md) | ERD, tables, indexes, seed data, migrations |
| [docs/api.md](docs/api.md) · [docs/api/openapi.json](docs/api/openapi.json) | API reference |
| [docs/security.md](docs/security.md) | OWASP-oriented controls, secrets, bot and AI-crawler protection |
| [docs/firebase-auth.md](docs/firebase-auth.md) | Sign-in with Firebase: console settings, first administrator |
| [docs/evaluation/matching-evaluation-results.md](docs/evaluation/matching-evaluation-results.md) | Measured precision/recall/F1/top-k on generated data, tuned on one set and reported on another; [how to run it and add human-written pairs](docs/evaluation/README.md) |
| [docs/threat-model.md](docs/threat-model.md) | Who could misuse FindBack, the controls and the tests for them |
| [docs/known-limitations.md](docs/known-limitations.md) | Limitations, unverified items, deferred features |
| [docs/user-guide.md](docs/user-guide.md) | How to use the web app and the admin console |

## Important caveats
- No legal-compliance claim. The operator must complete the privacy notice and the owner decisions listed in the docs.
- See [docs/known-limitations.md](docs/known-limitations.md) for what has not been verified yet.

## Contributing
1. Create a branch from `main` (`feature/<short-name>` or `fix/<short-name>`).
2. Keep the API contract in `frontend/shared/api-types.ts` in sync with the C# DTOs, and the validation rules in `frontend/web/src/lib/validation.ts` in sync with the API's validators.
3. Add a migration for any model change (`dotnet ef migrations add …`); the test `Migrations_are_in_sync_with_the_model` fails otherwise.
4. Run the test commands above for every part you touched before opening a pull request.
5. Never commit secrets, `.env` files or production connection strings.
