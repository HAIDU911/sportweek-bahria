# Prompt: take SportsWeek Manager from mockup to production

> Paste this to an AI engineer or hand it to the dev team. It is self-contained. Everything marked ✅ already exists in the repo; your job is the ⏳ items and *proving* everything with tests.

## 1. Role
Act as a senior team in one: staff software engineer, frontend engineer, backend/.NET engineer, database/Postgres engineer, application-security engineer, SRE, and project manager. Be skeptical: assume every rule that isn't covered by an automated test is broken.

## 2. Product
Bahria University Sports Week platform. Public live scoreboard · captain workspace · **operator desk** (Scorer role) · **read-only admin console** (Admin role). Stack: React + TypeScript + Vite · ASP.NET Core 8 (Clean Architecture) · Supabase PostgreSQL + Google OAuth · Dapper/Npgsql · no Docker for local dev. Repo layout and decisions: `README.md`, `docs/ARCHITECTURE.md`, `docs/API.md`, `docs/SECURITY.md`.

## 2a. Non-negotiable rules
1. **Roles come only from server allowlists** (`Auth__Admins__n`, `Auth__Scorers__n`). Never from the token, the UI, or a request body. Unverified email ⇒ never elevated.
2. **Admin is read-only by construction.** No endpoint lets Admin change users, teams, tournaments, fixtures. Operations belong to Scorer.
3. **Ownership comes from the validated token, never from a request parameter.** A captain can act only on their own teams (list, withdraw, register).
4. **History is immutable**: resolved fixtures cannot be overwritten or deleted; audit log is append-only (DB triggers + no grants); sports/tournaments with teams or fixtures cannot be deleted (FK RESTRICT) — deactivate/cancel instead.
5. **Every mutation**: authorize role → authorize ownership → validate state → validate input → optimistic `version` → persist in one transaction → notify → audit. Retries must be idempotent.
6. **No secrets in the browser.** Only the Supabase URL + anon key + API URL are public. The Supabase `service_role` key is **never used** in this project.
7. **No fake data in production.** `seed.sql` and the dev mock API are development-only; production starts empty and the operator creates sports → tournaments.

## 3. Phases and acceptance criteria

### Phase A — Make it build and run for real (blocking)
- [ ] `dotnet restore && dotnet build -c Release` succeeds for the whole solution with real NuGet packages. Fix any Dapper/Npgsql/JwtBearer API differences (the Api/Infrastructure layers were only compiled against stubs).
- [ ] `dotnet test` green (real xUnit). Currently 108 tests.
- [ ] Apply `supabase/migrations/0001…0008` to a clean Supabase project, then run `supabase/tests/security_tests.sql` → all PASS.
- [ ] `GET /health` 200, `/health/ready` 200, `/api/public/sports` JSON.
- **Done when:** a clean clone builds and passes all tests in CI (`.github/workflows/ci.yml`).

### Phase B — Real Google sign-in (end to end)
- [ ] Configure Google OAuth + Supabase exactly as `docs/INTEGRATIONS.md §2`.
- [ ] Verify with a real Gmail: login → `/api/me` returns the server-assigned role → lands in the right workspace. Test four accounts: allowlisted admin, allowlisted scorer, ordinary captain, non-Gmail account (must be rejected with a clear page).
- [ ] Verify token expiry: let a session expire → UI shows "session expired" and returns to login, no data leak.
- [ ] Verify an allowlisted email with **unverified** email claim gets Captain only.
- **Done when:** the four accounts behave as above in a browser, and a tampered/expired/wrong-audience token gets 401 from the API.

### Phase C — Logic audit (the part most likely to hide bugs)
For **every rule in `docs/LOGIC_AUDIT.md`** confirm a unit test exists and passes; for any new rule you discover, write the failing test first, then fix. Required categories:
- **Ownership/IDOR** — captain withdraw/list own only; admin/stakeholder cannot register/withdraw/review; scorer-only ops return 403 for everyone else.
- **State machines** — tournament lifecycle transitions; team Pending→Approved/Rejected/Withdrawn only; fixture Pending→Ready→Scheduled→Live→resolved; nothing runs unless tournament `InProgress`.
- **Uniqueness** — one active team per captain per tournament; player in one active team per tournament; rejected/withdrawn teams free player + name; idempotency key cannot be replayed across tournaments.
- **Scoring** — ties rejected, negative rejected, winner computed server-side, resolved results immutable, withdrawn team can only lose by walkover, a team can't be Live twice.
- **Concurrency** — stale `version` ⇒ 409 and nothing saved; double-submit safe.
- **Privacy** — PII masked by default; reveal/export audited; public views contain no private columns.
- **Done when:** `docs/LOGIC_AUDIT.md` has no rule without a test name, and `dotnet test` + `supabase/tests` + `npm test` + `e2e` are green.

### Phase D — Complete the features
- [ ] ✅ Sports catalog CRUD, draft-tournament delete, demo-data reset runbook.
- [ ] ✅ Email outbox worker (Smtp/Resend) — configure a provider (`docs/INTEGRATIONS.md §4`), send a real test mail for team approval; confirm retry/backoff in `email_outbox`.
- [ ] ⏳ Decide & build next: manual seeding editor; stakeholder dashboard; sport-specific scoring (sets/innings) and draw-allowed sports (chess); Supabase Realtime push to replace 5 s polling; PWA/offline shell.
- [ ] ⏳ Accessibility pass (axe on every route, keyboard-only walkthrough, screen-reader labels).
- **Done when:** a non-developer operator can run a whole event from a blank database using only the UI.

### Phase E — Security & resilience hardening
- [ ] Rotate the `sportsweek_api` DB password (migration 0005 ships a placeholder) and store it only in the host's secret store.
- [ ] *(when hosting)* trust forwarded headers only behind a platform proxy; serve the SPA with a strict CSP.
- [ ] Run OWASP ZAP baseline against staging; fix highs. Test: token tampering, IDOR on every `{id}` route with a second account, rate-limit exhaustion, CSV formula injection, oversized bodies.
- [ ] `dotnet list package --vulnerable`, `npm audit --omit=dev`, gitleaks — all clean.
- [ ] *(when hosting)* Supabase Free has no automatic backups → schedule `pg_dump`; record one restore drill.
- **Done when:** the security items above are ticked.

### Phase F — Performance
- [ ] Load test 300 concurrent viewers on `/api/public/home` (k6): p95 < 500 ms, error rate < 1 %. If needed raise the public cache or put a CDN in front.
- [ ] Confirm indexes with `EXPLAIN` for the admin lists at 5 000 users / 20 000 players.

### Phase G — Deploy & operate  *(parked — do after everything above works locally; see `docs/later/DEPLOYMENT.md`)*

## 4. Deliverables
Green CI · everything running locally · updated docs · `docs/LOGIC_AUDIT.md` with every rule ↔ test · runbooks (`supabase/runbooks`) · a short handover video/notes for operators.

## 5. Working rules
Small PRs. Tests before fixes. Never weaken a rule to make a test pass. If a requirement is ambiguous, pick the safer behavior, document it in `docs/ROADMAP.md`, and flag it. Report honestly what was **not** verified.
