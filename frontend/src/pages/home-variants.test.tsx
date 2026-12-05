import { render, screen } from '@testing-library/react';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { describe, expect, it, vi } from 'vitest';
import type { FeedFixture, Home } from '../lib/types';
import { HomePreview } from './home-variants';
import { PublicLayout } from '../components/layouts';
import { AuthCtas } from '../components/AuthCtas';

const auth = vi.hoisted(() => ({ value: { status: 'anon', user: null as unknown } }));
const home = vi.hoisted(() => ({ value: null as unknown }));
vi.mock('../lib/auth', () => ({ useAuth: () => auth.value, homeFor: (r: string) => (r === 'Admin' ? '/workspace/dashboard' : r === 'Scorer' ? '/ops' : '/captain') }));
vi.mock('../lib/hooks', async (orig) => ({ ...(await orig<typeof import('../lib/hooks')>()), usePublicHome: () => ({ isPending: false, isError: false, data: home.value, refetch: vi.fn() }) }));

const fx = (o: Partial<FeedFixture>): FeedFixture => ({ id: crypto.randomUUID(), tournamentId: 't', tournamentName: 'Futsal 2026', sportName: 'Futsal', round: 1, slot: 1, isThirdPlace: false, status: 'Scheduled', homeTeam: 'Alpha FC', homeDepartment: 'CS', awayTeam: 'Beta FC', awayDepartment: 'EE', homeScore: null, awayScore: null, winnerTeam: null, venue: 'Court A', startsAtUtc: new Date().toISOString(), livePeriod: null, liveClock: null, ...o });
const sample = (live: FeedFixture[]): Home => ({
  generatedAtUtc: new Date().toISOString(), stats: { sportsActive: 6, teamsApproved: 14, matchesPlayed: 2, departments: 8, liveNow: live.length },
  live, today: [...live, fx({})], latest: [fx({ status: 'Completed', homeScore: 3, awayScore: 1, winnerTeam: 'Alpha FC' })], nextUp: fx({}),
  standings: [{ department: 'CS', points: 3, matchesWon: 1, teamsApproved: 1 }], sports: [{ id: 's1', name: 'Futsal', slug: 'futsal', description: 'Indoor' }],
  sportSummaries: [
    { sportId: 's1', sportName: 'Futsal', slug: 'futsal', description: 'Indoor', teamsApproved: 8, tournaments: 1, registrationOpen: 0, liveNow: live.length, todayCount: 2, nextMatchAtUtc: new Date(Date.now() + 2 * 3600e3).toISOString(), nextMatchLabel: 'Alpha FC vs Beta FC' },
    { sportId: 's2', sportName: 'Cricket', slug: 'cricket', description: null, teamsApproved: 3, tournaments: 1, registrationOpen: 1, liveNow: 0, todayCount: 0, nextMatchAtUtc: null, nextMatchLabel: null },
    { sportId: 's3', sportName: 'Chess', slug: 'chess', description: null, teamsApproved: 0, tournaments: 0, registrationOpen: 0, liveNow: 0, todayCount: 0, nextMatchAtUtc: null, nextMatchLabel: null },
  ],
});
const liveMatch = () => fx({ status: 'Live', homeScore: 2, awayScore: 1, liveClock: "34'", livePeriod: '2nd half' });

const renderAt = (n: string) => render(<MemoryRouter initialEntries={[`/preview/${n}`]}><Routes><Route path="/preview/:n" element={<HomePreview />} /><Route path="/login" element={<p>login</p>} /></Routes></MemoryRouter>);

describe('AuthCtas', () => {
  it('offers Sign in and Register to signed-out visitors', () => {
    auth.value = { status: 'anon', user: null }; render(<MemoryRouter><AuthCtas /></MemoryRouter>);
    expect(screen.getByRole('link', { name: /sign in/i })).toHaveAttribute('href', '/login'); expect(screen.getByRole('link', { name: /register/i })).toHaveAttribute('href', '/register');
  });
  it('sends signed-in users to their own workspace instead', () => {
    auth.value = { status: 'authed', user: { role: 'Scorer' } }; render(<MemoryRouter><AuthCtas /></MemoryRouter>);
    expect(screen.getByRole('link', { name: /open my workspace/i })).toHaveAttribute('href', '/ops'); expect(screen.queryByRole('link', { name: /sign in/i })).not.toBeInTheDocument();
  });
});

describe('home page designs', () => {
  for (const n of ['2', '3', '4', '5']) {
    it(`design ${n} shows the live match and Sign in / Register without a login`, () => {
      auth.value = { status: 'anon', user: null }; home.value = sample([liveMatch()]); renderAt(n);
      expect(screen.getAllByText(/Alpha FC/).length).toBeGreaterThan(0);
      expect(screen.getAllByRole('link', { name: /sign in/i }).length).toBeGreaterThan(0); expect(screen.getAllByRole('link', { name: /register/i }).length).toBeGreaterThan(0);
      expect(screen.getByRole('navigation', { name: /home page previews/i })).toBeInTheDocument();
    });
    it(`design ${n} handles "nothing live, nothing scheduled" without crashing`, () => {
      auth.value = { status: 'anon', user: null }; home.value = { ...sample([]), today: [], latest: [], nextUp: null, standings: [], sports: [] }; renderAt(n);
      expect(screen.getAllByRole('link', { name: /sign in/i }).length).toBeGreaterThan(0);
    });
  }
});

describe('refined Stadium board (design 1)', () => {
  it('has ONE focused captain call to action and a quiet sign-in link — no duplicate generic Sign in / Register buttons', () => {
    auth.value = { status: 'anon', user: null }; home.value = sample([liveMatch()]); renderAt('1');
    const cta = screen.getAllByRole('link', { name: /register a team/i }); expect(cta).toHaveLength(1); expect(cta[0]).toHaveAttribute('href', '/captain/teams');
    expect(screen.getByRole('link', { name: /captain sign in/i })).toHaveAttribute('href', '/login');
    expect(screen.queryByRole('link', { name: /^register$/i })).not.toBeInTheDocument(); expect(screen.queryByRole('link', { name: /^sign in$/i })).not.toBeInTheDocument();
  });
  it('sends a signed-in captain straight to team registration and others to their workspace', () => {
    auth.value = { status: 'authed', user: { role: 'Captain' } }; home.value = sample([]); const { unmount } = renderAt('1');
    expect(screen.getByRole('link', { name: /register a team/i })).toHaveAttribute('href', '/captain/teams'); unmount();
    auth.value = { status: 'authed', user: { role: 'Admin' } }; renderAt('1');
    expect(screen.getByRole('link', { name: /open my workspace/i })).toHaveAttribute('href', '/workspace/dashboard');
  });
  it('sport cards give helpful context instead of a dead "0 today · quiet" state', () => {
    auth.value = { status: 'anon', user: null }; home.value = sample([]); renderAt('1');
    expect(screen.getByText('Registration open')).toBeInTheDocument(); expect(screen.getByText('3 teams registered')).toBeInTheDocument();
    expect(screen.getByText('No tournament yet')).toBeInTheDocument(); expect(screen.getByText(/Next: \d\d:\d\d|Next match:/)).toBeInTheDocument();
    expect(document.body.textContent?.toLowerCase()).not.toContain('quiet'); expect(document.body.textContent?.toLowerCase()).not.toContain('0 today');
  });
  it('filters the sport cards with the pills', async () => {
    const { default: userEvent } = await import('@testing-library/user-event');
    auth.value = { status: 'anon', user: null }; home.value = sample([]); renderAt('1');
    await userEvent.click(screen.getByRole('button', { name: 'Chess' }));
    expect(screen.getByText('No tournament yet')).toBeInTheDocument(); expect(screen.queryByText('Registration open')).not.toBeInTheDocument();
  });
});

describe('header', () => {
  const layout = () => render(<MemoryRouter initialEntries={['/']}><Routes><Route element={<PublicLayout />}><Route index element={<p>page</p>} /></Route></Routes></MemoryRouter>);
  it('keeps the navbar clean: Live now, Sign in and Register — and no dev banner at the top', () => {
    auth.value = { status: 'anon', user: null }; home.value = sample([liveMatch()]); layout();
    expect(screen.getByRole('link', { name: /live now \(1\)/i })).toBeInTheDocument();
    expect(screen.getAllByRole('link', { name: /^sign in$/i }).length).toBeGreaterThan(0); expect(screen.getAllByRole('link', { name: /^register$/i }).length).toBeGreaterThan(0);
    expect(screen.queryByText(/dev mock mode/i)).not.toBeInTheDocument();
  });
  it('renders the ticker as two seamless sets so the marquee never cuts off or jumps', () => {
    auth.value = { status: 'anon', user: null }; home.value = sample([liveMatch()]); const { container } = layout();
    expect(container.querySelectorAll('.ticker .set')).toHaveLength(2); expect(container.querySelector('.ticker .set[aria-hidden]')).not.toBeNull();
  });
});
