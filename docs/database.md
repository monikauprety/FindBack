# Database

Microsoft SQL Server, managed with EF Core 10 migrations (`backend/src/FindBack.Infrastructure/Data/Migrations`). An idempotent script of all migrations is in `database/migrations.sql`.

## Entity relationship diagram

```mermaid
erDiagram
  AspNetUsers ||--o{ LostItems : reports
  AspNetUsers ||--o{ FoundItems : reports
  Categories ||--o{ Categories : "parent group"
  Categories ||--o{ LostItems : ""
  Categories ||--o{ FoundItems : ""
  Locations ||--o{ LostItems : ""
  Locations ||--o{ FoundItems : ""
  ReportStatuses ||--o{ LostItems : ""
  ReportStatuses ||--o{ FoundItems : ""
  LostItems ||--o{ ItemImages : ""
  FoundItems ||--o{ ItemImages : ""
  LostItems ||--o{ Matches : ""
  FoundItems ||--o{ Matches : ""
  LostItems ||--o{ Claims : ""
  FoundItems ||--o{ Claims : ""
  AspNetUsers ||--o{ Claims : claimant
  AspNetUsers ||--o{ Notifications : ""
  AspNetUsers ||--o{ ReportFlags : "flagged by"
  LostItems ||--o{ ReportFlags : ""
  FoundItems ||--o{ ReportFlags : ""
  AspNetUsers ||--o{ RefreshTokens : ""
```

## Tables

| Table | Purpose (proposal Table 4 + additions) | Notable constraints and indexes |
|---|---|---|
| `AspNetUsers` (+ Identity tables) | Users: name, email, phone, (no password: Firebase holds the credential; the Firebase user ID is in `AspNetUserLogins`), role (via `AspNetUserRoles`), account state, consent version, deactivation/deletion timestamps | Unique normalised email; index on `AccountState`, `CreatedAt` |
| `Categories` | Controlled list with one level of parent groups (groups give "related category" scoring) | Unique `Name`; self-FK `ParentId` |
| `Locations` | Named places with area and optional coordinates; `IsCurated` marks admin-maintained places, which reports share; a typed place belongs to one report and is deleted with it | Unique (`NormalizedName`, `NormalizedArea`) among curated places; CHECK on coordinate ranges |
| `ReportStatuses` | Reference rows 1–6: Active, Matched, Claimed, Recovered, Withdrawn, Removed | Fixed ids (seeded) |
| `LostItems`, `FoundItems` | Reports (separate entities as proposed). Structured attributes: colour, brand, model, material, size, marks; identifier HMAC + hint; normalised `SearchTitle`/`SearchText`; soft-delete flag; `HiddenPendingReview` (hidden by flags). Found adds holding arrangement/location, private withheld detail, 1–3 questions (JSON) | **Blocking index** (`StatusId`, `IsDeleted`, `CategoryId`, date); indexes on owner, `CreatedAt`, `LocationId`, `UniqueIdentifierHash`, `ClosedAt` |
| `ItemImages` | Image metadata; binary in the image store | Exactly one of `LostItemId`/`FoundItemId` (CHECK) |
| `Matches` | Candidate pair, composite and component scores, identifier flag, evidence JSON, overall state, each side's response, settings version | Unique (`LostItemId`, `FoundItemId`); CHECK `0 ≤ MatchScore ≤ 1` |
| `Claims` | Claim/contact requests, questions with answers and the reporter's judgement (JSON), result of the number check, decision note, hand-over code (hash) and time, report to moderators and its outcome, and a copy of the contact details shared at acceptance (erased when sharing ends) | Exactly one parent (CHECK); indexes by report and claimant |
| `ClaimMessages` | Conversation about an accepted claim; deleted with the report or 14 days after the claim ends, unless moderators still have to look at it | Index by claim |
| `Notifications` | In-app notifications with read flag | Unique (`UserId`, `DedupeKey`) for idempotency; index (`UserId`, `IsRead`, `CreatedAt`) |
| `ReportFlags` | Flags with reason, review status, outcome, reviewer | Exactly one parent (CHECK); index (`ReviewStatus`, `CreatedAt`) |
| `ReportStatusHistory` | Status transitions with actor and note (shown to the owner) | Index (`ItemType`, `ItemId`) |
| `AuditLogs` | Admin actions and significant events (ids and codes only) | Indexes on `Timestamp`, entity, actor |
| `RefreshTokens` | Hashed rotating refresh tokens | Unique `TokenHash` |
| `OneTimeCodes` | Hashed verification/reset/deletion codes with expiry and attempt count | Indexes (`UserId`, `Purpose`), `CodeHash` |
| `BackgroundJobs` | Durable matching jobs and failed-email records | Index (`Status`, `NextAttemptAt`) |
| `MatchingConfigurations` | Single row of active matching settings | Seeded with Table 5 values |

Delete behaviour is `NO ACTION` throughout. Reports and users are never hard-deleted by the application; they are scrubbed and anonymised, which avoids SQL Server multiple-cascade-path problems.

## Seed data

- **Migration seed (all environments):** 6 statuses, 9 category groups with 36 sub-categories (45 categories in total), the matching configuration.
- **Runtime seed:** the `User` and `Admin` roles. A bootstrap administrator is created only if `Seed:AdminEmail` is configured; it gets a Firebase link when that person first signs in with that email.
- **Development only** (`DevSeed:Enabled`, ASP.NET Core `Development` environment): demo accounts `admin@`, `alice@`, `bob@`, `carol@findback.test` (nobody can sign in as them, see SETUP.md section 6; created 30 days old, past the limits for new accounts), 7 curated places with **fictional** coordinates, and 4 lost / 3 found synthetic reports that produce demo matches. No real personal data.

## Migrations

```bash
cd backend
dotnet tool restore
# create a new migration after changing the model
dotnet ef migrations add <Name> -p src/FindBack.Infrastructure -s src/FindBack.Api -o Data/Migrations
# apply to the database in ConnectionStrings:FindBack
dotnet ef database update -p src/FindBack.Infrastructure -s src/FindBack.Api
# idempotent SQL script for DBAs / production pipelines
dotnet ef migrations script -p src/FindBack.Infrastructure -s src/FindBack.Api --idempotent -o ../database/migrations.sql
```

The test `ProxyAndSchemaTests.Migrations_are_in_sync_with_the_model` fails if the model changes without a migration.

## Notes on SQL Server specifics

- Keyword search uses normalised token columns with `LIKE '% token%'` (word-prefix). This behaves identically on SQL Server and SQLite (used in tests). For large collections, SQL Server Full-Text Search on `SearchText` is a drop-in optimisation (future work).
- `statusIds.Contains(...)` is translated with `OPENJSON`, which needs database compatibility level 130 or higher (SQL Server 2016+; Azure SQL default).
