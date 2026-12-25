# API reference

The machine-readable contract is **`docs/api/openapi.json`** (OpenAPI 3, saved from `/openapi/v1.json` of an API running in Development; save it again after changing an endpoint or DTO). In Development, Swagger UI is at `http://localhost:5080/swagger`. The document is exposed in other environments only if `OpenApi:Expose=true`. Shared TypeScript types live in `frontend/shared/api-types.ts`.

## Conventions

- JSON over HTTPS. Enums are strings (e.g. `"Lost"`, `"Active"`). Dates are `yyyy-MM-dd`; timestamps are UTC ISO-8601.
- Authentication: `Authorization: Bearer <accessToken>` (15 min). Renew with `POST /api/auth/refresh`; the response rotates the refresh token.
- **Errors** follow RFC 9457 problem details:
  ```json
  { "status": 400, "title": "One or more fields are invalid.", "code": "validation_failed",
    "errors": { "Title": ["The Title field is required."] }, "traceId": "..." }
  ```
  Stable `code` values include `validation_failed`, `registration_required`, `email_not_verified`, `invalid_firebase_token`, `invalid_refresh_token`, `not_found`, `forbidden`, `report_closed`, `duplicate_report`, `report_daily_limit`, `report_open_limit`, `report_under_review`, `claim_exists`, `claim_cooldown`, `claim_attempts_used`, `claim_limit`, `claim_closed`, `answers_do_not_match`, `already_reported`, `message_limit`, `no_handover`, `own_report`, `rate_limited`, `server_error`.
- **Pagination:** `?page=1&pageSize=20` (max 50). The response is `{ items, page, pageSize, totalCount, totalPages, hasNextPage }`.
- Another user's private resources return **404** (existence is not revealed).
- Rate limits (configurable): auth endpoints 10 requests / 5 min per IP; uploads 30 / 10 min per user; writes 60 / 10 min per user; global 300 / min.

## Endpoints

| Method & path | Auth | Purpose |
|---|---|---|
| `GET /api/auth/consent` | – | Current privacy-notice version to accept |
| `POST /api/auth/firebase` | – | `{idToken, fullName?, phoneNumber?, acceptPrivacyNotice?, consentVersion?}` → tokens. Exchanges a Firebase ID token; 409 `registration_required` until the details are sent on the first sign-in, 403 `email_not_verified` / `email_required` (see `firebase-auth.md`) |
| `POST /api/auth/refresh` | – | Rotate tokens |
| `POST /api/auth/logout` | user | `{refreshToken?, allDevices?}` |
| `GET/PUT /api/account` | user | Profile |
| `POST /api/account/phone/verify` | user | `{idToken}` of the caller's own Firebase user after a phone number was linked to it |
| `POST /api/account/delete` | user | `{idToken}` from a Firebase sign-in made in the last 5 minutes; anonymises the account |
| `GET /api/categories` | user | Active categories (with parent group) |
| `GET /api/places?q=` | user | Curated place suggestions |
| `GET /api/search?q=&type=&categoryId=&locationId=&area=&from=&to=&status=&sort=&page=` | user | Open reports, relevance or date order |
| `POST /api/reports/lost`, `PUT /api/reports/lost/{id}` | user | Create/update a lost report |
| `POST /api/reports/found`, `PUT /api/reports/found/{id}` | user | Create/update a found report; needs 1–3 `questions` |
| `GET /api/reports/mine` | user | Own reports with match/claim counts |
| `GET /api/reports/{lost\|found}/{id}` | user | Detail (owner-only fields for the owner) |
| `GET /api/reports/{type}/{id}/history` | owner/admin | Status history |
| `POST /api/reports/{type}/{id}/withdraw` · `/reactivate` · `/recovered` | owner | Status management |
| `DELETE /api/reports/{type}/{id}` | owner | Scrub and delete |
| `POST /api/reports/{type}/{id}/images` (multipart `file`) | owner | Upload JPEG/PNG ≤ 5 MB |
| `DELETE /api/reports/{type}/{id}/images/{imageId}` | owner | Remove a photo |
| `GET /api/images/{id}` | user | Image binary (same visibility as the report) |
| `GET /api/reports/{type}/{id}/matches` | owner | Candidates for a report, best first |
| `GET /api/reports/{type}/{id}/claims` | owner | Claims received |
| `GET /api/matches` · `POST /api/matches/{id}/respond` | user | All own candidates · `{response: Confirmed\|Dismissed\|Pending}` |
| `POST /api/claims` · `GET /api/claims` · `GET /api/claims/{id}` | user | Submit with one answer per question and an optional serial or document `number` (compared, never stored) · list own (sent and received) · detail |
| `POST /api/claims/{id}/accept` · `/reject` · `/release` | report owner | Decision with optional note and `answerMatches`, one true/false per answer; accepting needs true for all. Release takes back an acceptance |
| `POST /api/claims/{id}/withdraw` | claimant | |
| `GET /api/claims/{id}/contact` | the two parties | Contact details, **only after acceptance**; 403 once the claim ends, the report is deleted, or 14 days after recovery |
| `GET/POST /api/claims/{id}/messages` | the two parties | Conversation about an accepted claim |
| `POST /api/claims/{id}/handover-code` | who receives the item | New single-use code, shown when they meet |
| `POST /api/claims/{id}/handover` | who gives the item | `{code}` confirms the hand-over and closes the report |
| `POST /api/claims/{id}/report` | the two parties | `{reason}` asks moderators to look at the claim |
| `GET /api/notifications` · `GET /unread-count` · `POST /{id}/read` · `POST /read-all` | user | In-app notifications |
| `POST /api/flags` | user | Flag a report |
| `GET /api/dashboard` | user | Reports, matches, claims, unread count |
| `GET /api/admin/stats` | admin | Platform activity |
| `GET /api/admin/users` · `POST /users/{id}/deactivate\|reactivate\|remove-content\|delete` | admin | Account management. Deactivating also removes the user's open reports and ends their claims |
| `GET /api/admin/reports` · `GET /reports/{type}/{id}` (+`/history`) · `POST …/remove\|restore` | admin | Moderation |
| `POST /api/admin/images/{id}/remove` | admin | Remove an unsafe photo |
| `GET/POST/PUT /api/admin/categories` · `/places` | admin | Reference data |
| `GET /api/admin/flags` · `POST /flags/{id}/review` | admin | Flag review |
| `GET /api/admin/claims` · `GET /claims/{id}/messages` · `POST /claims/{id}/review` | admin | Claims by status, person or report · conversation, only of a reported claim · `{fraudulent, note}` |
| `GET /api/admin/audit` · `/jobs` · `POST /jobs/{id}/retry` | admin | Audit trail, background jobs |
| `GET/PUT /api/admin/matching-settings` | admin | Weights, threshold and windows |
| `GET /health/live`, `GET /health/ready` | – | Liveness / database readiness |
| `GET/POST /account-deletion`, `/account-deletion/confirm` | – | Web deletion request (HTML) |
| `GET /privacy` | – | Privacy notice template (HTML) |
