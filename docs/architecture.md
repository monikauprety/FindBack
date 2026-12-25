# Architecture

## Overview

```mermaid
flowchart TB
  subgraph Presentation
    U[User web app<br/>React + Vite]
    W[Admin console<br/>React + Vite]
    P[Public pages<br/>/account-deletion, /privacy]
  end
  U -- HTTPS JSON + JWT<br/>refresh in HttpOnly cookie --> API
  W -- HTTPS JSON + JWT --> API
  P --- API
  subgraph API[ASP.NET Core 10 Web API — FindBack.Api]
    C[Controllers, validation,<br/>auth, rate limits, headers]
  end
  subgraph App[Application layer — FindBack.Application]
    AU[AuthService]
    RS[ReportService + SearchService]
    MS[MatchingService]
    CS[ClaimService]
    NS[NotificationService]
    AD[AdminService / Flags / Audit]
    RT[Retention / Account deletion]
  end
  subgraph M[FindBack.Matching — pure library]
    ME[MatchEngine: normalise → block → score → aggregate → rank]
  end
  subgraph Infra[Infrastructure — FindBack.Infrastructure]
    DB[(SQL Server via EF Core)]
    IMG[(Image store<br/>IImageStorage)]
    EM[Email queue →<br/>File outbox / SMTP]
    JW[Background job worker]
  end
  C --> App
  MS --> ME
  App --> DB
  RS --> IMG
  AU --> EM
  JW --> MS
```

Mapping to the proposal's Figure 1 (p.21): the presentation layer holds the user web app (the proposal's React SPA) and the administrative dashboard. All requests pass through the API, which authenticates the caller and dispatches to the application services. The data layer is EF Core over SQL Server plus a separate image store.

## Projects (`backend/`)

| Project | Responsibility | Depends on |
|---|---|---|
| `FindBack.Domain` | Entities and enums (ERD, Fig. 3), Identity user | ASP.NET Core Identity stores |
| `FindBack.Matching` | Text normalisation, TF-IDF, edit-distance, haversine, component scorers, aggregation, blocking, ranking. **No I/O.** | — |
| `FindBack.Application` | Business rules: auth, reports, search, matching orchestration, claims, notifications, moderation, retention, deletion, image sanitising, DTOs and validation | Domain, Matching, EF Core abstractions |
| `FindBack.Infrastructure` | EF Core `FindBackDbContext`, migrations, seeding, JWT factory, email providers, image storage, job worker | Application |
| `FindBack.Api` | HTTP endpoints, auth configuration, error handling, rate limiting, security headers, OpenAPI, public HTML pages | Infrastructure |

## Key flows

### Report submission and background matching
```mermaid
sequenceDiagram
  participant App
  participant API
  participant DB
  participant Worker
  App->>API: POST /api/reports/lost
  API->>DB: insert report + status history + BackgroundJob(match-report)
  API-->>App: 201 Created (immediately)
  API->>Worker: signal
  Worker->>DB: claim job
  Worker->>DB: load blocked candidates (opposite type, open, same/related category, date window, or same identifier hash)
  Worker->>Worker: MatchEngine.ScoreAll
  Worker->>DB: upsert Match rows, invalidate stale ones, add notifications (dedupe keys)
  Worker->>DB: job Succeeded (or retry with back-off, Failed after 5)
  App->>API: GET /api/reports/lost/{id}/matches
```

### Claim and contact exchange
1. A user submits `POST /api/claims` (message, an answer to each of the finder's 1–3 questions, and optionally the serial or document number). The number is compared by keyed hash; only the result is kept. `ClaimPolicy` allows two attempts per report, the second a day after a rejection. The report owner is notified.
2. The owner marks each answer as matching or not, sees the result of the number check and how the claimant has claimed before, and accepts or rejects. Accepting needs a match for every answer. Accepting copies both parties' contact details to the claim and moves the report to *Claimed*.
3. Only then does `GET /api/claims/{id}/contact` return both parties' names and the contact details each chose to share (possibly none), with a safety reminder. Every view is audited. The two can write to each other in the app. Moderators can read that conversation only if one of them reports the claim.
4. When they meet, the person receiving the item shows a single-use code and the person giving it enters the code. That marks the report *Recovered*; the owner can also do it by hand. The report leaves search and matching, and the claimant is notified. Contact details stay available for 14 more days. They are erased at once if the claim ends or the report is deleted.

## Matching configuration

The active configuration lives in the single-row `MatchingConfigurations` table, seeded with the proposal's Table 5 values. Administrators change it in **Admin console → Matching**, or with `PUT /api/admin/matching-settings`:

| Setting | Default | Meaning |
|---|---|---|
| `textWeight`, `categoryWeight`, `locationWeight`, `attributeWeight`, `dateWeight` | 0.30, 0.20, 0.20, 0.15, 0.15 | Must sum to 1 (validated on server and client) |
| `threshold` (θ) | 0.55 | Minimum composite score for a stored candidate |
| `dateWindowDays` (T_max) | 30 | Date-proximity scale and blocking window |
| `dateToleranceDays` | 2 | A found date this many days before the lost date is still accepted |
| `locationRadiusKm` (D_max) | 5 | Distance at which location similarity reaches 0 |
| `relatedCategoryScore` | 0.5 | S_cat for different categories in the same parent group |
| `maxCandidatesPerReport` | 20 | Maximum *new* candidates stored per run |

Saving enqueues a `recompute-all-matches` job. Every match stores a `SettingsVersion` hash of the configuration that produced it. All values are **initial experimental values, not validated results**; see `docs/evaluation/matching-evaluation-results.md`.

Code: `backend/src/FindBack.Matching/ComponentScorers.cs` and `MatchEngine.cs`.

## Cross-cutting concerns

- **Authorisation:** a fallback policy requires authentication on every endpoint unless `[AllowAnonymous]`. The Admin policy requires the `Admin` role. Ownership is checked inside services; other users' private resources return 404 rather than 403, so their existence isn't confirmed.
- **Validation:** DataAnnotations on request DTOs give 400 `validation_failed` problem details with field errors. Business rules raise `AppException`, mapped to RFC 9457 problem details with a stable `code`.
- **Idempotency:** unique `(LostItemId, FoundItemId)` on matches and `(UserId, DedupeKey)` on notifications. Duplicate pending jobs are not enqueued twice.
- **Observability:** JSON console logs in production, with no request bodies, tokens or personal data logged; health checks; failed jobs in the admin console.
