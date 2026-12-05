# SportWeek Bahria

**Live scoreboard, captain portal, scorer operations desk and read-only admin console for Bahria University Sports Week.**

Four workspaces, one database: spectators follow fixtures, brackets and standings without an account; captains register teams; scorers run the tournament; admins audit it.

`React 18 + TypeScript + Vite` · `ASP.NET Core 8` · `Supabase (PostgreSQL 16 + Google OAuth)` · `Dapper/Npgsql` · no Docker

![Home — live scoreboard](docs/screenshots/01-home.png)

---

## What each role can do

| Role | Who | Can do |
|---|---|---|
| **Visitor** | anybody | Watch live scores, fixtures, brackets, standings and approved team names. No login. |
| **Captain** | any Gmail not on the allowlists | Register and withdraw their own teams (idempotent, validated), see their fixtures and notifications. |
| **Scorer** | allowlisted Gmail | Everything operational: review teams, open/close registration, draw brackets, schedule with clash detection, live scoring, walkovers, withdrawals, regeneration. |
| **Admin** | allowlisted Gmail | **Read-only**: dashboard, users, participants, teams, departments, audit log, audited CSV exports. PII masked by default. No write endpoints exist. |

Roles are granted **only** by the server (allowlists in configuration); the browser cannot choose or upgrade one. If an account holds two roles, the sidebar offers *Acting as* to switch — the server re-verifies on every request.

## Screens

| Home (desktop) | Home (mobile) |
|---|---|
| ![Home](docs/screenshots/01-home.png) | ![Home mobile](docs/screenshots/02-home-mobile.png) |

| Tournament bracket | Captain — register a team |
|---|---|
| ![Bracket](docs/screenshots/04-tournament-bracket.png) | ![Captain registration](docs/screenshots/09-captain-register.png) |

| Scorer — team review | Scorer — manage a tournament |
|---|---|
| ![Team review](docs/screenshots/11-ops-review.png) | ![Ops management](docs/screenshots/12-ops-manage.png) |

| Admin — dashboard | Admin — users (masked PII) |
|---|---|
| ![Admin dashboard](docs/screenshots/13-admin-dash.png) | ![Admin users](docs/screenshots/14-admin-users.png) |

### Five home designs

The public home page ships with five interchangeable designs (`/preview/1` … `/preview/5`, or set `VITE_HOME_VARIANT`); see [`frontend/README.md`](frontend/README.md). Screens are captured against the dev mock API, so they carry the *DEV MOCK MODE* badge.

<details>
<summary>Preview all five designs</summary>

| 1 — Stadium board | 2 — Bulletin | 3 — Split |
|---|---|---|
| ![Design 1](docs/screenshots/home-design-1.png) | ![Design 2](docs/screenshots/home-design-2.png) | ![Design 3](docs/screenshots/home-design-3.png) |

| 4 — Fixture-led | 5 — Compact (desktop / mobile) |
|---|---|
| ![Design 4](docs/screenshots/home-design-4.png) | ![Design 5](docs/screenshots/home-design-5.png) |

</details>

## How it fits together

```
browser ──Supabase JS (Google OAuth, JWT)──► Supabase Auth
   │
   └──fetch + Bearer JWT──► ASP.NET Core 8 API ──Dapper/Npgsql──► Supabase PostgreSQL
                              │  verifies the JWT (JWKS), maps email → server-side role
                              │  domain rules live here, not in the browser
                              └─ audit_events, notifications, email_outbox
```

The database is the second line of defence: RLS policies, safe public views instead of raw tables, and a least-privilege `sportsweek_api` role with no `DELETE` and an append-only audit table.

| Path | Contents |
|---|---|
| `frontend/` | React app: 4 shells, 30+ routes, design system, bracket view, role guards, dev mock API |
| `backend/` | `Domain` engine · `Application` services · `Infrastructure` Dapper stores · `Api` endpoints · `Tests` (136) |
| `supabase/` | Migrations `0001`–`0008`, one-paste `setup/setup_all.sql`, RLS/security tests, SQL harness, runbooks |
| `e2e/` | Playwright browser flows |
| `tools/` | `check_contract.py` — fails CI if frontend types drift from backend DTOs |
| `docs/` | Setup, integrations, logic audit, API, architecture, security, roadmap |

## Run it locally

Full walkthrough — including the Supabase/Google dashboard checklist and a troubleshooting table — is in **[`docs/LOCAL_SETUP.md`](docs/LOCAL_SETUP.md)**.

```bash
# 1. database: paste supabase/setup/setup_all.sql into the Supabase SQL editor
#    (change the API role password in 0005 first). Do NOT run seed.sql for real data.

# 2. API  →  http://localhost:5000
cd backend && dotnet restore && dotnet run --project Api
#    config via env vars or backend/Api/appsettings.Development.json:
#    Supabase:Url, ConnectionStrings:Supabase, Auth:Admins:0, Auth:Scorers:0, Cors:Origins:0

# 3. site  →  http://localhost:5173
cd frontend && cp .env.example .env.local   # Supabase URL, anon key, API base
npm install && npm run dev
```

`GET /health` is liveness; `GET /health/ready` reports database reachability **and** whether the schema is migrated. The site shows *Temporarily offline* whenever the API cannot answer — `powershell -ExecutionPolicy Bypass -File scripts/diagnose.ps1` names the failing layer.

### Preview the UI without a database

```bash
cd frontend
npm run mock-api     # terminal 1: fake data on :5000
npm run dev:mock     # terminal 2: role picker (captain / scorer / admin)
```

Mock mode is development-only: the production build refuses to run with `VITE_AUTH_MODE=mock`.

## Verification

Measured on this checkout (Windows, .NET SDK 11 building the `net8.0` projects, Node 25):

| Check | Command | Result |
|---|---|---|
| Backend build | `dotnet build backend/Api/SportsWeek.Api.csproj` | ✅ 0 warnings, 0 errors |
| Backend tests (engine, security, roles, ops, catalog, email, row mapper) | `dotnet test backend/Tests` | ✅ 136 passed |
| Frontend types | `npm run typecheck` | ✅ clean |
| Frontend tests | `npm test` | ✅ 48 passed (5 files) |
| Frontend production build | `npm run build` | ✅ built, 576 kB JS / 57 kB CSS |
| Contract drift (frontend types ↔ backend DTOs) | `python tools/check_contract.py` | ✅ 0 drift |
| Database migrations + RLS tests | Supabase SQL editor / harness | ⚠ run against your own project — see `docs/LOCAL_SETUP.md` |
| Browser end-to-end flows | `e2e/` (Playwright) | ⚠ not run in this checkout |

## Documentation

| Doc | What it answers |
|---|---|
| [`docs/LOCAL_SETUP.md`](docs/LOCAL_SETUP.md) | Run the real stack on your machine, who signs in as what, every symptom and its fix |
| [`docs/INTEGRATIONS.md`](docs/INTEGRATIONS.md) | Where every Supabase / Google / email key goes |
| [`docs/LOGIC_AUDIT.md`](docs/LOGIC_AUDIT.md) | Every tournament rule mapped to the test that proves it |
| [`docs/API.md`](docs/API.md) | Endpoints, error contract, idempotency |
| [`docs/ARCHITECTURE.md`](docs/ARCHITECTURE.md) | Layers, data flow, invariants |
| [`docs/SECURITY.md`](docs/SECURITY.md) | Threat model, RLS, least privilege, PII masking |
| [`docs/ROADMAP.md`](docs/ROADMAP.md) | What is deliberately not built yet |

## Security notes

- Secrets never live in the repo: `.env*`, `appsettings.Development.json`, `supabase/local/` and client-secret files are git-ignored.
- The publishable (anon) key is public by design — it can only do what RLS and the safe views allow.
- Only the server decides a role, and every query is scoped to the authenticated user.
- Exports are audited; PII is masked for admins by default.
