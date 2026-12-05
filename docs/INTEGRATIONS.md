# Integrations: what to connect, and exactly where each key goes

## 0. The golden rule
| Kind | Examples | Where it lives | Visible to users? |
|---|---|---|---|
| **Public** | Supabase project URL, Supabase **anon** key, API URL | Frontend build env (`VITE_*`) | Yes (inside the JS bundle). Safe by design. |
| **Secret** | DB password, SMTP password, Resend key, Google client **secret**, JWT secret (legacy) | API host env vars, or the provider's dashboard | **Never** |
| **Never used here** | Supabase `service_role` key | — | — (this app doesn't need it; if you ever see it in code, it's a bug) |

Nothing is hard-coded: the code only reads environment variables (`.env.example` lists all of them).

## 1. Supabase (database + login service)
1. supabase.com → New project (free). Note: **Project URL** and **anon public key** (Project Settings → API).
2. **SQL Editor** → run `supabase/migrations/0001` … `0008` in order. Before `0005`, change `CHANGE_ME_BEFORE_APPLYING` to a long random password. **Do not run `seed.sql` in production.**
3. **Database connection string** for the API: Project Settings → Database → *Connection string* → **Session pooler** (host `aws-0-<region>.pooler.supabase.com`, port 5432). Username is `sportsweek_api.<project-ref>` (the least-privilege role from 0005), not `postgres`. Use the pooler because many hosts are IPv4-only and the direct DB host is IPv6.
4. Put it in the API host as `ConnectionStrings__Supabase=Host=…;Port=5432;Database=postgres;Username=sportsweek_api.<ref>;Password=…;SSL Mode=Require`.
5. Frontend env: `VITE_SUPABASE_URL`, `VITE_SUPABASE_ANON_KEY`.
6. Backend env: `Supabase__Url` (same URL). Leave `Supabase__JwtSecret` **empty** — new projects sign tokens with asymmetric keys and the API fetches them from `<url>/auth/v1/.well-known/jwks.json`. Only if your project still uses the legacy HS256 secret, paste it (Project Settings → API → JWT secret).
7. Authentication → Providers → **disable Email** so Google is the only way in.

## 2. Google sign-in (OAuth) — step by step
1. console.cloud.google.com → create a project → **APIs & Services → OAuth consent screen**: User type *External*; app name "SportsWeek Bahria"; support email; scopes `openid`, `email`, `profile`. **Publish the app (In production).** In "Testing" mode only 100 hand-added users can log in and tokens expire after 7 days.
2. **Credentials → Create credentials → OAuth client ID → Web application.**
   - *Authorized JavaScript origins*: `https://<your-frontend-domain>` and `http://localhost:5173`
   - *Authorized redirect URIs*: `https://<project-ref>.supabase.co/auth/v1/callback` ← this is **Supabase's** URL, not yours.
3. Copy **Client ID** and **Client secret**.
4. Supabase → Authentication → Providers → **Google** → enable → paste Client ID + Secret. (The secret stays in Supabase; it is never in this repo.)
5. Supabase → Authentication → **URL Configuration**: *Site URL* = `https://<your-frontend-domain>`; *Redirect URLs* add `https://<your-frontend-domain>/auth/callback` and `http://localhost:5173/auth/callback`.
6. Make yourself admin/operator: set `Auth__Admins__0=<your gmail>` and `Auth__Scorers__0=<operator gmail>` on the API host, restart, sign in.

How it flows: browser → Google → Supabase (`/auth/v1/callback`) → browser at `/auth/callback` with a session → UI sends the access token to the API → API validates signature/issuer/audience/expiry, creates the profile, and assigns the role **from the allowlists**.

## 3. Firebase or other providers?
Not needed: Supabase already provides Auth + Postgres. Using Firebase Auth instead is possible but not recommended (you would still need Postgres): change the JWT validation in `SecuritySetup.cs` to issuer `https://securetoken.google.com/<firebase-project-id>`, audience `<firebase-project-id>`, and verify against Google's securetoken public keys; replace the frontend Supabase client with the Firebase SDK. Everything else (roles, DB, API) stays the same. Other databases (Neon, Railway Postgres) work if you provide your own auth.

## 4. Email notifications (optional, in-app notifications always work)
Set `Email__Provider` to `Smtp` or `Resend`; the API then runs a background worker that sends queued emails (retries 1 min → 5 min → 30 min → 2 h → 6 h, then marks failed).
- **Smtp via Brevo (recommended free)**: brevo.com → SMTP & API → create SMTP key. `Email__Smtp__Host=smtp-relay.brevo.com`, `Port=587`, `User=<login>`, `Password=<smtp key>`, `Email__From=SportsWeek <your verified sender>`. Verify a sender address in Brevo (free: 300 emails/day).
- **Smtp via Gmail**: enable 2-step verification → create an *App password* → host `smtp.gmail.com`, port 587, user = your Gmail, password = the app password, From = that Gmail (~500/day).
- **Resend**: `Email__ResendApiKey`. Free plan only delivers to your own address until you verify a domain — fine for testing, not for a pilot.
Only verified, active users get email; the same event is never queued twice.

## 5. Monitoring (free, optional)
- **UptimeRobot** (free): HTTP monitor on `https://<api>/health/ready` every 5 minutes. This also (a) alerts you, (b) keeps free hosts awake and (c) touches the database so Supabase Free doesn't pause it.
- Logs: structured JSON in the host's log viewer (includes a `CorrelationId` that the UI shows as "Ref:" on errors).
- Sentry (free tier) can be added later for browser errors; not wired yet.

## 6. GitHub (CI)
`.github/workflows/ci.yml` runs on every push: backend build + tests + vulnerability scan, frontend typecheck + tests + build, contract check, database migrations + security tests, secret scan. (Deployment workflows are parked — see `docs/later/`.)
