import { Link } from 'react-router-dom';
import type { Match, MatchResponse } from '@shared/api-types';
import { formatDate } from '../lib/format';
import { Icon, type IconName } from './Icon';
import { Button, Photo, Stamp, refNo, reportPath } from './ui';

const EVIDENCE_ICON: Record<string, IconName> = { identifier: 'hash', category: 'layers', date: 'calendar', location: 'pin', text: 'text', attributes: 'tag' };

/** A suggested pair. Wording never implies certainty, and withheld details are never part of the evidence. */
export function MatchCard({ match, onRespond, busy }: { match: Match; onRespond: (r: MatchResponse) => void; busy?: boolean }) {
  const c = match.counterpart;
  return (
    <article className="sheet match-card stack" aria-labelledby={`m-${match.id}`}>
      <div className="spread">
        <div className="row">
          <Stamp tone={match.identifierMatch ? 'info' : 'warn'}>{match.strengthLabel}</Stamp>
          {match.status === 'Confirmed' ? <Stamp tone="found">Both of you find it plausible</Stamp> : null}
        </div>
        <span className="mono small muted">for your report “{match.myReportTitle}”</span>
      </div>
      <div className="row" style={{ alignItems: 'flex-start', gap: 14 }}>
        <Photo path={c.thumbnailUrl} alt={c.title} />
        <div>
          <h3 id={`m-${match.id}`}><Link to={reportPath(c.type, c.id)}>{c.title}</Link></h3>
          <p className="small muted">{c.categoryName} · {c.type === 'Found' ? 'found' : 'lost'} {formatDate(c.eventDate)}{c.placeName ? ` · ${c.placeName}` : ''}</p>
          <p className="mono small muted">{refNo(c.type, c.id)}</p>
        </div>
      </div>
      <div>
        <p className="section-label" style={{ margin: '4px 0 6px' }}>Why these two were put side by side</p>
        <ul className="evidence">
          {match.evidence.map((e) => (
            <li key={e.code}><Icon name={EVIDENCE_ICON[e.code] ?? 'check'} size={16} /><span>{e.text}</span></li>
          ))}
        </ul>
      </div>
      <p className="small muted">Similar descriptions are not proof that this is the same item.</p>
      {match.otherPartyResponse === 'Confirmed' && match.myResponse !== 'Confirmed' ? <p className="small">The other reporter has marked this as plausible.</p> : null}
      <div className="row">
          {match.myResponse !== 'Confirmed'
            ? <Button busy={busy} onClick={() => onRespond('Confirmed')}><Icon name="check" size={18} />Could be it</Button>
            : <Stamp tone="found">You marked this plausible</Stamp>}
          {match.myResponse !== 'Dismissed' ? <Button variant="outline" disabled={busy} onClick={() => onRespond('Dismissed')}><Icon name="cross" size={18} />Not it</Button> : null}
          {match.myClaimId
            ? <Link to={`/claims/${match.myClaimId}`}>See my claim</Link>
            : <Link to={`${reportPath(c.type, c.id)}/claim?match=${match.id}`}>{c.type === 'Found' ? 'Claim this item' : 'Tell the owner'}</Link>}
      </div>
    </article>
  );
}
