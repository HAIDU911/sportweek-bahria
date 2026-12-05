import { useMemo, useState } from 'react';
import { Link, useNavigate, useParams } from 'react-router-dom';
import { ArrowRight, CalendarDays, Clock, MapPin, Search, Swords, Trophy, Users } from 'lucide-react';
import { AuthCtas } from '../components/AuthCtas';
import { homeFor, useAuth } from '../lib/auth';
import { sportState } from '../lib/sportState';
import { FixtureRow, ScoreCard } from '../components/fixtures';
import { Chips, cx, EmptyState, ErrorState, Segmented, SkeletonList, StatusBadge, Tabs } from '../components/ui';
import { config } from '../lib/config';
import { dayLabel, fmtDay, fmtTime, scoreText } from '../lib/format';
import { usePublicHome } from '../lib/hooks';
import type { FeedFixture, Home } from '../lib/types';
import { HomePage as ClassicHome, LbRow } from './public';

const pad = (n: number) => String(n).padStart(2, '0');
type Props = { d: Home };

/** Loads the shared home data once and renders whichever design is asked for. */
function WithHome({ children }: { children: (d: Home) => React.ReactNode }) {
  const q = usePublicHome();
  if (q.isError) return <div className="container" style={{ padding: '48px 24px' }}><ErrorState error={q.error} onRetry={() => void q.refetch()} /></div>;
  if (q.isPending) return <div className="container" style={{ padding: '48px 24px' }}><SkeletonList rows={4} h={110} /></div>;
  return <>{children(q.data)}</>;
}

/** Big scoreboard tile used by the Stadium and Editorial designs. */
function BigMatch({ f, ink }: { f: FeedFixture; ink?: boolean }) {
  const [h, a] = scoreText(f); const live = f.status === 'Live';
  return (
    <article className={cx('bm', ink && 'ink')} aria-label={`${f.homeTeam ?? 'TBD'} versus ${f.awayTeam ?? 'TBD'}`}>
      <div className="bm-top"><StatusBadge status={f.status} /><span>{f.sportName} · {f.isThirdPlace ? 'Third place' : `Round ${f.round}`}</span><span>{live ? f.liveClock ?? '' : fmtTime(f.startsAtUtc)}</span></div>
      <div className="bm-mid">
        <div className={cx('bm-team', f.winnerTeam && f.winnerTeam === f.homeTeam && 'win')}><small>{f.homeDepartment}</small><b>{f.homeTeam ?? 'TBD'}</b></div>
        <div className="bm-score"><span>{h}</span><i>:</i><span>{a}</span></div>
        <div className={cx('bm-team r', f.winnerTeam && f.winnerTeam === f.awayTeam && 'win')}><small>{f.awayDepartment}</small><b>{f.awayTeam ?? 'TBD'}</b></div>
      </div>
      <div className="bm-foot"><span><MapPin size={11} aria-hidden /> {f.venue ?? 'Venue TBC'}</span><span>{live ? f.livePeriod ?? 'Live' : f.tournamentName}</span></div>
    </article>
  );
}

const NoLive = ({ d, ink }: Props & { ink?: boolean }) => (
  <div className={cx('nolive', ink && 'ink')}><Clock size={18} aria-hidden /><div><b>No match is live right now.</b>{d.nextUp ? <> Next kick-off: {d.nextUp.sportName} — {d.nextUp.homeTeam ?? 'TBD'} vs {d.nextUp.awayTeam ?? 'TBD'} at {fmtTime(d.nextUp.startsAtUtc)}.</> : ' Matches appear here as soon as they are scheduled.'}</div></div>
);

// ===================================================================== 1 · STADIUM BOARD
/** The ONE call to action in the hero. Signed out: register a team (login happens on the way), plus a quiet captain sign-in link. */
export function CaptainCta() {
  const { status, user } = useAuth();
  if (status === 'authed' && user) {
    const captain = user.role === 'Captain';
    return <Link className="btn" to={captain ? '/captain/teams' : homeFor(user.role)}>{captain ? 'Register a team' : 'Open my workspace'}<ArrowRight size={15} aria-hidden /></Link>;
  }
  return <div className="cta-stack"><Link className="btn" to="/captain/teams">Register a team<ArrowRight size={15} aria-hidden /></Link><Link className="link-quiet" to="/login">Captain sign in</Link></div>;
}

function SportCard({ s, live }: { s: Home['sportSummaries'][number]; live?: FeedFixture }) {
  const st = sportState(s, live);
  return (
    <Link to={`/sports/${s.sportId}`} className="card lift spc" aria-label={`${s.sportName}: ${st.headline}`}>
      <div className="row between"><span className="eyebrow">{s.teamsApproved} {s.teamsApproved === 1 ? 'team' : 'teams'}</span><span className={cx('badge', `tone-${st.tone}`, st.tone === 'live' && 'live')}>{st.tone === 'live' && <span className="dot" aria-hidden />}{st.label}</span></div>
      <h3>{s.sportName}</h3>
      <div className="spc-headline">{st.headline}</div>
      <div className="spc-detail">{st.detail}</div>
      <span className="spc-go">Open sport<ArrowRight size={14} aria-hidden /></span>
    </Link>
  );
}

function Stadium({ d }: Props) {
  const [tab, setTab] = useState<'today' | 'results' | 'table'>('today'); const [sel, setSel] = useState('ALL'); const max = Math.max(1, ...d.standings.map((s) => s.points));
  const sports = d.sportSummaries.filter((x) => sel === 'ALL' || x.sportId === sel);
  return (
    <>
      <section className="v1-stage on-ink">
        <div className="container">
          <div className="row between" style={{ alignItems: 'flex-end', gap: 28 }}>
            <div><div className="eyebrow light"><span className="dot lime" /> On the board now · refreshes every 5 s</div><h1 className="v1-title">Sports week,<br /><span>live.</span></h1></div>
            <div className="v1-cta"><p>Watch every match without an account. Captains register their team here.</p><CaptainCta /></div>
          </div>
          <div className="v1-grid">{d.live.length ? d.live.slice(0, 3).map((f) => <BigMatch key={f.id} f={f} ink />) : <NoLive d={d} ink />}</div>
          <dl className="v1-stats">
            {[['Sports', d.stats.sportsActive], ['Teams', d.stats.teamsApproved], ['Played', d.stats.matchesPlayed], ['Departments', d.stats.departments]].map(([l, n]) => <div key={l as string}><dt>{l}</dt><dd>{pad(n as number)}</dd></div>)}
          </dl>
        </div>
      </section>
      <div className="container section">
        <Tabs value={tab} onChange={setTab} tabs={[{ id: 'today', label: `Today (${d.today.length})` }, { id: 'results', label: 'Latest results' }, { id: 'table', label: 'Standings' }]} />
        <div className="card" style={{ marginTop: 20 }}>
          {tab === 'today' && (d.today.length ? d.today.map((f) => <FixtureRow key={f.id} f={f} />) : <EmptyState title="No fixtures today">{d.nextUp ? `Next match: ${dayLabel(d.nextUp.startsAtUtc)}, ${fmtTime(d.nextUp.startsAtUtc)} — ${d.nextUp.homeTeam ?? 'TBD'} vs ${d.nextUp.awayTeam ?? 'TBD'}.` : 'Check back when the operators schedule matches.'}</EmptyState>)}
          {tab === 'results' && (d.latest.length ? <div className="grid g3">{d.latest.map((f) => <ScoreCard key={f.id} f={f} />)}</div> : <EmptyState title="No results yet" />)}
          {tab === 'table' && (d.standings.length ? d.standings.map((s, i) => <LbRow key={s.department} rank={i + 1} row={s} max={max} />) : <EmptyState title="Standings open after the first match" />)}
        </div>
      </div>
      <div className="container section">
        <div className="section-head"><div><div className="eyebrow" style={{ marginBottom: 10 }}>Pick a discipline</div><h2>Sports</h2></div>
          <Chips value={sel} onChange={setSel} options={[{ id: 'ALL', label: 'All' }, ...d.sportSummaries.map((x) => ({ id: x.sportId, label: x.sportName }))]} /></div>
        {sports.length ? <div className="grid g3">{sports.map((s) => <SportCard key={s.sportId} s={s} live={d.live.find((f) => f.sportName === s.sportName)} />)}</div> : <EmptyState title="No sports published yet">Sports appear here once the organisers add them.</EmptyState>}
      </div>
    </>
  );
}

// ===================================================================== 2 · EDITORIAL
function Editorial({ d }: Props) {
  const feat = d.live[0] ?? d.nextUp ?? d.latest[0]; const more = [...d.live.slice(1), ...d.today.filter((f) => f.status !== 'Live')].slice(0, 4); const max = Math.max(1, ...d.standings.map((s) => s.points));
  return (
    <div className="container v2">
      <div className="v2-mast"><span className="eyebrow">{fmtDay(d.generatedAtUtc)} · Bahria University · Sports Week</span><span className="eyebrow">{d.stats.liveNow ? `● ${d.stats.liveNow} live` : 'No live matches'}</span></div>
      <h1 className="v2-title">The Campus Board</h1>
      <div className="v2-cols">
        <main>
          <div className="eyebrow" style={{ marginBottom: 10 }}>{d.live[0] ? 'Match of the moment' : d.nextUp ? 'Coming up next' : 'Latest result'}</div>
          {feat ? <BigMatch f={feat} /> : <NoLive d={d} />}
          <div className="section-head" style={{ marginTop: 40 }}><h2 style={{ fontSize: 32 }}>Order of play</h2><Link className="btn ghost sm" to="/fixtures">All fixtures <ArrowRight size={12} /></Link></div>
          {more.length ? more.map((f) => <FixtureRow key={f.id} f={f} />) : <EmptyState title="Nothing else scheduled today" />}
          <div className="section-head" style={{ marginTop: 40 }}><h2 style={{ fontSize: 32 }}>Disciplines</h2></div>
          <div className="v2-sports">{d.sports.map((s) => <Link key={s.id} to={`/sports/${s.id}`}><span>{s.name}</span><ArrowRight size={14} /></Link>)}</div>
        </main>
        <aside>
          <div className="card v2-join"><h3>Play, don’t just watch</h3><p className="muted">Captain? Register your team and follow its fixtures. Everyone else can keep watching — no account needed.</p><AuthCtas stacked /></div>
          <div className="card"><h4 style={{ marginBottom: 6 }}>Department table</h4>{d.standings.length ? d.standings.map((s, i) => <LbRow key={s.department} rank={i + 1} row={s} max={max} />) : <p className="muted">Opens after the first match.</p>}</div>
          <div className="card"><h4 style={{ marginBottom: 10 }}>Latest results</h4>{d.latest.length ? d.latest.slice(0, 3).map((f) => { const [h, a] = scoreText(f); return <div className="v2-res" key={f.id}><span className={cx(f.winnerTeam === f.homeTeam && 'w')}>{f.homeTeam}</span><b>{h}–{a}</b><span className={cx('r', f.winnerTeam === f.awayTeam && 'w')}>{f.awayTeam}</span></div>; }) : <p className="muted">No results yet.</p>}</div>
        </aside>
      </div>
    </div>
  );
}

// ===================================================================== 3 · ORDER OF PLAY (timeline)
function Timeline({ d }: Props) {
  const groups = useMemo(() => { const m = new Map<string, FeedFixture[]>(); [...d.today].sort((a, b) => (a.startsAtUtc ?? '').localeCompare(b.startsAtUtc ?? '')).forEach((f) => { const k = `${fmtTime(f.startsAtUtc).slice(0, 2)}:00`; m.set(k, [...(m.get(k) ?? []), f]); }); return [...m.entries()]; }, [d.today]);
  return (
    <div className="container v3">
      <aside className="v3-side">
        <div className="card"><div className="eyebrow">Right now</div><h2 style={{ margin: '8px 0 14px' }}>{d.stats.liveNow ? `${d.stats.liveNow} match${d.stats.liveNow > 1 ? 'es' : ''} live` : 'Between matches'}</h2>
          <dl className="v3-stats">{[['Sports', d.stats.sportsActive, Swords], ['Teams', d.stats.teamsApproved, Users], ['Played', d.stats.matchesPlayed, Trophy], ['Depts', d.stats.departments, CalendarDays]].map(([l, n, I]) => { const Icon = I as typeof Users; return <div key={l as string}><dt><Icon size={13} aria-hidden /> {l as string}</dt><dd>{pad(n as number)}</dd></div>; })}</dl></div>
        <div className="card v2-join"><h4>Join in</h4><p className="muted" style={{ fontSize: 14 }}>Sign in with Google to register a team.</p><AuthCtas stacked /></div>
        <nav className="card v3-links" aria-label="Disciplines"><div className="eyebrow" style={{ marginBottom: 8 }}>Disciplines</div>{d.sports.map((s) => <Link key={s.id} to={`/sports/${s.id}`}>{s.name}<ArrowRight size={12} /></Link>)}</nav>
      </aside>
      <main>
        <div className="section-head"><div><div className="eyebrow" style={{ marginBottom: 8 }}>{fmtDay(d.generatedAtUtc)}</div><h1 style={{ fontSize: 'clamp(40px,6vw,64px)' }}>Order of play</h1></div></div>
        {groups.length === 0 ? <EmptyState title="Nothing scheduled today">The timeline fills in as soon as matches are scheduled.</EmptyState> : (
          <ol className="tl">{groups.map(([hour, list]) => (
            <li key={hour}><div className="tl-hour">{hour}</div>
              <div className="tl-items">{list.map((f) => { const [h, a] = scoreText(f); return (
                <div key={f.id} className={cx('tl-item', f.status === 'Live' && 'live')}><span className="tl-dot" aria-hidden />
                  <div className="row between"><span className="eyebrow">{f.sportName} · {fmtTime(f.startsAtUtc)} · {f.venue ?? 'Venue TBC'}</span><StatusBadge status={f.status} /></div>
                  <div className="tl-teams"><b>{f.homeTeam ?? 'TBD'}</b><span className="mono">{h} : {a}</span><b>{f.awayTeam ?? 'TBD'}</b></div></div>); })}</div></li>))}</ol>)}
        <div className="section-head" style={{ marginTop: 48 }}><h2 style={{ fontSize: 32 }}>Latest results</h2></div>
        {d.latest.length ? d.latest.map((f) => <FixtureRow key={f.id} f={f} />) : <EmptyState title="No results yet" />}
      </main>
    </div>
  );
}

// ===================================================================== 4 · SPORTS HUB
function Hub({ d }: Props) {
  const [s, setS] = useState(''); const max = Math.max(1, ...d.standings.map((x) => x.points));
  const rows = d.sports.filter((x) => x.name.toLowerCase().includes(s.trim().toLowerCase())).map((sp) => {
    const today = d.today.filter((f) => f.sportName === sp.name); const live = d.live.filter((f) => f.sportName === sp.name);
    const next = today.find((f) => f.status === 'Scheduled' || f.status === 'Ready'); const last = d.latest.find((f) => f.sportName === sp.name);
    return { sp, live, next, last, todayCount: today.length };
  });
  return (
    <>
      <div className="container v4-hero">
        <div><div className="eyebrow">Bahria University · Sports Week</div><h1 style={{ margin: '10px 0 12px' }}>Pick a sport.<br />Follow the action.</h1><p className="muted" style={{ maxWidth: 480, fontSize: 18 }}>Every discipline, live. Open a sport for its fixtures, brackets and standings.</p></div>
        <div className="v4-find"><label className="field"><span className="eyebrow">Find a sport</span><span className="v4-search"><Search size={16} aria-hidden /><input className="input" placeholder="Futsal, cricket, chess…" value={s} onChange={(e) => setS(e.target.value)} aria-label="Find a sport" /></span></label><AuthCtas /></div>
      </div>
      <div className="container">
        {rows.length === 0 ? <EmptyState title="No sport matches">Try a different name.</EmptyState> : (
          <div className="grid g3">{rows.map(({ sp, live, next, last, todayCount }) => (
            <Link key={sp.id} to={`/sports/${sp.id}`} className="card lift v4-card">
              <div className="row between"><span className="eyebrow">{todayCount} today</span>{live.length > 0 ? <span className="badge live"><span className="dot" />{live.length} live</span> : <span className="badge">Quiet</span>}</div>
              <h3 style={{ fontSize: 34 }}>{sp.name}</h3>
              <div className="v4-line">{live[0] ? <><b>Live:</b> {live[0].homeTeam} {live[0].homeScore}–{live[0].awayScore} {live[0].awayTeam}</> : next ? <><b>Next {fmtTime(next.startsAtUtc)}:</b> {next.homeTeam ?? 'TBD'} v {next.awayTeam ?? 'TBD'}</> : <span className="muted">No match scheduled today</span>}</div>
              {last && <div className="v4-line muted">Last: {last.homeTeam} {last.homeScore}–{last.awayScore} {last.awayTeam}</div>}
              <span className="v4-go">Open sport <ArrowRight size={14} /></span>
            </Link>))}</div>)}
      </div>
      <div className="container section"><div className="v4-band">
        <div><div className="eyebrow">Departments race</div>{d.standings.length ? d.standings.slice(0, 5).map((x) => <div className="chart-row" key={x.department}><span>{x.department}</span><div className="bar"><i style={{ width: `${(x.points / max) * 100}%` }} /></div><span className="n">{x.points}</span></div>) : <p className="muted" style={{ marginTop: 10 }}>Opens after the first match.</p>}</div>
        <div className="v4-join"><h3>Captain?</h3><p>Register your team, manage your roster and follow your fixtures.</p><AuthCtas stacked /></div>
      </div></div>
    </>
  );
}

// ===================================================================== 5 · POCKET FEED (phone-first, single column)
function Pocket({ d }: Props) {
  const [tab, setTab] = useState<'live' | 'today' | 'results' | 'table'>(d.live.length ? 'live' : 'today'); const max = Math.max(1, ...d.standings.map((s) => s.points));
  return (
    <div className="v5">
      <div className="v5-col">
        <div className="v5-head"><div><div className="eyebrow">Sports Week · Bahria</div><h1>The campus board</h1></div></div>
        <div className="v5-rail" aria-label="Live matches">{d.live.length ? d.live.map((f) => <div key={f.id}><ScoreCard f={f} /></div>) : <div className="v5-empty"><NoLive d={d} /></div>}</div>
        <Segmented value={tab} onChange={setTab} options={[{ id: 'live', label: 'Live' }, { id: 'today', label: 'Today' }, { id: 'results', label: 'Results' }, { id: 'table', label: 'Table' }]} />
        <div className="v5-list">
          {tab === 'live' && (d.live.length ? d.live.map((f) => <FixtureRow key={f.id} f={f} />) : <EmptyState title="Nothing live">Check Today for what’s coming.</EmptyState>)}
          {tab === 'today' && (d.today.length ? d.today.map((f) => <FixtureRow key={f.id} f={f} />) : <EmptyState title="No fixtures today" />)}
          {tab === 'results' && (d.latest.length ? d.latest.map((f) => <FixtureRow key={f.id} f={f} />) : <EmptyState title="No results yet" />)}
          {tab === 'table' && (d.standings.length ? d.standings.map((s, i) => <LbRow key={s.department} rank={i + 1} row={s} max={max} />) : <EmptyState title="Opens after the first match" />)}
        </div>
        <div className="card v2-join"><h4>Want in?</h4><p className="muted" style={{ fontSize: 14 }}>Sign in with Google to register your team.</p><AuthCtas /></div>
        <div className="row" style={{ gap: 8, marginTop: 8 }}>{d.sports.map((s) => <Link key={s.id} className="chip" to={`/sports/${s.id}`}>{s.name}</Link>)}</div>
      </div>
      <div className="v5-bar"><AuthCtas size="sm" /></div>
    </div>
  );
}

export const HOME_VARIANTS = [
  { id: '1', name: 'Stadium board', blurb: 'Dark scoreboard hero with big live tiles, then tabs.' },
  { id: '2', name: 'Editorial', blurb: 'Magazine layout: featured match + sidebar.' },
  { id: '3', name: 'Order of play', blurb: 'Timeline of today, with a sticky info column.' },
  { id: '4', name: 'Sports hub', blurb: 'One card per sport, searchable.' },
  { id: '5', name: 'Pocket feed', blurb: 'Phone-first single column with tabs.' },
] as const;

const VIEWS: Record<string, (p: Props) => React.ReactNode> = { '1': Stadium, '2': Editorial, '3': Timeline, '4': Hub, '5': Pocket };

/** The page served at "/": chosen by VITE_HOME_VARIANT (default 1). */
export function HomeRouter() {
  if (config.homeVariant === 'classic') return <ClassicHome />;
  const V = VIEWS[config.homeVariant] ?? Stadium;
  return <WithHome>{(d) => <V d={d} />}</WithHome>;
}

/** /preview/:n — compare all designs with live data. The switcher is a normal-flow strip under the header, so it never covers content. */
export function HomePreview() {
  const { n = '1' } = useParams(); const nav = useNavigate(); const V = VIEWS[n];
  return (
    <>
      <div className="pv-strip" role="navigation" aria-label="Home page previews"><div className="container">
        <span className="eyebrow">Layout preview</span>
        {HOME_VARIANTS.map((v) => <button key={v.id} className={cx('chip', n === v.id && 'on')} aria-pressed={n === v.id} title={v.blurb} onClick={() => nav(`/preview/${v.id}`)}>{v.id} · {v.name}</button>)}
        <button className={cx('chip', n === 'classic' && 'on')} aria-pressed={n === 'classic'} onClick={() => nav('/preview/classic')}>Current</button>
      </div></div>
      {V ? <WithHome>{(d) => <V d={d} />}</WithHome> : <ClassicHome />}
    </>
  );
}
