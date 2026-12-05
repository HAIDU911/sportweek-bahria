# Frontend

React 18 · TypeScript · Vite · TanStack Query · React Router · Supabase Auth (Google).

```bash
cd frontend
cp .env.example .env.local        # fill in Supabase + API URL
npm install
npm run dev                       # http://localhost:5173
npm run typecheck && npm test && npm run build
```

## Try it without Supabase (dev only)
```bash
npm run mock-api                  # terminal 1 — in-memory API on :5000 (same contract as docs/API.md)
npm run dev:mock                  # terminal 2 — UI with a role picker: captain / scorer / admin
```
Mock mode shows an orange banner on every page. It is **not** the source of business rules — those live in the C# backend.

## Structure
`src/lib` api client · auth · hooks · format · types — `src/components` UI kit, fixtures/bracket, layouts — `src/pages` public · auth · captain · ops · admin.

Routes: `/` `/sports` `/tournaments(/:id)` `/fixtures` `/leaderboards` `/teams` `/login` `/register` `/auth/callback` `/verify-email` ·
`/captain/*` · `/ops/*` (Scorer) · `/workspace/*` (read-only Admin).

## Home page designs
Five alternative home pages share the same tokens, fonts and components. Compare them with live data at `/preview/1` … `/preview/5` (a bar at the bottom switches between them; `/preview/classic` is the original).
| # | Design | Best for |
|---|---|---|
| 1 | Stadium board | Big dark scoreboard hero, tabs for today / results / standings |
| 2 | Editorial | Magazine layout: featured match, order of play, sidebar |
| 3 | Order of play | Timeline of the day with a sticky info column |
| 4 | Sports hub | One searchable card per sport |
| 5 | Pocket feed | Phone-first single column with swipeable live cards |

Pick one for `/` with `VITE_HOME_VARIANT=1|2|3|4|5|classic` (default `1`). Every design shows **Sign in** and **Register** for signed-out visitors (and "Open my workspace" once signed in); anonymous visitors can still see all live scores.

### Stadium board refinement (design 1, the default)
- **Header:** Live now · Sign in · Register. No dev banner and no floating bars; the layout switcher on `/preview/*` is a normal-flow strip under the header. (Dev mock mode is shown as a small pill in the footer/sidebar.)
- **Hero:** one call to action — **Register a team →** (signed-in captains go straight to registration, others to their workspace) plus a quiet *Captain sign in* link.
- **Buttons & pills:** one size/radius/icon-alignment system with a consistent hover (lift + shadow) and press state.
- **Ticker:** seamless marquee (two identical sets) with edge fade; pauses on hover; static ellipsis under *reduced motion*.
- **Live tile:** scores dominate, the colon recedes, the LIVE badge pulses.
- **Sport cards:** never "0 today / quiet" — they show the live score, *Next match: Tomorrow, 16:00*, *Registration open · N teams*, *N teams registered*, or *No tournament yet* (logic + tests in `src/lib/sportState.ts`).
- **Contrast:** muted metadata darkened (`--muted #4f4c43`) and lightened on dark surfaces; accent lime is `#B8FF2C`.
- Checked at 1440 / 768 / 390 / 360 px: no horizontal overflow.
