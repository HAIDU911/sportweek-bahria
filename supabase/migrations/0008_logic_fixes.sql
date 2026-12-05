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
