import { useState } from 'react';
import { Link, NavLink, useParams } from 'react-router-dom';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import type { Claim, Match, MatchResponse, MyReport } from '@shared/api-types';
import { errorText } from '../lib/api';
import { useAuth } from '../lib/auth';
import { matchesApi, reportsApi } from '../lib/endpoints';
import { formatDate, isOpen } from '../lib/format';
import { Empty, ErrorBox, Loading, Notice, Stamp, StatusStamp, TypeStamp, refNo, reportPath, useTitle } from '../components/ui';
import { MatchCard } from '../components/MatchCard';

export function DeskPage() {
  useTitle('My desk');
  const { tab = 'reports' } = useParams();
  const { user } = useAuth();
  const dash = useQuery({ queryKey: ['dashboard'], queryFn: reportsApi.dashboard });
  const d = dash.data;
  const toReview = d?.claims.filter((c) => !c.iAmClaimant && c.status === 'Pending').length ?? 0;
  const openCount = d?.reports.filter((r) => isOpen(r.status)).length ?? 0;

  return (
    <>
      <div className="page-head">
        <div>
          <h1>{user ? `${user.fullName.split(' ')[0]}'s desk` : 'My desk'}</h1>
          {d ? (
            <p className="page-head-meta">
              {openCount} open report{openCount === 1 ? '' : 's'}, {d.matches.length} possible match{d.matches.length === 1 ? '' : 'es'} and {d.claims.length === 0 ? 'no' : d.claims.length} claim{d.claims.length === 1 ? '' : 's'}.
            </p>
          ) : null}
        </div>
        {/* Wide screens have both report actions in the masthead; phones get them here. */}
        <div className="row page-head-phone">
          <Link to="/report/lost/new" className="btn btn-lost">Report a lost item</Link>
          <Link to="/report/found/new" className="btn btn-found">Report a found item</Link>
        </div>
      </div>
      {toReview > 0 ? <Notice tone="warn" title={`${toReview} claim${toReview === 1 ? '' : 's'} waiting for your decision`}><Link to="/desk/claims">Review claims</Link></Notice> : null}
      <nav className="tabs" aria-label="Desk sections">
        <NavLink to="/desk" end className={({ isActive }) => (isActive || tab === 'reports' ? 'active' : '')}>Reports {d ? <span className="mono small">({d.reports.length})</span> : null}</NavLink>
        <NavLink to="/desk/matches">Possible matches {d ? <span className="mono small">({d.matches.length})</span> : null}</NavLink>
        <NavLink to="/desk/claims">Claims {d ? <span className="mono small">({d.claims.length})</span> : null}</NavLink>
      </nav>
      {dash.isLoading ? <Loading /> : dash.error ? <ErrorBox error={dash.error} retry={() => void dash.refetch()} /> : d ? (
        tab === 'matches' ? <MatchList matches={d.matches} /> : tab === 'claims' ? <ClaimLedger claims={d.claims} /> : <ReportLedger reports={d.reports} />
      ) : null}
    </>
  );
}

function ReportLedger({ reports }: { reports: MyReport[] }) {
  if (reports.length === 0) {
    return (
      <div className="empty first-steps">
        <h2>Nothing filed yet. What happened?</h2>
        <div className="big-tags">
          <Link to="/report/lost/new" className="big-tag lost"><strong>I lost something</strong><span>File a lost report. We check every found report against it.</span></Link>
          <Link to="/report/found/new" className="big-tag found"><strong>I found something</strong><span>Record it and say where it is being held.</span></Link>
        </div>
        <p className="small"><Link to="/search">Or search the register</Link> for something that may already be reported.</p>
      </div>
    );
  }
  const sorted = [...reports].sort((a, b) => Number(isOpen(b.status)) - Number(isOpen(a.status)));
  return (
    <ul className="ledger">
      {sorted.map((r) => (
        <li key={`${r.type}-${r.id}`}>
          <span className={`ledger-ref ref-${r.type === 'Lost' ? 'lost' : 'found'}`}>{refNo(r.type, r.id)}</span>
          <Link to={reportPath(r.type, r.id)}>
            <span className="ledger-title">{r.title}</span>
            <span className="small muted">, {r.categoryName}, {formatDate(r.eventDate)}</span>
          </Link>
          <span className="row">
            <TypeStamp type={r.type} />
            <StatusStamp status={r.status} />
            {r.activeMatchCount > 0 ? <Stamp tone="warn">{r.activeMatchCount} match{r.activeMatchCount === 1 ? '' : 'es'}</Stamp> : null}
            {r.pendingClaimCount > 0 ? <Stamp tone="info">{r.pendingClaimCount} claim{r.pendingClaimCount === 1 ? '' : 's'}</Stamp> : null}
          </span>
        </li>
      ))}
    </ul>
  );
}

export function MatchList({ matches }: { matches: Match[] }) {
  const qc = useQueryClient();
  const [busy, setBusy] = useState<number | null>(null);
  const respond = useMutation({
    mutationFn: ({ id, r }: { id: number; r: MatchResponse }) => matchesApi.respond(id, r),
    onMutate: ({ id }) => setBusy(id),
    onSettled: () => {
      setBusy(null);
      void qc.invalidateQueries({ queryKey: ['dashboard'] });
      void qc.invalidateQueries({ queryKey: ['report-matches'] });
    },
  });
  if (matches.length === 0) return <Empty>No suggested matches right now. You get a notice as soon as one turns up.</Empty>;
  return (
    <div className="stack">
      {respond.error ? <Notice tone="bad">{errorText(respond.error)}</Notice> : null}
      {matches.map((m) => <MatchCard key={m.id} match={m} busy={busy === m.id} onRespond={(r) => respond.mutate({ id: m.id, r })} />)}
    </div>
  );
}

const CLAIM_TONE = { Pending: 'warn', Accepted: 'found', Rejected: 'lost', Withdrawn: 'muted', Cancelled: 'muted' } as const;

export function ClaimLedger({ claims }: { claims: Claim[] }) {
  if (claims.length === 0) return <Empty>No claims yet. Claims you send and claims on your reports are listed here.</Empty>;
  return (
    <ul className="ledger">
      {claims.map((c) => (
        <li key={c.id}>
          <span className="ledger-ref">C-{String(c.id).padStart(6, '0')}</span>
          <Link to={`/claims/${c.id}`}>
            <span className="ledger-title">{c.itemTitle}</span>
            <span className="small muted"> · {c.iAmClaimant ? 'sent by you' : `from ${c.claimantFirstName ?? 'another user'}`} · {formatDate(c.createdAt)}</span>
          </Link>
          <Stamp tone={CLAIM_TONE[c.status]}>{c.status}</Stamp>
        </li>
      ))}
    </ul>
  );
}
