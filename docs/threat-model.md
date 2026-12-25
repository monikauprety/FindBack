# Threat model

Who could misuse FindBack, what stops them, and how we know. Technical attacks (injection, sessions, bots) are in [security.md](security.md).

**What we protect:** the item itself (it must not go to the wrong person), contact details and home addresses, documents in photos, and people's time.

**What we assume:** the person holding the item can look at it, and Firebase confirms email addresses and phone numbers correctly. FindBack cannot see the item and never decides who owns it.

Test names below are methods in `backend/tests/FindBack.Api.Tests` unless another place is given.

## 1. Fake claimant: wants an item that is not theirs

| What they try | Control | Checked by |
|---|---|---|
| Claim with a vague story | Found reports need 1–3 questions; every one must be answered, and the finder must mark every answer as matching before accepting | `A_found_report_needs_one_to_three_questions`, `B1_The_finders_question_must_be_answered`, `Every_answer_must_be_judged_as_matching_and_the_claimant_never_sees_the_judgement` |
| Guess again and again | Two attempts per report, the second a day after a rejection; withdrawing does not reset them; the finder sees the earlier answers | `B1_A_rejected_claimant_gets_one_retry_after_a_cooldown_and_no_more`, `B1_Withdrawing_or_being_released_does_not_reset_the_attempts` |
| Learn which answer was wrong | The claimant never sees the finder's judgement or the number check | `Every_answer_must_be_judged_as_matching_and_the_claimant_never_sees_the_judgement` |
| Invent a serial number | It is compared by keyed hash, and the finder sees match or no match | `The_claimants_serial_number_is_compared_but_neither_stored_nor_answered` |
| Claim many items at once | 5 open claims (2 in the first 24 hours), also for parallel requests; moderators can list one person's claims | `B1_Open_claims_are_capped_even_for_parallel_requests`, `New_accounts_have_lower_limits_for_a_day` |
| Collect the item in the owner's place | The receiver shows a single-use code that the giver enters | `The_receivers_single_use_code_closes_the_report`, `Hand_over_codes_expire_and_cannot_be_guessed` |

**Remaining risk:** someone who knows the owner may know the answers. Someone with several accounts gets two attempts with each. The code proves that the accepted claimant was there, not that they own the item.

## 2. Fake finder: pretends to have the item

| What they try | Control | Checked by |
|---|---|---|
| Ask for money or a "delivery fee" | Safety reminder with the contact details; either person can report the claim, and moderators can then read the messages | `Moderators_see_reported_claims_and_can_end_a_fraudulent_one` |
| Delete the report after being reported | The evidence of an undecided report is kept | `Deleting_a_report_does_not_destroy_the_evidence_of_a_reported_claim` |
| Pull contact details from many owners | Each person chooses what to share; the default is messages only; 5 open claims | `People_can_write_to_each_other_without_sharing_any_contact_details` |
| Look for the exact details to copy | Serial numbers never appear on a listing | Read-only review of `ReportService`, no automated test |

**Remaining risk:** the loser of an item is under pressure and may pay anyway. FindBack can warn but not prevent it.

## 3. Spammer: floods the service

| What they try | Control | Checked by |
|---|---|---|
| File many or copied reports | Near-duplicates refused; 10 reports a day (3 for new accounts) and 20 open | `B4_Identical_and_nearly_identical_reports_are_refused_even_in_parallel`, `B4_Reports_are_capped_per_day_and_deleting_does_not_reset_the_cap`, `New_accounts_have_lower_limits_for_a_day` |
| Trigger alerts for other people | One alert per account and report, 5 a day per report | `B4_One_account_causes_one_alert_per_report_and_a_report_gets_a_limited_number` |
| Post offensive content | Three flags hide a report until it is reviewed; moderators can remove everything of one user | `B4_Enough_flags_hide_a_report_until_a_moderator_has_reviewed_them` |
| Flood someone with messages | Messages only after acceptance, 50 a day per claim; the reporter can release the claim | `Messages_are_capped_and_removed_after_the_sharing_period` |

**Remaining risk:** many accounts multiply the limits. Three accounts acting together can hide an honest report until a moderator looks.

## 4. Harvester: collects personal data

| What they try | Control | Checked by |
|---|---|---|
| Copy listings in bulk | Sign-in, 60 searches a minute, proof-of-work at sign-in, crawler blocking | Proof-of-work timing in `security.md`; the rate limits have no automated test |
| Read contact details | Only the two people of an accepted claim | `Contact_details_are_shared_only_after_acceptance_and_only_with_the_two_parties` |
| Read documents in photos | Photos of documents are hidden from everyone but the owner, moderators and the accepted claimant | `Photos_of_documents_are_shown_only_to_an_accepted_claimant` |
| Read location data in photos | Metadata and trailing data are removed | `B6_Jpeg_metadata_is_removed_wherever_it_is_and_colour_information_kept`, `B6_Jpeg_data_after_the_end_marker_is_removed`, `B6_Png_text_private_chunks_and_trailer_are_removed` |

**Remaining risk:** a document number that is readable in a photo filed under another category is visible to signed-in users. The upload page asks people to cover it.

## 5. Stalker: wants to find or reach one person

| What they try | Control | Checked by |
|---|---|---|
| Find a home address on a listing | The form warns when a place looks like a home address | `warns about places that look like a home address` in `frontend/web/src/lib/helpers.test.ts` |
| Keep using contact details | Sharing ends when the claim ends, the report is deleted, or 14 days after the return; later profile changes are not passed on | `B2_Deleting_a_recovered_report_stops_contact_sharing`, `B2_Contact_sharing_expires_after_recovery_and_the_copy_is_erased`, `B2_Later_profile_changes_are_not_passed_on` |
| Lure someone with a false number | Only verified phone numbers are shared | `Only_a_verified_phone_number_is_shared` |
| Read messages as a moderator | Only if one of the two people reported the claim; every read is in the audit log | `Moderators_see_reported_claims_and_can_end_a_fraudulent_one` |

**Remaining risk:** FindBack cannot take back details that someone has already seen, and cannot protect people when they meet. The app advises a public place. The address warning is a hint: it misses some addresses and can be ignored.

## How strong this evidence is

The automated tests show that the rules work as written. They do not show that the rules stop real fraud: no real users, no penetration test, and no measurement of how often strangers can guess an answer.
