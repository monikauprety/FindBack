import { useState, type FormEvent } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Link, useSearchParams } from 'react-router-dom';
import type { AdminClaim, AdminClaimMessage, NumberCheck, PagedResult } from '@shared/api-types';
import { api, qs } from '../lib/api';
import { Badge, Empty, ErrorBanner, Loading, Pager, ReasonForm, formatDate, formatDateTime } from '../lib/ui';

const NUMBER: Record<NumberCheck, string | null> = {
  NotAsked: null, NotGiven: 'asked for, not given', NothingToCompare: 'given, but the report has none', Match: 'matches', NoMatch: 'does not match',
};

type Action = 'review' | 'deactivate' | 'messages';

/** Claims across all reports. The filters live in the address, so other pages can link to one user's or one report's claims. */
export function ClaimsPage() {
  const qc = useQueryClient();
  const [params, setParams] = useSearchParams();
  const get = (k: string) => params.get(k) ?? '';
  const page = Number(get('page')) || 1;
  const set = (changes: Record<string, string>) => {
    const next = new URLSearchParams(params);
    next.delete('page');
    for (const [k, v] of Object.entries(changes)) if (v) next.set(k, v); else next.delete(k);
    setParams(next);
  };
  const [acting, setActing] = useState<{ id: number; action: Action } | null>(null);

  const filter = {
    status: get('status'), reportedOnly: get('show') === 'reported', fraudulentOnly: get('show') === 'fraudulent',
    claimantId: get('claimantId'), itemType: get('itemType'), itemId: get('itemId'), page,
  };
  const claims = useQuery({ queryKey: ['claims', filter], queryFn: () => api<PagedResult<AdminClaim>>(`/api/admin/claims${qs(filter)}`) });
  const act = useMutation({
    mutationFn: ({ path, body }: { path: string; body: object }) => api(path, { method: 'POST', json: body }),
    onSuccess: () => {
      setActing(null);
      for (const key of ['claims', 'stats', 'users']) void qc.invalidateQueries({ queryKey: [key] });
    },
  });
  const narrowed = filter.claimantId || filter.itemId;

  return (
    <section>
      <h1>Claims</h1>
      <p className="muted">Look for one person claiming many items, answers that change between attempts, and claims that users reported.</p>
      <div className="filters">
        <select aria-label="Which claims" value={get('show')} onChange={(e) => set({ show: e.target.value })}>
          <option value="">All claims</option>
          <option value="reported">Reported, waiting for review</option>
          <option value="fraudulent">Marked fraudulent</option>
        </select>
        <select aria-label="Status" value={get('status')} onChange={(e) => set({ status: e.target.value })}>
          <option value="">Any status</option>
          {['Pending', 'Accepted', 'Rejected', 'Withdrawn', 'Cancelled'].map((s) => <option key={s}>{s}</option>)}
        </select>
        {narrowed ? <button className="btn btn-ghost" onClick={() => set({ claimantId: '', itemType: '', itemId: '' })}>Only {filter.claimantId ? 'one person' : 'one report'}: show all</button> : null}
      </div>
      <ErrorBanner error={claims.error ?? act.error} />
      {claims.isLoading ? <Loading /> : !claims.data?.items.length ? <Empty>No claims found.</Empty> : (
        <>
          <ul className="cards">
            {claims.data.items.map((c) => {
              const open = acting?.id === c.id ? acting.action : null;
              const toggle = (action: Action) => setActing(open === action ? null : { id: c.id, action });
              return (
                <li key={c.id} className="card">
                  <div className="title-row">
                    <strong>#{c.id}</strong> <Link to={`/reports/${c.itemType.toLowerCase()}/${c.itemId}`}>{c.itemTitle}</Link>
                    <Badge value={c.status} />
                    {c.isFraudulent ? <Badge value="Fraudulent" /> : c.reportedAt && !c.moderatedAt ? <Badge value="Reported" /> : null}
                    <span className="muted small">{formatDateTime(c.createdAt)} · reporter {c.reporterName}</span>
                  </div>
                  <p>
                    <Link to={`/claims?claimantId=${c.claimantId}`}>{c.claimantName}</Link> <span className="muted break">({c.claimantEmail})</span> <Badge value={c.claimantState} />
                    <br />
                    <span className="small">Member since {formatDate(c.claimantSince)} · phone {c.claimantPhoneVerified ? 'verified' : 'not verified'} · {c.claimantClaims} claims, {c.claimantRejected} rejected, {c.claimantFraudulent} fraudulent</span>
                  </p>
                  <p className="prewrap">{c.message}</p>
                  {c.answers.length || NUMBER[c.numberCheck] || c.handedOverAt ? (
                    <dl className="fields">
                      {c.answers.map((a) => <div key={a.question}><dt>{a.question}</dt><dd>{a.answer}{a.matches === null ? '' : a.matches ? ' (matches)' : ' (does not match)'}</dd></div>)}
                      {NUMBER[c.numberCheck] ? <div><dt>Serial or document number</dt><dd>{NUMBER[c.numberCheck]}</dd></div> : null}
                      {c.handedOverAt ? <div><dt>Handed over with code</dt><dd>{formatDateTime(c.handedOverAt)}</dd></div> : null}
                    </dl>
                  ) : null}
                  {c.reportedAt ? <p><strong>Reported by the {c.reportedByClaimant ? 'claimant' : 'reporter'}:</strong> {c.reportReason}</p> : null}
                  {c.moderatedAt ? <p className="muted small">Reviewed {formatDateTime(c.moderatedAt)}: {c.moderationNote}</p> : null}
                  <div className="row">
                    <button className="btn btn-primary" onClick={() => toggle('review')}>Review…</button>
                    {c.reportedAt ? <button className="btn" onClick={() => toggle('messages')}>{open === 'messages' ? 'Hide messages' : 'Messages'}</button> : null}
                    {c.claimantState === 'Active' ? <button className="btn btn-ghost" onClick={() => toggle('deactivate')}>Deactivate claimant…</button> : null}
                  </div>
                  {open === 'review' ? <ReviewForm busy={act.isPending} onCancel={() => setActing(null)} onSubmit={(body) => act.mutate({ path: `/api/admin/claims/${c.id}/review`, body })} /> : null}
                  {open === 'deactivate' ? (
                    <ReasonForm label={`Reason for deactivating ${c.claimantName}. Also removes their open reports and ends all their claims.`} submitLabel="Deactivate" danger busy={act.isPending}
                      onSubmit={(reason) => act.mutate({ path: `/api/admin/users/${c.claimantId}/deactivate`, body: { reason } })} onCancel={() => setActing(null)} />
                  ) : null}
                  {open === 'messages' ? <Messages id={c.id} /> : null}
                </li>
              );
            })}
          </ul>
          <Pager page={page} totalPages={claims.data.totalPages} onChange={(p) => set({ page: String(p) })} />
        </>
      )}
    </section>
  );
}

function Messages({ id }: { id: number }) {
  const q = useQuery({ queryKey: ['claim-messages', id], queryFn: () => api<AdminClaimMessage[]>(`/api/admin/claims/${id}/messages`) });
  if (q.isLoading) return <Loading />;
  if (q.error) return <ErrorBanner error={q.error} />;
  if (!q.data?.length) return <Empty>They have not written to each other.</Empty>;
  return (
    <dl className="fields">
      {q.data.map((m, i) => <div key={i}><dt>{m.fromClaimant ? 'Claimant' : 'Reporter'}, {formatDateTime(m.createdAt)}</dt><dd className="prewrap">{m.body}</dd></div>)}
    </dl>
  );
}

function ReviewForm({ onSubmit, onCancel, busy }: { onSubmit: (v: { fraudulent: boolean; note: string }) => void; onCancel: () => void; busy: boolean }) {
  const [fraudulent, setFraudulent] = useState(false);
  const [note, setNote] = useState('');
  const submit = (e: FormEvent) => {
    e.preventDefault();
    onSubmit({ fraudulent, note: note.trim() });
  };
  return (
    <form className="reason-form" onSubmit={submit}>
      <fieldset>
        <legend>Outcome</legend>
        <label className="checkbox"><input type="radio" name="fraud" checked={!fraudulent} onChange={() => setFraudulent(false)} /> Not fraudulent</label>
        <label className="checkbox"><input type="radio" name="fraud" checked={fraudulent} onChange={() => setFraudulent(true)} /> Fraudulent: end the claim and warn finders about this person</label>
      </fieldset>
      <label>
        Review note (only moderators see it)
        <textarea value={note} onChange={(e) => setNote(e.target.value)} rows={2} minLength={3} maxLength={500} required />
      </label>
      <div className="row">
        <button className="btn btn-primary" type="submit" disabled={busy || note.trim().length < 3}>{busy ? 'Saving…' : 'Record outcome'}</button>
        <button className="btn btn-ghost" type="button" onClick={onCancel}>Cancel</button>
      </div>
    </form>
  );
}
