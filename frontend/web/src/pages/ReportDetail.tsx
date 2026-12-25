import { useState } from 'react';
import { Link, useNavigate, useParams } from 'react-router-dom';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import type { ItemType, ReportDetail } from '@shared/api-types';

import { reportsApi } from '../lib/endpoints';
import { contactLabel, formatDate, holdingLabel, identifierLabel, isOpen } from '../lib/format';
import { Button, ErrorBox, FormAlert, Loading, Notice, Photo, StatusStamp, TypeStamp, refNo, reportPath, useTitle } from '../components/ui';
import { Icon } from '../components/Icon';

export function useReportParams() {
  const p = useParams();
  const type: ItemType = p.type === 'found' ? 'Found' : 'Lost';
  return { type, id: Number(p.id) };
}

export function ReportDetailPage() {
  const { type, id } = useReportParams();
  const navigate = useNavigate();
  const qc = useQueryClient();
  const q = useQuery({ queryKey: ['report', type, id], queryFn: () => reportsApi.get(type, id) });
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<unknown>(null);
  useTitle(q.data?.title ?? 'Report');

  if (q.isLoading) return <Loading />;
  if (q.error || !q.data) return <ErrorBox error={q.error} retry={() => void q.refetch()} />;
  const r = q.data;
  const open = isOpen(r.status);

  const act = async (label: string, fn: () => Promise<unknown>, after?: () => void) => {
    if (!window.confirm(label)) return;
    setBusy(true);
    setError(null);
    try {
      const res = await fn();
      if (res && typeof res === 'object' && 'id' in res) qc.setQueryData(['report', type, id], res as ReportDetail);
      void qc.invalidateQueries({ queryKey: ['dashboard'] });
      after?.();
    } catch (e) {
      setError(e);
    } finally {
      setBusy(false);
    }
  };

  const facts: [string, string | null | undefined][] = [
    ['Category', r.category.name],
    [r.type === 'Lost' ? 'Lost on' : 'Found on', formatDate(r.eventDate)],
    ['Place', r.location ? `${r.location.name}${r.location.areaOrCity ? `, ${r.location.areaOrCity}` : ''}` : null],
    ['Spot', r.placeDetail],
    ['Colour', r.color], ['Brand', r.brand], ['Model', r.model], ['Material', r.material], ['Size', r.size],
    ['Marks', r.identifyingMarks],
    ...(r.type === 'Found' ? [
      ['Held by', r.holdingArrangement ? holdingLabel[r.holdingArrangement] : null] as [string, string | null],
      ['Kept at', r.holdingLocation] as [string, string | null],
    ] : []),
  ];

  return (
    <div className="split">
      <article>
        <p className="mono small muted">{refNo(r.type, r.id)} · filed {formatDate(r.createdAt)}</p>
        <div className="row" style={{ marginBottom: 8 }}><TypeStamp type={r.type} big /><StatusStamp status={r.status} /></div>
        <h1>{r.title}</h1>
        <FormAlert error={error} />
        {r.isOwner && r.moderationNote ? <Notice tone="warn" title="Note from a moderator">{r.moderationNote}</Notice> : null}
        {r.isOwner && r.hiddenPendingReview ? <Notice tone="warn" title="Hidden while moderators review it">Several people reported a problem with this listing. Others cannot see it until a moderator has looked at it.</Notice> : null}
        {r.photosHidden ? <Notice>There are photos, but this is a document or card. They are shown only to the person whose claim is accepted.</Notice> : null}
        {r.images.length > 0 ? (
          <div className="gallery" aria-label={`${r.images.length} photo${r.images.length === 1 ? '' : 's'}`}>
            {r.images.map((img, i) => <Photo key={img.id} path={img.url} alt={`Photo ${i + 1} of ${r.title}`} />)}
          </div>
        ) : null}
        <div className="sheet" style={{ marginTop: 16 }}>
          <p className="prewrap">{r.description}</p>
          <dl className="fields">
            {facts.filter(([, v]) => v).map(([k, v]) => <div key={k} style={{ display: 'contents' }}><dt>{k}</dt><dd>{v}</dd></div>)}
          </dl>
        </div>
      </article>

      <aside className="stack">
        {r.isOwner ? (
          <>
            <div className="sheet stack">
              <h2>Only you see this</h2>
              <dl className="fields">
                <dt>Number on file</dt><dd className="mono">{r.hasUniqueIdentifier ? `${identifierLabel[r.uniqueIdentifierType ?? 'Other']} ${r.uniqueIdentifierHint ?? ''}` : 'None'}</dd>
                {r.type === 'Found' ? <><dt>Private detail</dt><dd>{r.withheldDetails ?? 'None. Consider adding one.'}</dd><dt>Your questions</dt><dd>{r.questions.length ? <ul>{r.questions.map((x) => <li key={x}>{x}</li>)}</ul> : 'None. Edit the report to add one.'}</dd></> : null}
                <dt>Shared after a claim is accepted</dt><dd>{r.preferredContactMethod ? contactLabel[r.preferredContactMethod] : ''}</dd>
              </dl>
            </div>
            <div className="sheet stack">
              <h2>This report</h2>
              <Link className="btn" to={`${reportPath(type, id)}/matches`}><Icon name="match" size={18} />Possible matches</Link>
              <ul className="action-list">
                <li><Link to={`${reportPath(type, id)}/claims`}>Claims received</Link></li>
                {open ? <li><Link to={`${reportPath(type, id)}/edit`}><Icon name="edit" size={16} />Edit details</Link></li> : null}
                {open ? <li><Link to={`${reportPath(type, id)}/photos`}><Icon name="image" size={16} />Photos</Link></li> : null}
                <li><Link to={`${reportPath(type, id)}/history`}>Status history</Link></li>
              </ul>
              {open ? (
                <div className="row">
                  <Button variant="outline" busy={busy} onClick={() => act(type === 'Lost' ? 'Mark this item as recovered? The report closes and leaves search and matching.' : 'Mark this item as returned to its owner? The report closes. If you accepted a claim, enter the hand-over code on that claim instead: it proves the right person got it.', () => reportsApi.recovered(type, id))}>
                    <Icon name="check" size={18} />{type === 'Lost' ? 'I got it back' : 'Returned to owner'}
                  </Button>
                  <Button variant="plain" onClick={() => act('Withdraw this report? It is hidden from others until you reopen it.', () => reportsApi.withdraw(type, id))}>Withdraw</Button>
                </div>
              ) : r.status === 'Withdrawn' ? (
                <div><Button variant="outline" busy={busy} onClick={() => act('Reopen this report?', () => reportsApi.reactivate(type, id))}>Reopen</Button></div>
              ) : null}
              <div className="danger-zone">
                <Button variant="plain" className="btn btn-plain btn-plain-danger" onClick={() => act('Delete this report? The description, photos and private details are removed for good.', () => reportsApi.remove(type, id), () => navigate('/desk'))}>
                  <Icon name="trash" size={16} />Delete report
                </Button>
              </div>
            </div>
          </>
        ) : (
          <div className="sheet stack">
            <h2>{r.type === 'Found' ? 'Is this yours?' : 'Have you found this?'}</h2>
            <p className="small">
              {r.type === 'Found'
                ? 'Send a claim and answer the finder’s questions about the item. If they accept, you can write to each other here.'
                : 'Tell the owner what you found and where. If they accept, you can write to each other here.'}
            </p>
            {r.myClaimId ? <Link className="btn" to={`/claims/${r.myClaimId}`}>See your claim ({r.myClaimStatus})</Link>
              : r.canClaim ? <Link className="btn" to={`${reportPath(type, id)}/claim`}>{r.type === 'Found' ? 'Claim this item' : 'I may have found it'}</Link> : null}
            {r.myClaimId && r.canClaim ? <Link to={`${reportPath(type, id)}/claim`}>Send another claim</Link> : null}
            {r.claimRetryAt ? <p className="small muted">You can send one more claim from {new Date(r.claimRetryAt).toLocaleString()}.</p> : null}
            <p className="small muted">FindBack does not check who owns anything. Never pay to get an item back.</p>
            <Link to={`${reportPath(type, id)}/flag`} className="row small" style={{ gap: 6 }}><Icon name="flag" size={16} />Report a problem with this listing</Link>
          </div>
        )}
      </aside>
    </div>
  );
}
