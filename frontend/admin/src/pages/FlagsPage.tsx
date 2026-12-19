import { useState, type FormEvent } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Link } from 'react-router-dom';
import type { AdminFlag, FlagReviewStatus, PagedResult } from '@shared/api-types';
import { api, qs } from '../lib/api';
import { Badge, Empty, ErrorBanner, Loading, Pager, formatDateTime } from '../lib/ui';

export function FlagsPage() {
  const qc = useQueryClient();
  const [status, setStatus] = useState<FlagReviewStatus | ''>('Pending');
  const [page, setPage] = useState(1);
  const [reviewing, setReviewing] = useState<number | null>(null);

  const flags = useQuery({
    queryKey: ['flags', status, page],
    queryFn: () => api<PagedResult<AdminFlag>>(`/api/admin/flags${qs({ status, page })}`),
  });
  const review = useMutation({
    mutationFn: ({ id, ...body }: { id: number; outcome: 'Upheld' | 'Dismissed'; note: string; removeReport: boolean }) =>
      api(`/api/admin/flags/${id}/review`, { method: 'POST', json: body }),
    onSuccess: () => {
      setReviewing(null);
      void qc.invalidateQueries({ queryKey: ['flags'] });
      void qc.invalidateQueries({ queryKey: ['stats'] });
    },
  });

  return (
    <section>
      <h1>Flagged reports</h1>
      <p className="muted">Reports flagged by users as inaccurate, offensive, fraudulent or showing unsafe images. Record an outcome for each review.</p>
      <div className="filters">
        <select aria-label="Review status" value={status} onChange={(e) => { setPage(1); setStatus(e.target.value as FlagReviewStatus | ''); }}>
          <option value="Pending">Pending review</option>
          <option value="Upheld">Upheld</option>
          <option value="Dismissed">Dismissed</option>
          <option value="">All</option>
        </select>
      </div>
      <ErrorBanner error={flags.error ?? review.error} />
      {flags.isLoading ? <Loading /> : !flags.data?.items.length ? (
        <Empty>{status === 'Pending' ? 'No flags waiting for review.' : 'No flags found.'}</Empty>
      ) : (
        <>
          <ul className="cards">
            {flags.data.items.map((f) => (
              <li key={f.id} className="card">
                <div className="title-row">
                  <Link to={`/reports/${f.itemType.toLowerCase()}/${f.itemId}`}><strong>{f.itemTitle}</strong></Link>
                  <Badge value={f.reason} /> <Badge value={f.reviewStatus} /> <span className="muted small">Report is {f.itemStatus}</span>
                </div>
                <p className="prewrap">{f.details}</p>
                <p className="muted small">Flagged {formatDateTime(f.createdAt)}{f.reviewedAt ? ` · reviewed ${formatDateTime(f.reviewedAt)}` : ''}</p>
                {f.reviewOutcome && <p><strong>Outcome:</strong> {f.reviewOutcome}</p>}
                {f.reviewStatus === 'Pending' && (reviewing === f.id ? (
                  <ReviewForm busy={review.isPending} onCancel={() => setReviewing(null)} onSubmit={(v) => review.mutate({ id: f.id, ...v })} />
                ) : (
                  <button className="btn btn-primary" onClick={() => setReviewing(f.id)}>Review…</button>
                ))}
              </li>
            ))}
          </ul>
          <Pager page={page} totalPages={flags.data.totalPages} onChange={setPage} />
        </>
      )}
    </section>
  );
}

function ReviewForm({ onSubmit, onCancel, busy }: {
  onSubmit: (v: { outcome: 'Upheld' | 'Dismissed'; note: string; removeReport: boolean }) => void;
  onCancel: () => void;
  busy: boolean;
}) {
  const [outcome, setOutcome] = useState<'Upheld' | 'Dismissed'>('Dismissed');
  const [note, setNote] = useState('');
  const [removeReport, setRemoveReport] = useState(false);
  const submit = (e: FormEvent) => {
    e.preventDefault();
    onSubmit({ outcome, note: note.trim(), removeReport: outcome === 'Upheld' && removeReport });
  };
  return (
    <form className="reason-form" onSubmit={submit}>
      <fieldset>
        <legend>Outcome</legend>
        <label className="checkbox"><input type="radio" name="outcome" checked={outcome === 'Dismissed'} onChange={() => setOutcome('Dismissed')} /> Dismiss – no action needed</label>
        <label className="checkbox"><input type="radio" name="outcome" checked={outcome === 'Upheld'} onChange={() => setOutcome('Upheld')} /> Uphold – the flag is justified</label>
      </fieldset>
      {outcome === 'Upheld' && (
        <label className="checkbox"><input type="checkbox" checked={removeReport} onChange={(e) => setRemoveReport(e.target.checked)} /> Also remove the report (owner is notified with the note below)</label>
      )}
      <label>
        Review note (recorded; shown to the owner if the report is removed)
        <textarea value={note} onChange={(e) => setNote(e.target.value)} rows={2} minLength={3} maxLength={500} required />
      </label>
      <div className="row">
        <button className="btn btn-primary" type="submit" disabled={busy || note.trim().length < 3}>{busy ? 'Saving…' : 'Record outcome'}</button>
        <button className="btn btn-ghost" type="button" onClick={onCancel}>Cancel</button>
      </div>
    </form>
  );
}
