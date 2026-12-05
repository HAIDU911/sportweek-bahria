> **LATER — not part of the current phase.** Parked on purpose: finish and test everything locally first (see ../LOCAL_SETUP.md). Nothing here is needed to run the project.

# Free deployment guide (₨0 for a pilot)

> Free-tier limits change. Numbers below are what these providers offered at the time of writing — confirm on each pricing page before relying on them. I could not deploy to your accounts from here, so these steps are **not yet tested end to end**.

## 1. The free stack
| Piece | Service | Free allowance (verify) | Catch |
|---|---|---|---|
| Frontend (static) | **Cloudflare Pages** (or Netlify / Vercel / GitHub Pages) | Unlimited bandwidth on Pages | None for this app |
| Database + Google login | **Supabase Free** | 500 MB DB, 50 000 monthly active users | Project **pauses after ~1 week of inactivity**; **no automatic backups** (do your own `pg_dump`) |
| API (.NET 8) | **Azure App Service F1** (no Docker) — *or* Render / Google Cloud Run (Docker) | F1: 1 GB RAM shared, ~60 CPU-min/day | Sleeps when idle → first request is slow; F1 CPU quota is small — fine for a campus pilot, not a 1 000-user live final |
| Email | Brevo SMTP / Gmail app password | 300 / ~500 per day | Needs a verified sender |
| Uptime + keep-alive | **UptimeRobot** | 50 monitors, 5-min interval | — |
| CI | GitHub Actions | 2 000 min/month (private repo) | — |

Students: **Azure for Students** (no credit card) gives App Service credit — the easiest route for the API.

Architecture: `Browser → Cloudflare Pages (SPA)` and `Browser → API (Azure) → Supabase Postgres`; login is `Browser → Google → Supabase → Browser`.

## 2. Order of operations
1. Supabase + migrations (INTEGRATIONS §1) → 2. Google OAuth (§2) → 3. API deploy → 4. Frontend deploy → 5. Update Supabase/Google URLs with the real frontend domain → 6. Smoke test (§7) → 7. Bootstrap data (§6).

## 3. Before you deploy anything
- Repo on GitHub (private is fine). `git init && git add . && git commit` — `.env` and `appsettings.Development.json` are git-ignored; confirm `git status` shows no secrets.
- `cd backend && dotnet test` and `cd frontend && npm test && npm run build` pass locally.

## 4. Deploy the API
### 4A. Azure App Service F1 (no Docker) — recommended
1. portal.azure.com → *Create a resource* → **Web App**: Publish *Code*, Runtime stack **.NET 8 (LTS)**, OS **Linux**, Pricing plan **Free F1**, pick the nearest region. Name e.g. `sportsweek-api` → URL `https://sportsweek-api.azurewebsites.net`.
2. Web App → **Settings → Environment variables → App settings**: add every backend variable from `.env.example` (Supabase__Url, ConnectionStrings__Supabase, Cors__Origins__0 = your frontend URL, Auth__Admins__0, Auth__Scorers__0, Proxy__TrustForwardedHeaders=true, ASPNETCORE_ENVIRONMENT=Production, Email__* if used).
3. Web App → **Overview → Get publish profile** (download). GitHub repo → Settings → Secrets → add `AZURE_WEBAPP_NAME` = `sportsweek-api` and `AZURE_WEBAPP_PUBLISH_PROFILE` = the file's full contents.
4. Push to `main` (or run the *deploy-backend-azure* workflow). It runs the tests first, then publishes.
5. Check `https://sportsweek-api.azurewebsites.net/health` → `Healthy`, `/health/ready` → `Healthy`.
6. Azure F1 notes: HTTPS on `*.azurewebsites.net` is included; "Always On" is not available on F1 (use the UptimeRobot ping).

### 4B. Render or Google Cloud Run (uses `backend/Dockerfile`; you don't need Docker installed)
- **Render**: New → Web Service → connect repo → *Language: Docker*, *Root directory* `backend`, *Instance type: Free*, add the env vars. Sleeps after ~15 min idle (≈ 50 s cold start) → use UptimeRobot.
- **Cloud Run**: `gcloud run deploy sportsweek-api --source backend --region <r> --allow-unauthenticated --set-env-vars …` (free tier request quota; scales to zero; needs a billing account on file).
- In both, the platform provides `PORT`; the app binds to it automatically.

## 5. Deploy the frontend (Cloudflare Pages)
1. dash.cloudflare.com → Workers & Pages → Create → **Pages → Connect to Git** → pick the repo.
2. Build settings: *Root directory* `frontend`, *Build command* `npm run build`, *Output directory* `dist`, Node 22.
3. **Environment variables** (Production): `VITE_SUPABASE_URL`, `VITE_SUPABASE_ANON_KEY`, `VITE_API_BASE_URL=https://sportsweek-api.azurewebsites.net`, `VITE_AUTH_MODE=supabase`. (`VITE_AUTH_MODE=mock` makes the build fail on purpose.)
4. Edit `frontend/public/_headers`: replace `YOUR-API-HOST` and `YOUR-PROJECT-REF` in the CSP, commit. (`_redirects` already makes deep links like `/captain/teams` work.)
5. Deploy → you get `https://<name>.pages.dev`. Netlify/Vercel work the same (`vercel.json` included).
6. Go back and set that URL in: API `Cors__Origins__0`, Supabase *Site URL* + *Redirect URLs*, Google *Authorized JavaScript origins*.

## 6. Bootstrap with REAL data (no seed)
1. Run migrations only (never `seed.sql`). If you already ran the seed: run `supabase/runbooks/reset_demo_data.sql` (removes only "(DEMO)" tournaments and what's under them; keeps real users, sports, and the audit log).
2. Sign in with Google as the **Scorer** (listed in `Auth__Scorers__0`) → **Operator desk → Sports**: add your sports (or edit/keep the seeded ones) → **Tournaments → New tournament → Open registration**.
3. Captains sign in with Gmail → *Register a team*. Scorer reviews in *Team review*.
4. Scorer closes registration → **Generate fixtures** → schedule → score live. The public home page updates every 5 s.
5. Admin signs in → read-only dashboard, users, participants, audit, exports.

What can/can't be deleted (by design): unused draft tournaments ✓, sports with no tournaments ✓, a captain's own team → *withdraw* (kept as history, frees its players and name). Played results, tournaments with teams, and the audit log are permanent. To erase a *test* tournament that already has data, use the reset runbook (database owner only).

## 7. Smoke test (run after every deploy)
1. `GET <api>/health/ready` → 200. 2. Open the site → home loads, no console errors. 3. Sign in as each role: captain → `/captain`, scorer → `/ops`, admin → `/workspace/dashboard`. 4. Captain registers a team → scorer approves → captain sees a notification. 5. As captain open `/workspace/dashboard` → *Forbidden*. 6. Admin audit log shows the sign-ins and actions.

## 8. Go-live checklist
- [ ] `sportsweek_api` password rotated; stored only in host secrets · [ ] `.env` never committed (gitleaks green)
- [ ] Google app **published to production** · [ ] Supabase email provider disabled
- [ ] Allowlists contain the right people only · [ ] CSP placeholders replaced
- [ ] UptimeRobot on `/health/ready` · [ ] weekly `pg_dump` backup scheduled + one restore tested
- [ ] Smoke test passed on production · [ ] operators trained on the *Operator desk*
- [ ] Rollback plan: redeploy previous commit; DB changes are forward-only migrations — take a `pg_dump` before applying new ones.

## 9. When free isn't enough
Event day with hundreds of live viewers: upgrade the API to a paid always-on plan (Azure B1 ≈ a few $/month) and Supabase Pro (backups, no pausing). Put Cloudflare in front of the API to cache `/api/public/*` for 5 s.
