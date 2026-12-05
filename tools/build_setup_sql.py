#!/usr/bin/env python3
"""Concatenates supabase/migrations/0001..0008 into ONE script to paste into the Supabase SQL Editor (seed data is NOT included).
  python3 tools/build_setup_sql.py                      -> supabase/setup/setup_all.sql           (placeholder API-role password; safe to commit)
  python3 tools/build_setup_sql.py --api-password XYZ   -> also supabase/local/setup_all.local.sql (real password; git-ignored)
"""
import argparse, pathlib, re
root = pathlib.Path(__file__).resolve().parent.parent
ap = argparse.ArgumentParser(); ap.add_argument('--api-password'); a = ap.parse_args()
files = sorted((root / 'supabase/migrations').glob('0*.sql'))
header = lambda note: f"""-- ===========================================================================================
-- SportsWeek Manager — complete database setup ({len(files)} migrations, NO demo/seed data)
-- Paste into Supabase Dashboard → SQL Editor → New query → Run.  Run it ONCE on an empty project.
-- (If you ever need to re-run it, first reset: drop schema public cascade; create schema public;  — destroys all data.)
-- {note}
-- ===========================================================================================
"""
body = ''.join(f"\n-- ---------------------------------------------------------------- {f.name}\n{f.read_text()}\n" for f in files)
out = root / 'supabase/setup'; out.mkdir(exist_ok=True)
(out / 'setup_all.sql').write_text(header('API role password is a placeholder — replace CHANGE_ME_BEFORE_APPLYING before running.') + body)
print('wrote', out / 'setup_all.sql', f'({len(files)} migrations)')
if a.api_password:
    assert re.fullmatch(r'[A-Za-z0-9]{16,64}', a.api_password), 'use 16-64 letters/digits only (keeps the connection string simple)'
    loc = root / 'supabase/local'; loc.mkdir(exist_ok=True)
    (loc / 'setup_all.local.sql').write_text(header('Contains the REAL API-role password. Git-ignored. Do not share.') + body.replace('CHANGE_ME_BEFORE_APPLYING', a.api_password))
    print('wrote', loc / 'setup_all.local.sql', '(real password, git-ignored)')
