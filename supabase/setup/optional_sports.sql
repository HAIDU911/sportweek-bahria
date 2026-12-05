-- OPTIONAL: the six standard Sports Week disciplines as real catalog entries (NOT demo data — no teams, no tournaments).
-- Skip this if you prefer to create sports yourself in the app (Operator desk -> Sports). Safe to run more than once.
insert into public.sports (name, slug, description, min_players, max_players, scoring_kind) values
  ('Futsal',       'futsal',       '5-a-side indoor football', 5, 10, 'goals'),
  ('Cricket',      'cricket',      'Knockout cricket',         11, 15, 'cricket'),
  ('Tug of War',   'tug-of-war',   '8 vs 8 rope pulling',      8, 10, 'rounds'),
  ('Chess',        'chess',        'Team chess',               3, 5,  'chess'),
  ('Badminton',    'badminton',    'Team badminton',           2, 4,  'games'),
  ('Table Tennis', 'table-tennis', 'Team table tennis',        2, 4,  'games')
on conflict do nothing;
