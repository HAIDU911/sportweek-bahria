-- Catalog management by operators (Scorer): create/edit/deactivate/delete sports, delete UNUSED draft tournaments.
-- History stays protected: FKs are RESTRICT, so a sport/tournament with teams or fixtures can never be deleted.
grant insert, update, delete on public.sports to sportsweek_api;
grant delete on public.tournaments to sportsweek_api;

drop policy if exists api_all_sports on public.sports;
create policy api_all_sports on public.sports for all to sportsweek_api using (true) with check (true);
