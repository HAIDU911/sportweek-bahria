# Run the real stack on your PC (Supabase + ASP.NET Core 8 + React)

**Goal:** everything working locally first — real Google sign-in, real database, real roles. Hosting comes later (`docs/later/`).

## 0. Who signs in as what
There is **one** sign-in for everybody: **Sign in → Continue with Google**. There is no separate admin or scorer login page. The *server* reads the verified Gmail address and decides the role from a list in `backend/Api/appsettings.Development.json`:

| Gmail | Role | Lands on | Can do |
|---|---|---|---|
| `alihaiderabc43@gmail.com` | **Admin** (read-only) | `/workspace/dashboard` | Dashboard, users, participants, teams, departments, audit log, audited exports. **Cannot** approve teams or change data. |
| `mifaafc1212@gmail.com` | **Scorer** (operator) | `/ops` | Sports, tournaments, team review/approval, draw brackets, schedule, live scoring, walkovers, withdrawals, regeneration. |
| your **third** Gmail (any Gmail not in the lists) | **Captain** | `/captain` | Register/withdraw own team, own fixtures, notifications. |
| nobody signed in | Visitor | `/` | Watch live scores, fixtures, brackets, standings. |

You cannot choose or upgrade your own role in the browser; any other Gmail is a Captain. If the *same* Gmail is ever listed under two roles, the sidebar shows **Acting as** to switch between them (one role at a time).
To add people: edit `Admins` / `Scorers` / `Stakeholders`, restart the API, and ask them to sign in again.

## 1. Install (once)
.NET 8 SDK (https://dotnet.microsoft.com/download/dotnet/8.0) · Node.js LTS (https://nodejs.org) · Git.

## 2. Create the database tables (once)
1. Supabase → project **bahria-sportsweek** → **SQL Editor → New query**.
2. Open **`supabase/local/setup_all.local.sql`** in your editor, copy everything, paste, **Run**. (It contains the migrations `0001`–`0008` and the password of the API's limited database role, which is the same one already in `appsettings.Development.json`.) If the editor warns about "destructive" statements, confirm — they only replace objects the script just created.
3. Expected: *Success. No rows returned.* Table Editor now shows 9 tables (`profiles, sports, tournaments, teams, team_players, fixtures, audit_events, notifications, email_outbox`), all empty.
4. Optional: run `supabase/setup/optional_sports.sql` to add the six standard sports (or create them in the app later).
5. **Do not run `seed.sql`** (demo data).

## 3. Config files (already created for you, git-ignored)
| File | Holds |
|---|---|
| `backend/Api/appsettings.Development.json` | Supabase URL, DB connection (limited role `sportsweek_api`), CORS origin, Admin/Scorer emails |
| `frontend/.env.local` | `VITE_SUPABASE_URL`, `VITE_SUPABASE_ANON_KEY` (publishable key), `VITE_API_BASE_URL=http://localhost:5000`, `VITE_AUTH_MODE=supabase` |

**Database host:** the default is Supabase's *direct* host, which needs IPv6. If the diagnose script says it can't connect, use the **Session pooler** instead: Supabase → **Connect** → *Session pooler* → copy the host (e.g. `aws-0-xx-xxxx-1.pooler.supabase.com`) and change two things in `appsettings.Development.json`: `Host=<that host>` and `Username=sportsweek_api.pgimmdvfvcbldmfevdfi`.
The **Google client secret is not in any file** — it only lives in the Supabase dashboard.

## 4. Dashboard checklist (Supabase + Google)
- [x] Authentication → Providers → **Google**: enabled with the Client ID and Secret (done).
- [ ] Authentication → **URL Configuration**: *Site URL* = `http://localhost:5173`; *Redirect URLs* → add `http://localhost:5173/auth/callback`.
- [ ] Authentication → Providers → **Email**: turn **off** (Google is the only way in).
- [ ] Google Cloud → **Google Auth Platform → Audience**: while the app is in *Testing*, **only listed test users can sign in** → add all three Gmail addresses under *Test users* (or click **Publish app** to allow any Gmail).
- [x] Authorised JavaScript origin `http://localhost:5173` and redirect URI `https://pgimmdvfvcbldmfevdfi.supabase.co/auth/v1/callback` (done).

## 5. Start everything
```powershell
cd path\to\sportsweek-manager
powershell -ExecutionPolicy Bypass -File scripts\start-all.ps1
```
This opens two windows (API on **:5000**, site on **:5173**) and then runs `scripts\diagnose.ps1`. Or run `scripts\start-api.ps1` and `scripts\start-web.ps1` in two terminals. First API start takes a minute (package restore).
Check: http://localhost:5000/health/ready → `{"status":"Healthy",…}`.

## 6. First run, step by step
1. Open http://localhost:5173 — the home page loads (empty until sports exist).
2. **Scorer:** Sign in with `mifaafc1212@gmail.com` → you land on `/ops` → **Sports** (add sports if you skipped the optional SQL) → **Tournaments → New tournament** → **Open registration**.
3. **Captain:** Sign in with the third Gmail (use a private window) → **Register a team**.
4. **Scorer:** **Team review** → approve → **Close registration** → **Generate fixtures** → schedule → **Start** → record results. Watch http://localhost:5173 update every 5 seconds.
5. **Admin:** Sign in with `alihaiderabc43@gmail.com` → `/workspace/dashboard`, users (emails masked), participants, audit log. Try `/ops` — it must say *Forbidden*.

## 7. Troubleshooting ("Temporarily offline" or sign-in problems)
Run `scripts\diagnose.ps1` first; it names the failing layer.
| Symptom | Cause | Fix |
|---|---|---|
| Site says *Temporarily offline* + (dev hint mentions `localhost:5000`) | API not running | `scripts\start-api.ps1`, watch its window |
| `/health/ready` → *schema not migrated (0/9)* | Step 2 not done | Run `setup_all.local.sql` |
| `/health/ready` → *database unreachable* | IPv6 / wrong host / password | Use the Session pooler (§3); password must match the one in `setup_all.local.sql` |
| API window: *Missing required configuration …* | `appsettings.Development.json` missing/typo | Re-check §3 |
| Browser console: CORS error | Origin mismatch | `Cors.Origins` must be exactly `http://localhost:5173` |
| Google page: *Access blocked / app not verified* | Testing mode, account not a test user | §4 Audience → add test users (or Publish) |
| Back on site but "Sign-in not permitted" | Email not verified / not Gmail | Use a verified Gmail account |
| Sign in works but API gives 401 | Token rejected (wrong project URL) | `Supabase.Url` must equal `VITE_SUPABASE_URL` |
| Logged in as the wrong role | Email not in the list (or typo) | Fix the list, restart API, sign out and in again |

## 8. Security hygiene
- You pasted the **database password** and the **Google client secret** in a chat. Rotate both when convenient: Supabase → Project Settings → Database → *Reset database password*; Google Cloud → Credentials → *Reset secret* (then paste the new secret into Supabase → Google provider). The API does not use the `postgres` password at all.
- `client_secret_*.json`, `.env*`, `appsettings.Development.json` and `supabase/local/` are in `.gitignore` — never commit them.
- The publishable key (`sb_publishable_…`) is public by design; it only works within the limits of the database rules.
