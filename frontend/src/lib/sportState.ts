import { dayLabel, fmtTime } from './format';
import type { FeedFixture, SportSummary } from './types';

export type Tone = 'live' | 'today' | 'upcoming' | 'open' | 'idle';
export interface SportState { tone: Tone; label: string; headline: string; detail: string }

const plural = (n: number, one: string, many = `${one}s`) => `${n} ${n === 1 ? one : many}`;

/**
 * What a sport card says. Never a dead end: even a sport with nothing scheduled tells the visitor what to expect
 * (next match, registration open, teams registered, or that nothing exists yet).
 */
export function sportState(s: SportSummary, liveMatch?: FeedFixture, nowMs = Date.now()): SportState {
  const teams = plural(s.teamsApproved, 'team');
  if (s.liveNow > 0) {
    const m = liveMatch;
    return { tone: 'live', label: `${s.liveNow} live`,
      headline: m ? `Live: ${m.homeTeam ?? 'TBD'} ${m.homeScore ?? 0}–${m.awayScore ?? 0} ${m.awayTeam ?? 'TBD'}` : 'Match in progress',
      detail: `${teams} · ${plural(s.tournaments, 'tournament')}` };
  }
  if (s.nextMatchAtUtc) {
    const day = dayLabel(s.nextMatchAtUtc, nowMs); const time = fmtTime(s.nextMatchAtUtc);
    return day === 'Today'
      ? { tone: 'today', label: `${plural(Math.max(s.todayCount, 1), 'match', 'matches')} today`, headline: `Next: ${time}`, detail: s.nextMatchLabel ?? teams }
      : { tone: 'upcoming', label: 'Upcoming', headline: `Next match: ${day}, ${time}`, detail: s.nextMatchLabel ?? teams };
  }
  if (s.registrationOpen > 0) return { tone: 'open', label: 'Registration open', headline: s.teamsApproved ? `${teams} registered` : 'Be the first to register', detail: 'Captains can register a team now' };
  if (s.teamsApproved > 0) return { tone: 'idle', label: 'Teams ready', headline: `${teams} registered`, detail: 'Fixtures will be published soon' };
  if (s.tournaments > 0) return { tone: 'idle', label: 'Coming soon', headline: 'No teams yet', detail: 'Teams appear here once they are approved' };
  return { tone: 'idle', label: 'Coming soon', headline: 'No tournament yet', detail: 'Check back when registration opens' };
}
