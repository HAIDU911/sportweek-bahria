import { useQuery } from '@tanstack/react-query';
import { Bars } from './admin';
import { DataState, StatTile } from '../components/ui';
import { api } from '../lib/api';
import type { Insights } from '../lib/types';

/** Stakeholder view: aggregate numbers only — no names, emails, enrollment numbers or user lists. */
export function StakeholderInsights() {
  const q = useQuery({ queryKey: ['insights'], queryFn: () => api.get<Insights>('/api/insights/summary'), refetchInterval: 60000 });
  return (
    <>
      <div className="ws-top"><div><div className="eyebrow" style={{ marginBottom: 8 }}>Stakeholder view</div><h2>Insights</h2></div><span className="eyebrow">{q.data ? `Updated ${new Date(q.data.generatedAtUtc).toLocaleTimeString('en-GB')}` : ''}</span></div>
      <DataState q={q}>{(d) => { const max = Math.max(1, ...d.registrationsPerDay.map((x) => x.count)); return (
        <div className="stack" style={{ gap: 24 }}>
          <div className="grid g4"><StatTile eyebrow="Competition" value={d.totalTeams} label="Teams" /><StatTile eyebrow="Approved" value={d.approvedTeams} label="In the draw" /><StatTile eyebrow="Pending" value={d.pendingTeams} label="Awaiting review" /><StatTile eyebrow="Players" value={d.totalParticipants} label="Participants" /></div>
          <div className="grid g2">
            <section className="card"><h4>Registrations · last 14 days</h4><div className="cols" role="img" aria-label="Registrations per day">{d.registrationsPerDay.map((x) => <div className="c" key={x.dayUtc}><i style={{ height: `${(x.count / max) * 100}%` }} /><span>{new Date(x.dayUtc).getUTCDate()}</span></div>)}{d.registrationsPerDay.length === 0 && <p className="muted">No registrations yet.</p>}</div></section>
            <section className="card"><h4 style={{ marginBottom: 10 }}>Participants by department</h4><Bars rows={d.participantsByDepartment} /></section>
          </div>
          <p className="eyebrow">Aggregates only · no personal data is shown in this view</p>
        </div>); }}</DataState>
    </>
  );
}
