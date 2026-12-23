# Security controls and OWASP mapping

Misuse by people (fake claimants, scams, stalking) is covered in [threat-model.md](threat-model.md).

No claim of compliance with any standard is made. This maps implemented controls to the OWASP Top 10 (2021) categories cited by the proposal (p.15).

| OWASP category | Controls |
|---|---|
| A01 Broken access control | Fallback policy: all endpoints authenticated unless explicitly anonymous; Admin policy on `/api/admin/*`; ownership checks in every service; 404 for other users' private resources; contact details and messages only to the two parties of an accepted claim (moderators can read messages only after one of them reported the claim, and each read is audited); photos of documents only to the owner, moderators and the accepted claimant; sharing ends when the claim ends, the report is deleted, or 14 days after recovery; images served only through an authorised endpoint with the same visibility as the report |
| A02 Cryptographic failures | HTTPS + HSTS outside Development; passwords are held by Firebase Authentication, never by FindBack; HMAC-SHA256 for identifiers, one-time codes and refresh tokens, with the key outside the DB; JWT HS256 with a ≥ 32-byte key from configuration |
| A03 Injection | EF Core parameterised queries only; no raw SQL with user input; JSON API; server HTML pages encode all values |
| A04 Insecure design | Privacy by default (no contact on listings, withheld details, no location); matcher can't be used as an oracle for withheld details; rate limits; single-use codes with attempt limits |
| A05 Security misconfiguration | Security headers (CSP, X-Frame-Options, nosniff, Referrer-Policy, Permissions-Policy); CORS limited to configured admin origins; Swagger only in Development; startup refuses `DEV-ONLY` keys outside Development; problem details hide stack traces |
| A06 Vulnerable components | Current LTS/stable versions pinned (central package management, exact npm versions); `dotnet list package --vulnerable` and `npm audit` run in CI on every push and fail it |
| A07 Identification & authentication failures | Credentials, email confirmation, password reset, lockout and SMS abuse protection are Firebase Authentication's (see `firebase-auth.md`). The API accepts only Firebase ID tokens it has verified itself (RS256 against Google's keys, issuer and audience `find-back-app`, lifetime, subject, sign-in time); links accounts only by a Firebase-verified email; requires a sign-in under 5 minutes old to delete an account; keeps the proof-of-work check on the exchange; refresh rotation with reuse detection; logout-all and deactivation invalidate access tokens via the security stamp |
| A08 Software & data integrity | Images validated by content and re-written with only the parts needed to show the picture (nothing after the end-of-image marker); no deserialisation of untrusted types; signed release builds with owner-controlled keys |
| A09 Logging & monitoring failures | Audit log for admin actions and key events; structured JSON logs without PII; failed jobs visible; health checks |
| A10 SSRF | The server makes no outbound requests based on user input (SMTP host is configuration) |

## Secrets

| Secret | Where it comes from |
|---|---|
| `Jwt:SigningKey` | Environment variable / secret store (`Jwt__SigningKey`) |
| `Security:IdentifierHmacKey` | Environment variable / secret store. **Rotating it breaks identifier matching for existing reports** (they would need re-entry) |
| `ConnectionStrings:FindBack` | Environment variable / secret store |
| `Email:SmtpUser`, `Email:SmtpPassword` | Environment variable / secret store |
| `Seed:AdminEmail` | Bootstrap administrator; linked on that person's first Firebase sign-in |
| Proof-of-work challenge signatures | Derived from `Security:IdentifierHmacKey` (separate HMAC purpose label) |

Nothing above is committed. `appsettings.Development.json` contains clearly labelled **public development placeholders**, which the API refuses to use outside Development.

## Open security items before launch

- Run the API tests against SQL Server as well (they use SQLite).
- Run a basic DAST scan (for example OWASP ZAP baseline) against a staging deployment.
- Decide on a WAF/reverse proxy and list it in `ReverseProxy:KnownProxies` or `KnownNetworks`. The API refuses to start with `ReverseProxy:Enabled=true` and no proxy listed, because anyone could then fake their address and bypass the per-IP limits.
- Penetration test or security review appropriate to the operator's risk appetite.

## Browser clients
- User web app: access token in memory; refresh token in an HttpOnly, Secure, SameSite=Strict cookie scoped to `/api/auth`. CSP `default-src 'self'` with no inline scripts; fonts self-hosted.
- Admin console: access token in memory; refresh token in an HttpOnly, Secure, SameSite=Strict cookie (`fb_rt_admin`, path `/api/auth`) that the API sets when the console sends `X-FindBack-Client: admin`. Non-admin sign-ins are refused and the session revoked at once. `robots.txt` disallows everything.
- CORS: only `Cors:AdminOrigins` and `Cors:WebOrigins`, credentials allowed for those origins only.

## Automated abuse and AI crawlers
Goal: keep automated accounts, credential stuffing and bulk harvesting out, and refuse AI training and answer-engine crawlers, without third-party CAPTCHAs that track users. No technique stops a determined, well-resourced bot. The layers below raise the cost and make abuse visible.

| Layer | Where | What it does | Configuration |
|---|---|---|---|
| **Proof-of-work bot check** | API (`BotProtection.cs`), web, admin (`frontend/shared/pow.ts`) | `GET /api/challenge` returns `SHA-256(salt + n)` for a secret `n ≤ MaxNumber`, HMAC-signed with an expiry. The client brute-forces `n` (measured with the shared solver in V8 on the development machine: mean 143 ms, worst of 20 runs 358 ms at `MaxNumber` 50,000) and sends the solution in `X-FindBack-Proof`. The server checks signature, expiry and hash, and rejects reuse. Required on the Firebase sign-in exchange (`POST /api/auth/firebase`). Firebase protects its own sign-up and SMS endpoints (rate limits, reCAPTCHA for phone sign-in). No cookies, no third party, no personal data. | `BotProtection:ProofOfWorkEnabled`, `MaxNumber` (raise under attack), `ChallengeTtlSeconds` |
| **Honeypot fields** | Web forms (`X-FindBack-Hp`), API deletion page (`website` field) | A field people never see; form-filling bots often complete it. Requests with it filled are refused (API) or silently ignored (deletion page) | — |
| **Form timing token** | `/account-deletion` (script-free page) | Signed render timestamp; submissions faster than `MinFormSeconds` or older than 2 h are ignored with the same response | `BotProtection:MinFormSeconds` |
| **Rate limits** | API | Auth endpoints 10 / 5 min per IP; challenges 30 / 5 min per IP; search 60 / min per user (anti-harvesting); writes 60 / 10 min; uploads 30 / 10 min; global 300 / min | `RateLimits:*` |
| **Report limits** | API (`ReportService`) | A near-duplicate of one's own open report is refused (word overlap ≥ 0.85, unless the serial numbers differ); 10 reports / 24 h and 20 open per user. Parallel requests of one user are handled one at a time, so a burst cannot slip through | `Abuse:DuplicateSimilarity`, `MaxReportsPerDay`, `MaxOpenReportsPerUser` |
| **Claim limits** | API (`ClaimPolicy`) | The finder's 1–3 questions must be answered; two attempts per report, the second 24 h after a rejection; 5 open claims per user; the finder sees earlier attempts and answers. A claim marked as fraudulent rules out another attempt | `Abuse:MaxClaimAttemptsPerReport`, `ClaimRetryCooldownHours`, `MaxPendingClaimsPerUser` |
| **New accounts** | API | In the first 24 h: 3 reports a day and 2 open claims | `Abuse:ProbationHours`, `ProbationMaxReportsPerDay`, `ProbationMaxPendingClaims` |
| **Messages and hand-over codes** | API | 50 messages per person, claim and day. Codes are stored as a keyed hash, work once, expire after 60 min and allow a limited number of wrong entries | `Abuse:MaxMessagesPerClaimPerDay`, `HandoverCodeMinutes` |
| **Alert limits** | API (`MatchingService`) | One match alert per report from the same account and 5 in total in 24 h; all matches stay listed. Agreeing serial numbers always alert | `Abuse:MaxMatchAlertsPerReportPerDay` |
| **Automatic hiding** | API (`FlagService`) | A report flagged by 3 different people is hidden until a moderator has reviewed the flags. People whose flag was dismissed do not count again | `Abuse:FlagsToHide` |
| **Take-down** | Admin console | Deactivating a user, or *Remove content*, removes their open reports and ends their claims | — |
| **Account lockout** | Firebase Authentication | Firebase throttles repeated failed sign-ins (`auth/too-many-requests`) | Firebase console |
| **Email verification** | API | Unverified accounts cannot sign in or post | — |
| **Content behind sign-in** | API | Search, listings and photos require an account, so anonymous crawlers see nothing | — |
| **AI / scraper user-agent blocking** | API middleware (`CrawlerBlockingMiddleware`) | 403 for GPTBot, ChatGPT-User, OAI-SearchBot, ClaudeBot, anthropic-ai, CCBot, Google-Extended, PerplexityBot, Bytespider, Amazonbot, Applebot-Extended, meta-externalagent, Diffbot, cohere-ai and about 40 others, plus python-requests, Go-http-client, headless browsers and empty user agents. `/robots.txt` stays readable. | `BotProtection:BlockedUserAgents` |
| **robots.txt** | API (`/robots.txt`: disallow all), web (`public/robots.txt`: AI crawlers disallowed everywhere; search engines may see only `/`, `/how-it-works`, `/privacy`), admin (disallow all) | Declares the policy for well-behaved crawlers | — |
| **TDM reservation** (W3C TDMRep) | `tdm-reservation: 1` header, `/.well-known/tdmrep.json`, `<meta name="tdm-reservation">` | Machine-readable opt-out from text-and-data mining | — |
| **ai.txt** | API and web `/ai.txt` | Opt-out for crawlers that read ai.txt | — |
| **`X-Robots-Tag` / meta robots** | API (all responses), web app (`noindex` set at runtime on signed-in pages) | `noindex, nofollow, noarchive, noimageindex, noai, noimageai` | — |

### Limits and what to watch
- User-agent blocking only stops crawlers that identify themselves. Disguised crawlers are handled by sign-in, rate limits and the proof-of-work check.
- Proof-of-work slows bulk sign-ups and credential stuffing; it does not stop a targeted human. Raise `MaxNumber` during an attack (cost grows linearly), and watch 429 and `bot_check_failed` rates in the logs.
- The replay cache is in memory per instance. With several API instances, use sticky sessions for `/api/auth/*` or a shared cache (for example Redis through `IDistributedCache`).
- Keep the crawler list current. New agents appear regularly; update `BotProtection:BlockedUserAgents` and `frontend/web/public/robots.txt` together.
