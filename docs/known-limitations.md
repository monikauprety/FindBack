# Known limitations and deferred features

## Limitations inherent in the approach (from proposal §9.2, still true)

1. Matching quality depends entirely on what users write; a two-word report cannot be matched reliably.
2. A high score means similar descriptions, not the same object. Identical items lost in the same place on the same day are indistinguishable (see the hard negatives in the evaluation).
3. Dates and places are often approximate. Tolerances and graded scores soften this but cannot remove it.
4. FindBack cannot verify ownership. The holder decides whether to hand over an item. Questions, serial numbers and hand-over codes make a false claim harder, not impossible: someone with several accounts gets two attempts with each. See [threat-model.md](threat-model.md).
5. Usefulness depends on adoption; with few reports there are few matches.
6. Matching was measured only on **generated** reports (weaker than the proposal's human-written plan). The metrics are not evidence of real-world performance. The tool is ready for human-written pairs, but none have been collected (`evaluation/README.md`).
7. Matching is attribute- and text-based. Accounts that share almost no vocabulary won't be connected; the synonym table is small and English-only.
8. Performance under load has not been measured.

## Not verified in the build environment

| Item | Why | What to do |
|---|---|---|
| API tests on SQL Server | The API tests run on SQLite; no SQL Server was available, so the `ReviewFixes` and `ClaimVerification` migrations have not been applied to a real database. `ClaimVerification` also moves old questions and answers into new columns | Apply the migrations to a staging copy with old data before production |
| Phone verification with a real text message | Needs a real phone and Firebase's SMS quota. The API side is tested with a stand-in for Firebase, and the screen was opened up to the sign-in step | Verify a number on the account page, also after a reload and with a number that another account uses |
| Search latency on SQL Server (NFR-01 ≈ 2 s target) | No database server | Seed a large dataset and time `/api/search` |
| Photo orientation after EXIF stripping | Needs real phone photos | Check portrait photos from several devices |
| Proof-of-work time in phone browsers | Not measured on a low-end phone | Time sign-in in a phone browser; lower `BotProtection:MaxNumber` if it exceeds ~2 s |
| Firebase sign-in: Facebook and phone | Email/password (with the confirmation link) and Google were checked by hand in the web app against the live API on 2026-12-15; Facebook and phone were not | Follow the checklist in `firebase-auth.md` and try both methods |

## Deferred features (documented, not implemented)

| Feature | Notes |
|---|---|
| Push notifications (FCM) | Abstraction in place (`IPushNotificationSender`, disabled). Needs web push (service worker, permission prompt with an explanation) and a device-token endpoint |
| Object-storage image provider | Implement `IImageStorage` for S3/Azure Blob for multi-instance hosting |
| Changing account email | Not built |
| Usability study and SUS | Not run; needs participants and approval |
| SQL Server Full-Text Search for keyword search | Current word-prefix `LIKE` search is adequate at moderate scale |
| Multiple background workers | Single-worker assumption |
| Several API instances | Rate limits and the per-user request lock are per process, so limits are looser with several instances |
| Email or push alerts for new messages | Messages and claim news appear in the app only |
| Terms of use document | Needed before public launch. **OWNER** |
| Age gate / parental consent | **OWNER** decision |
| Native mobile apps (Android, iOS) | Out of scope (proposal §1.7.2); the web app works in phone browsers |

## Out of scope (proposal §1.7.2 and §9.3)

Physical handling of items; legal ownership verification; law-enforcement integration; guaranteeing matches; payments or rewards; ML or image-recognition matching; integrations with external organisations; QR identification; advanced fraud detection; multilingual support; geospatial analytics and location-based alerting.
