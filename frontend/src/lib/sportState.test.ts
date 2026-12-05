import { describe, expect, it } from 'vitest';
import { dayLabel } from './format';
import { sportState } from './sportState';
import type { FeedFixture, SportSummary } from './types';

const base: SportSummary = { sportId: 's', sportName: 'Futsal', slug: 'futsal', description: null, teamsApproved: 0, tournaments: 0, registrationOpen: 0, liveNow: 0, todayCount: 0, nextMatchAtUtc: null, nextMatchLabel: null };
const NOW = Date.parse('2026-11-27T07:00:00Z');   // 12:00 campus time (UTC+5)

describe('dayLabel (campus time)', () => {
  it('says Today / Tomorrow / a date, judged in Asia/Karachi not UTC', () => {
    expect(dayLabel('2026-11-27T10:00:00Z', NOW)).toBe('Today');
    expect(dayLabel('2026-11-27T20:30:00Z', NOW)).toBe('Tomorrow');   // 01:30 on the 28th in Karachi although still the 27th in UTC
    expect(dayLabel('2026-11-30T09:00:00Z', NOW)).toMatch(/Mon/);
    expect(dayLabel(null, NOW)).toBe('Unscheduled');
  });
});

describe('sportState — a quiet sport is never a dead end', () => {
  it('live match wins and shows the score', () => {
    const m = { homeTeam: 'A', awayTeam: 'B', homeScore: 2, awayScore: 1 } as FeedFixture;
    const s = sportState({ ...base, liveNow: 1, teamsApproved: 8, tournaments: 1 }, m, NOW);
    expect(s.tone).toBe('live'); expect(s.headline).toBe('Live: A 2–1 B'); expect(s.detail).toBe('8 teams · 1 tournament');
  });
  it('a match later today shows its time and fixture', () => {
    const s = sportState({ ...base, todayCount: 2, nextMatchAtUtc: '2026-11-27T11:00:00Z', nextMatchLabel: 'A vs B' }, undefined, NOW);
    expect(s.tone).toBe('today'); expect(s.label).toBe('2 matches today'); expect(s.headline).toBe('Next: 16:00'); expect(s.detail).toBe('A vs B');
  });
  it('a match tomorrow reads "Next match: Tomorrow, 16:00"', () => {
    const s = sportState({ ...base, nextMatchAtUtc: '2026-11-28T11:00:00Z', nextMatchLabel: 'A vs B' }, undefined, NOW);
    expect(s.tone).toBe('upcoming'); expect(s.headline).toBe('Next match: Tomorrow, 16:00');
  });
  it('registration open with and without teams', () => {
    expect(sportState({ ...base, registrationOpen: 1, teamsApproved: 5 }, undefined, NOW).headline).toBe('5 teams registered');
    expect(sportState({ ...base, registrationOpen: 1 }, undefined, NOW).headline).toBe('Be the first to register');
    expect(sportState({ ...base, registrationOpen: 1, teamsApproved: 1 }, undefined, NOW).headline).toBe('1 team registered');
  });
  it('teams registered but nothing scheduled, and the truly empty case', () => {
    expect(sportState({ ...base, teamsApproved: 6, tournaments: 1 }, undefined, NOW)).toMatchObject({ label: 'Teams ready', detail: 'Fixtures will be published soon' });
    expect(sportState(base, undefined, NOW)).toMatchObject({ tone: 'idle', label: 'Coming soon', headline: 'No tournament yet' });
    expect(sportState({ ...base, tournaments: 1 }, undefined, NOW)).toMatchObject({ headline: 'No teams yet' });
  });
  it('never mentions "0 today" or "quiet"', () => {
    for (const s of [base, { ...base, teamsApproved: 3 }, { ...base, registrationOpen: 1 }]) { const t = JSON.stringify(sportState(s, undefined, NOW)).toLowerCase(); expect(t).not.toContain('quiet'); expect(t).not.toContain('0 today'); }
  });
});
