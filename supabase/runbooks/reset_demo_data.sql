-- ============================================================================
-- RESET DEMO / SEED DATA  (run as the database owner: Supabase SQL editor or psql as postgres)
--
-- Removes ONLY the tournaments created by supabase/seed.sql (names ending "(DEMO)") and everything under them:
-- fixtures, teams, players, and the notifications/emails about them.
-- KEEPS: real users (profiles), real tournaments, sports, and the append-only audit log (the database forbids erasing it).
-- Idempotent: safe to run twice. Takes a lock-free single transaction.
-- ============================================================================
begin;

create temp table _demo_t on commit drop as select id from public.tournaments where name like '%(DEMO)';
create temp table _demo_teams on commit drop as select id from public.teams where tournament_id in (select id from _demo_t);
create temp table _demo_fx on commit drop as select id from public.fixtures where tournament_id in (select id from _demo_t);

delete from public.notifications where entity_id in (select id::text from _demo_teams union all select id::text from _demo_fx);
delete from public.email_outbox  where entity_id in (select id::text from _demo_teams union all select id::text from _demo_fx);

-- Resolved fixtures are protected history; this one-off cleanup lifts the guard for the demo rows only, then restores it.
alter table public.fixtures disable trigger trg_fixtures_protect_history;
delete from public.fixtures     where tournament_id in (select id from _demo_t);
alter table public.fixtures enable trigger trg_fixtures_protect_history;

delete from public.team_players where tournament_id in (select id from _demo_t);
delete from public.teams        where tournament_id in (select id from _demo_t);
delete from public.tournaments  where id in (select id from _demo_t);

commit;

-- ---------------------------------------------------------------------------
-- OPTIONAL (uncomment): also remove the 6 seeded sports that no tournament uses. Sports in use are kept (FK protection).
-- Alternatively keep them: they are a normal catalog and can be edited in the app (Operator desk → Sports).
-- delete from public.sports s where s.slug in ('futsal','cricket','tug-of-war','chess','badminton','table-tennis')
--   and not exists (select 1 from public.tournaments t where t.sport_id = s.id);
-- ---------------------------------------------------------------------------
