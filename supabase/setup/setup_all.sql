-- ===========================================================================================
-- SportsWeek Manager — complete database setup (8 migrations, NO demo/seed data)
-- Paste into Supabase Dashboard → SQL Editor → New query → Run.  Run it ONCE on an empty project.
-- (If you ever need to re-run it, first reset: drop schema public cascade; create schema public;  — destroys all data.)
-- API role password is a placeholder — replace CHANGE_ME_BEFORE_APPLYING before running.
-- ===========================================================================================

-- ---------------------------------------------------------------- 0001_schema.sql
-- SportsWeek Manager — core schema (Supabase PostgreSQL)
-- Conventions: UUID keys, UTC timestamptz, restrictive FKs for history, optimistic `version`,
-- nullable tenant_id on tenant-owned tables (tenant-READY only; NOT multi-tenant until isolation is implemented & tested).

create extension if not exists pgcrypto;

create table public.profiles (
  id               uuid primary key,                      -- = Supabase auth user id (JWT "sub")
  google_subject   text unique,
  email            text not null,
  email_normalized text not null unique,                  -- canonical (gmail dots/+tags removed) → blocks duplicate/alias accounts
  display_name     text not null,
  avatar_url       text,
  role             text not null default 'Captain' check (role in ('Captain','Scorer','Stakeholder','Admin')),
  role_source      text not null default 'default:captain',
  email_verified   boolean not null default false,
  is_active        boolean not null default true,
  last_sign_in_at  timestamptz,
  tenant_id        uuid,
  created_at       timestamptz not null default now(),
  updated_at       timestamptz not null default now()
);
create index ix_profiles_role on public.profiles(role);
create index ix_profiles_created on public.profiles(created_at desc);

create table public.sports (
  id          uuid primary key default gen_random_uuid(),
  name        text not null unique,
  slug        text not null unique,
  description text,
  min_players int not null default 1 check (min_players >= 1),
  max_players int not null default 15 check (max_players >= min_players),
  scoring_kind text not null default 'generic',
  is_active   boolean not null default true,
  tenant_id   uuid,
  created_at  timestamptz not null default now()
);

create table public.tournaments (
  id                 uuid primary key default gen_random_uuid(),
  sport_id           uuid not null references public.sports(id) on delete restrict,
  name               text not null,
  status             text not null default 'Draft'
                     check (status in ('Draft','RegistrationOpen','RegistrationClosed','InProgress','Completed','Cancelled')),
  registration_open  boolean not null default false,
  starts_at          timestamptz,
  ends_at            timestamptz,
  timezone           text not null default 'Asia/Karachi',
  team_limit         int check (team_limit is null or team_limit between 2 and 64),
  third_place_match  boolean not null default false,
  match_duration_min int not null default 60,
  version            int not null default 1,              -- optimistic concurrency
  tenant_id          uuid,
  created_at         timestamptz not null default now(),
  unique (sport_id, name)
);
create index ix_tournaments_status on public.tournaments(status);

create table public.teams (
  id               uuid primary key default gen_random_uuid(),
  tournament_id    uuid not null references public.tournaments(id) on delete restrict,
  owner_id         uuid not null references public.profiles(id) on delete restrict,
  name             text not null,
  name_normalized  text not null,
  department       text not null,
  status           text not null default 'Pending' check (status in ('Pending','Approved','Rejected','Withdrawn')),
  rejection_reason text,
  idempotency_key  text not null,
  version          int not null default 1,
  tenant_id        uuid,
  created_at       timestamptz not null default now(),
  updated_at       timestamptz not null default now(),
  unique (tournament_id, name_normalized),                -- duplicate team name in a tournament
  unique (owner_id, idempotency_key)                      -- safe retries
);
create index ix_teams_tournament_status on public.teams(tournament_id, status);
create index ix_teams_owner on public.teams(owner_id);
create index ix_teams_created on public.teams(created_at desc);

create table public.team_players (
  id                    uuid primary key default gen_random_uuid(),
  team_id               uuid not null references public.teams(id) on delete restrict,
  tournament_id         uuid not null references public.tournaments(id) on delete restrict,
  full_name             text not null,
  enrollment_no         text not null,
  enrollment_normalized text not null,
  department            text not null,
  tenant_id             uuid,
  created_at            timestamptz not null default now(),
  unique (tournament_id, enrollment_normalized)           -- one player, one team per tournament
);
create index ix_players_team on public.team_players(team_id);
create index ix_players_department on public.team_players(department);

create table public.fixtures (
  id              uuid primary key default gen_random_uuid(),
  tournament_id   uuid not null references public.tournaments(id) on delete restrict,
  round           int not null check (round >= 1),
  slot            int not null check (slot >= 1),
  is_third_place  boolean not null default false,
  home_team_id    uuid references public.teams(id) on delete restrict,
  away_team_id    uuid references public.teams(id) on delete restrict,
  status          text not null default 'Pending'
                  check (status in ('Pending','Ready','Scheduled','Live','Completed','Walkover','DoubleForfeit','Abandoned','Bye')),
  winner_team_id  uuid references public.teams(id) on delete restrict,
  home_score      int check (home_score is null or home_score >= 0),
  away_score      int check (away_score is null or away_score >= 0),
  detail          jsonb not null default '{}'::jsonb,     -- sport-specific scoring detail
  venue           text,
  starts_at       timestamptz,
  ends_at         timestamptz,
  version         int not null default 1,
  tenant_id       uuid,
  created_at      timestamptz not null default now(),
  unique (tournament_id, round, slot, is_third_place),
  check (home_team_id is null or away_team_id is null or home_team_id <> away_team_id),
  check (winner_team_id is null or winner_team_id in (home_team_id, away_team_id))
);
create index ix_fixtures_tournament_status on public.fixtures(tournament_id, status);
create index ix_fixtures_time on public.fixtures(starts_at);

create table public.audit_events (
  id             uuid primary key default gen_random_uuid(),
  occurred_at    timestamptz not null default now(),
  actor_id       uuid,                                    -- deliberately NO foreign key: audit history must survive profile deletion/cascades
  action         text not null,
  entity_type    text,
  entity_id      text,
  result         text not null default 'success',
  correlation_id text,
  ip_address     text,
  metadata       jsonb,
  tenant_id      uuid
);
create index ix_audit_time on public.audit_events(occurred_at desc);
create index ix_audit_actor on public.audit_events(actor_id, occurred_at desc);
create index ix_audit_action on public.audit_events(action, occurred_at desc);

create table public.notifications (
  id          uuid primary key default gen_random_uuid(),
  user_id     uuid not null references public.profiles(id) on delete cascade,
  type        text not null,
  title       text not null,
  body        text,
  entity_type text,
  entity_id   text,
  read_at     timestamptz,
  tenant_id   uuid,
  created_at  timestamptz not null default now()
);
create index ix_notifications_user on public.notifications(user_id, created_at desc);

create table public.email_outbox (
  id               uuid primary key default gen_random_uuid(),
  to_email         text not null,
  template         text not null,
  payload          jsonb not null default '{}'::jsonb,
  status           text not null default 'queued' check (status in ('queued','sent','failed')),
  retry_count      int not null default 0,
  next_attempt_at  timestamptz not null default now(),
  idempotency_key  text not null unique,
  entity_type      text,
  entity_id        text,
  failure_reason   text,                                  -- redacted: never store secrets/stack traces
  created_at       timestamptz not null default now(),
  sent_at          timestamptz
);
create index ix_outbox_due on public.email_outbox(status, next_attempt_at);


-- ---------------------------------------------------------------- 0002_audit_protection.sql
-- Audit history is append-only: block UPDATE/DELETE/TRUNCATE for every role, including the API's own credential.
create or replace function public.audit_events_block_mutation() returns trigger
language plpgsql as $$
begin
  raise exception 'audit_events is append-only (% blocked)', tg_op using errcode = '42501';
end $$;

create trigger trg_audit_no_update_delete
  before update or delete on public.audit_events
  for each row execute function public.audit_events_block_mutation();

create trigger trg_audit_no_truncate
  before truncate on public.audit_events
  for each statement execute function public.audit_events_block_mutation();

-- Completed history cannot be deleted by ordinary operations.
create or replace function public.fixtures_protect_history() returns trigger
language plpgsql as $$
begin
  if old.status in ('Completed','Walkover','DoubleForfeit','Abandoned','Bye') then
    raise exception 'resolved fixtures cannot be deleted' using errcode = '42501';
  end if;
  return old;
end $$;

create trigger trg_fixtures_protect_history
  before delete on public.fixtures
  for each row execute function public.fixtures_protect_history();


-- ---------------------------------------------------------------- 0003_public_views.sql
-- SAFE PUBLIC PROJECTIONS. These are the only objects exposed to the `anon` role.
-- They contain no emails, phones, enrollment numbers, rosters, notifications, audit data or tokens.
-- Views run with the owner's rights (default) so base-table RLS can stay fully closed.

create view public.public_sport_view as
select id, name, slug, description from public.sports where is_active;

create view public.public_tournament_summary as
select t.id, t.name, t.sport_id, s.name as sport_name, t.status, t.registration_open,
       t.starts_at, t.ends_at, t.timezone, t.team_limit,
       (select count(*) from public.teams x where x.tournament_id = t.id and x.status = 'Approved')::int as approved_teams,
       (select count(*) from public.fixtures f where f.tournament_id = t.id and f.status <> 'Bye')::int as fixtures_total,
       (select count(*) from public.fixtures f where f.tournament_id = t.id and f.status in ('Completed','Walkover'))::int as fixtures_completed
from public.tournaments t join public.sports s on s.id = t.sport_id
where t.status <> 'Draft' and s.is_active;

create view public.public_fixture_view as
select f.id, f.tournament_id, f.round, f.slot, f.is_third_place, f.status,
       h.name as home_team, a.name as away_team, f.home_score, f.away_score,
       w.name as winner_team, f.venue, f.starts_at
from public.fixtures f
join public.tournaments t on t.id = f.tournament_id and t.status <> 'Draft'
left join public.teams h on h.id = f.home_team_id
left join public.teams a on a.id = f.away_team_id
left join public.teams w on w.id = f.winner_team_id;

create view public.public_team_directory as
select tm.id, tm.name, tm.department, s.name as sport_name, t.name as tournament_name, t.id as tournament_id
from public.teams tm
join public.tournaments t on t.id = tm.tournament_id
join public.sports s on s.id = t.sport_id
where tm.status = 'Approved' and t.status <> 'Draft';

-- 3 points per win (completed or walkover), attributed to the winning team's department.
create view public.public_leaderboard_view as
select tm.department,
       (count(f.id) * 3)::int as points,
       count(f.id)::int as matches_won,
       (select count(*) from public.teams x where x.department = tm.department and x.status = 'Approved')::int as teams_approved
from public.teams tm
left join public.fixtures f on f.winner_team_id = tm.id and f.status in ('Completed','Walkover')
where tm.status = 'Approved'
group by tm.department;

revoke all on public.public_sport_view, public.public_tournament_summary, public.public_fixture_view,
              public.public_team_directory, public.public_leaderboard_view from public, anon, authenticated;
grant select on public.public_sport_view, public.public_tournament_summary, public.public_fixture_view,
                public.public_team_directory, public.public_leaderboard_view to anon, authenticated;


-- ---------------------------------------------------------------- 0004_rls.sql
-- Row Level Security: defence in depth. ASP.NET authorization remains mandatory.
-- Base tables are CLOSED to anon/authenticated (RLS on, no permissive policy), so a leaked anon key reads nothing.
-- The API connects with a server-only credential; the Supabase service-role key never reaches a browser.

alter table public.profiles       enable row level security;
alter table public.sports         enable row level security;
alter table public.tournaments    enable row level security;
alter table public.teams          enable row level security;
alter table public.team_players   enable row level security;
alter table public.fixtures       enable row level security;
alter table public.audit_events   enable row level security;
alter table public.notifications  enable row level security;
alter table public.email_outbox   enable row level security;

alter table public.profiles       force row level security;
alter table public.audit_events   force row level security;

revoke all on all tables in schema public from anon, authenticated;
grant select on public.public_sport_view, public.public_tournament_summary, public.public_fixture_view,
                public.public_team_directory, public.public_leaderboard_view to anon, authenticated;

-- A signed-in user may read ONLY their own profile and notifications directly (e.g. via Supabase client).
grant select on public.profiles, public.notifications to authenticated;
create policy profiles_self_read on public.profiles for select to authenticated using (id = auth.uid());
create policy notifications_self_read on public.notifications for select to authenticated using (user_id = auth.uid());
-- Intentionally NO write policies for anon/authenticated: all mutations go through the ASP.NET API.


-- ---------------------------------------------------------------- 0005_api_role.sql
-- Least-privilege database role for the ASP.NET API (replace the password; store it in a secret manager).
-- The API needs read/write on business tables and INSERT-only on audit_events. It never needs DDL or auth schema access.
do $$ begin
  if not exists (select from pg_roles where rolname = 'sportsweek_api') then
    create role sportsweek_api login password 'CHANGE_ME_BEFORE_APPLYING' nosuperuser nocreatedb nocreaterole noinherit;
  end if;
end $$;

-- Always (re)set the password so re-running this script can never leave a stale one behind.
alter role sportsweek_api with login password 'CHANGE_ME_BEFORE_APPLYING';

grant usage on schema public to sportsweek_api;
grant select, insert, update on public.profiles, public.teams, public.team_players, public.fixtures,
      public.notifications, public.email_outbox to sportsweek_api;
grant select on public.sports, public.tournaments to sportsweek_api;
grant select, insert on public.audit_events to sportsweek_api;          -- append-only: no update/delete grant
grant select on public.public_sport_view, public.public_tournament_summary, public.public_fixture_view,
                public.public_team_directory, public.public_leaderboard_view to sportsweek_api;
grant select, update on public.tournaments to sportsweek_api;           -- row lock (SELECT ... FOR UPDATE) requires UPDATE privilege

-- RLS is enabled; the API role is explicitly allowed through (it is the trusted, authorised backend).
create policy api_all_profiles   on public.profiles      for all to sportsweek_api using (true) with check (true);
create policy api_all_teams      on public.teams         for all to sportsweek_api using (true) with check (true);
create policy api_all_players    on public.team_players  for all to sportsweek_api using (true) with check (true);
create policy api_all_fixtures   on public.fixtures      for all to sportsweek_api using (true) with check (true);
create policy api_all_notif      on public.notifications for all to sportsweek_api using (true) with check (true);
create policy api_all_outbox     on public.email_outbox  for all to sportsweek_api using (true) with check (true);
create policy api_all_sports     on public.sports        for select to sportsweek_api using (true);
create policy api_all_tournament on public.tournaments   for all to sportsweek_api using (true) with check (true);
create policy api_audit_select   on public.audit_events  for select to sportsweek_api using (true);
create policy api_audit_insert   on public.audit_events  for insert to sportsweek_api with check (true);


-- ---------------------------------------------------------------- 0006_ops_and_feed.sql
-- Operations support: explicit bracket links on fixtures, richer public live feed, notification/ops grants.
alter table public.fixtures
  add column next_round int, add column next_slot int, add column next_is_home boolean not null default false,
  add column loser_next_round int, add column loser_next_slot int, add column loser_next_is_home boolean not null default false,
  add column updated_at timestamptz not null default now();

create index ix_fixtures_status_time on public.fixtures(status, starts_at);

-- Live/today/latest feed for the public home page. No private columns.
create view public.public_fixture_feed as
select f.id, f.tournament_id, t.name as tournament_name, s.name as sport_name, f.round, f.slot, f.is_third_place, f.status,
       h.name as home_team, h.department as home_department, a.name as away_team, a.department as away_department,
       f.home_score, f.away_score, w.name as winner_team, f.venue, f.starts_at,
       f.detail->>'period' as live_period, f.detail->>'clock' as live_clock,
       f.updated_at
from public.fixtures f
join public.tournaments t on t.id = f.tournament_id and t.status <> 'Draft'
join public.sports s on s.id = t.sport_id
left join public.teams h on h.id = f.home_team_id
left join public.teams a on a.id = f.away_team_id
left join public.teams w on w.id = f.winner_team_id
where f.status <> 'Bye';

revoke all on public.public_fixture_feed from public, anon, authenticated;
grant select on public.public_fixture_feed to anon, authenticated, sportsweek_api;

-- Regeneration deletes only UNRESOLVED fixtures (trigger fixtures_protect_history blocks resolved ones).
grant delete on public.fixtures to sportsweek_api;
grant insert on public.tournaments to sportsweek_api;
grant insert on public.notifications to sportsweek_api;

-- Roster limits are public information the registration form needs (min/max players of the sport).
create or replace view public.public_tournament_summary as
select t.id, t.name, t.sport_id, s.name as sport_name, t.status, t.registration_open,
       t.starts_at, t.ends_at, t.timezone, t.team_limit,
       (select count(*) from public.teams x where x.tournament_id = t.id and x.status = 'Approved')::int as approved_teams,
       (select count(*) from public.fixtures f where f.tournament_id = t.id and f.status <> 'Bye')::int as fixtures_total,
       (select count(*) from public.fixtures f where f.tournament_id = t.id and f.status in ('Completed','Walkover'))::int as fixtures_completed,
       s.min_players, s.max_players
from public.tournaments t join public.sports s on s.id = t.sport_id
where t.status <> 'Draft' and s.is_active;


-- ---------------------------------------------------------------- 0007_catalog_admin.sql
-- Catalog management by operators (Scorer): create/edit/deactivate/delete sports, delete UNUSED draft tournaments.
-- History stays protected: FKs are RESTRICT, so a sport/tournament with teams or fixtures can never be deleted.
grant insert, update, delete on public.sports to sportsweek_api;
grant delete on public.tournaments to sportsweek_api;

drop policy if exists api_all_sports on public.sports;
create policy api_all_sports on public.sports for all to sportsweek_api using (true) with check (true);


-- ---------------------------------------------------------------- 0008_logic_fixes.sql
-- Logic fixes found in the pre-production audit.
-- 1) Rejected/withdrawn teams must FREE their players and team name (previously locked forever).
-- 2) A captain may hold only ONE active (Pending/Approved) team per tournament — enforced by the database, race-safe.

alter table public.team_players add column is_active boolean not null default true;
alter table public.team_players drop constraint team_players_tournament_id_enrollment_normalized_key;
create unique index ux_team_players_active_enrollment_normalized
  on public.team_players (tournament_id, enrollment_normalized) where is_active;

alter table public.teams drop constraint teams_tournament_id_name_normalized_key;
create unique index ux_teams_active_name on public.teams (tournament_id, name_normalized) where status in ('Pending','Approved');
create unique index ux_teams_one_active_per_owner on public.teams (tournament_id, owner_id) where status in ('Pending','Approved');

create or replace function public.teams_sync_player_activity() returns trigger
language plpgsql as $$
begin
  update public.team_players set is_active = (new.status in ('Pending','Approved')) where team_id = new.id;
  return new;
end $$;

create trigger trg_teams_sync_player_activity
  after update of status on public.teams
  for each row when (old.status is distinct from new.status)
  execute function public.teams_sync_player_activity();

