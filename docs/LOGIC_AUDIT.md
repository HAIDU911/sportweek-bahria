# Logic audit — every business rule and the test that proves it

Found during the pre-production audit (🔧 = bug found and fixed). Test names are in `backend/Tests/*.cs` unless noted; DB = `supabase/tests/security_tests.sql`; E2E = `e2e/flows.mjs`.

## Ownership & roles
| Rule | Test |
|---|---|
| A captain can withdraw **only their own** team; others → 403; unknown id → 404 | `Captains_can_withdraw_only_their_own_team`, `A_captain_cannot_review_approve_or_withdraw_someone_elses_team` |
| A captain only ever lists their own teams (scope from token) | `A_captain_only_ever_lists_their_own_teams…` |
| Admin/Stakeholder cannot withdraw, register or review | `Admin_and_stakeholder_cannot_withdraw_register_or_review` |
| Only Scorer runs operations; Admin is read-only | `Only_scorers_can_run_operations_admin_is_read_only`, E2E "admin is read-only" |
| Only Scorer manages sports/drafts | `Only_scorers_manage_the_catalog` |
| Non-admins forbidden on every admin read | `Non_admins_are_forbidden_everywhere` |
| Elevated roles only from allowlist; unverified email never elevated; Gmail alias can't dodge | `Allowlists_control…`, `Unverified_email_never_receives_an_elevated_role`, `Gmail_dots_plus_tags…` |
| Captain/Admin/Scorer route isolation in the UI | `RequireRole guard` tests, E2E "captain cannot open the admin console" |

| 🔧 A client may only choose an *active role* the allowlists already grant its verified email; asking for anything else falls back to the primary role | `A_client_can_never_claim_a_role_it_was_not_granted`, `Provisioning_reports_every_allowed_role…` |
| Stakeholders see aggregate counts only (exact field whitelist) | `Insights_are_for_stakeholders_and_admins_only…` |
| The owner's real accounts map to Admin / Scorer / Captain; Gmail variants map to the same mailbox; lookalikes and unverified emails never elevate | `OwnerConfigurationTests` |
| 🔧 Database rows map onto records by name (snake_case, any order) — Dapper's own mapping would have failed on every query | `RecordMapperTests`, SQL harness `query_shapes.py` (44 queries) |

## Registration
| Rule | Test |
|---|---|
| 🔧 One active team per captain per tournament (DB-enforced, race-safe) | DB "one active team per captain", `A_second_active_team…_is_a_conflict` |
| 🔧 Rejected/withdrawn teams free their players **and** name for re-registration | DB "rejected team frees player and name", "withdrawn team deactivates its players" |
| An active player can't be in two teams of one tournament | DB "active player still protected" |
| 🔧 An idempotency key can't be replayed for a different tournament; same key + same tournament = same team | `Reusing_an_idempotency_key_for_another_tournament…`, `…replay_is_idempotent` |
| Closed/full/missing tournament; unverified or non-captain; roster size; field validation | `CaptainServiceTests` |
| 🔧 "My fixtures" matches by **team id** (a reused name can't leak another captain's match) | SQL harness `queries_ops_feed.py` |

## Review & lifecycle
| Rule | Test |
|---|---|
| Review only Pending; reject needs 5–300 char reason; stale version → 409; locked once fixtures exist | `Review_approves_rejects…`, `Review_is_locked_once_fixtures_exist`, `Rejected_and_withdrawn_teams_cannot_be_withdrawn_or_reviewed_again` |
| Review allowed after registration closes (before the draw); un-reviewed teams are not drawn | `Reviewing_after_registration_closed…`, `Pending_teams_are_not_seeded…` |
| Tournament transitions enforced; no reopen after fixtures | `Tournament_status_transitions_are_enforced` |
| Generation needs Closed registration, ≥2 approved teams, only once | `Generation_needs_closed_registration…` |
| Withdraw blocked once a tournament is Completed/Cancelled | `Withdrawing_after_a_tournament_finished…` |

## Matches
| Rule | Test |
|---|---|
| 🔧 Nothing is scheduled/started/scored unless the tournament is **InProgress** | `Nothing_can_be_scheduled_started_or_scored_unless…` |
| 🔧 A withdrawn team can't get a played result or start — walkover only | `A_withdrawn_team_cannot_be_given_a_played_result…` |
| 🔧 A team can't be in two live matches | `A_team_cannot_be_in_two_live_matches_at_once` |
| Live match can't be started twice/rescheduled | `A_live_match_cannot_be_started_twice_or_rescheduled` |
| Ties/negative/missing scores rejected; winner computed server-side; resolved results immutable | `AdvancementTests`, `Invalid_results_are_rejected…` |
| Stale version rejected, nothing saved | `Stale_version_is_rejected_and_nothing_is_saved`, SQL harness |
| Venue/team clashes + 30-min recovery | `Scheduling_detects_venue_and_team_clashes…`, `ScheduleClashTests`, E2E |
| Withdrawing a team that already advanced leaves a manual walkover, no phantom win | `Withdrawing_a_team_that_already_advanced…` |
| Regeneration keeps history, excludes withdrawn/eliminated, never replays | `RegenerationTests`, `Regeneration_excludes_withdrawn…` |
| ~2 500 randomized full tournaments keep all invariants | `Randomized_simulation_preserves_all_invariants` |

## Catalog & data lifecycle
| Rule | Test |
|---|---|
| Sport validation, duplicate names, slug safety | `Sports_are_validated…`, `Slugs_are_url_safe` |
| Roster limits freeze while teams exist; deactivate/describe still allowed | `Roster_limits_are_frozen…` |
| Sport with tournaments can't be deleted (deactivate instead); only unused drafts deletable | `A_sport_with_tournaments_cannot_be_deleted…`, `Only_unused_draft_tournaments…`, SQL `queries_catalog_email.py` |
| Demo reset removes only demo data; keeps users, real tournaments, audit; idempotent; guard restored | `supabase/runbooks` test (see README of runbook) |

## Privacy, audit, email
| Rule | Test |
|---|---|
| PII masked by default; reveal & sensitive export need reason and are audited; CSV formula injection blocked | `AdminDirectoryServiceTests`, `SecurityTests`, E2E |
| Audit log append-only, survives cascades | DB security tests |
| Email: verified users only, idempotent per event, backoff then give up, no header injection | `EmailPolicyTests`, SQL `queries_catalog_email.py` |

## Known limitations (not bugs, decisions)
Seeding is by registration time (no manual editor yet) · draws aren't valid for knockouts (chess needs a tiebreak rule) · the 60 s role cache means a revoked scorer keeps access up to a minute · Supabase Free pauses/ has no backups.
