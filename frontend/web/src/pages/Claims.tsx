import { useState } from 'react';
import { Link, useNavigate, useParams, useSearchParams } from 'react-router-dom';
import { useForm } from 'react-hook-form';
import { zodResolver } from '@hookform/resolvers/zod';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import type { z } from 'zod';
import type { ClaimantHistory, ContactParty, FlagReason } from '@shared/api-types';

import { claimsApi, flagsApi, reportsApi } from '../lib/endpoints';
import { formatDate } from '../lib/format';
import { claimSchema, claimSchemaWithQuestion, flagSchema } from '../lib/validation';
import { BackLink, Button, Choices, Empty, ErrorBox, FormAlert, Loading, Notice, Stamp, StatusStamp, TextArea, refNo, reportPath, useTitle } from '../components/ui';
import { ClaimLedger } from './Desk';
import { useReportParams } from './ReportDetail';
import { Icon } from '../components/Icon';

export function ClaimFormPage() {
  const { type, id } = useReportParams();
  const [params] = useSearchParams();
  const matchId = params.get('match') ? Number(params.get('match')) : null;
  const navigate = useNavigate();
  const qc = useQueryClient();
  const report = useQuery({ queryKey: ['report', type, id], queryFn: () => reportsApi.get(type, id) });
  const [error, setError] = useState<unknown>(null);
  const { register, handleSubmit, formState: { errors, isSubmitting } } = useForm<z.infer<typeof claimSchema>>({ resolver: zodResolver(report.data?.verificationQuestion ? claimSchemaWithQuestion : claimSchema) });
  useTitle(type === 'Found' ? 'Claim an item' : 'Contact the owner');

  const submit = handleSubmit(async (v) => {
    setError(null);
    try {
      const c = await claimsApi.create({ itemType: type, itemId: id, matchId, message: v.message.trim(), verificationAnswer: v.verificationAnswer?.trim() || null });
      void qc.invalidateQueries({ queryKey: ['dashboard'] });
      void qc.invalidateQueries({ queryKey: ['report', type, id] });
      navigate(`/claims/${c.id}`, { replace: true });
    } catch (e) {
      setError(e);
    }
  });

  if (report.isLoading) return <Loading />;
  if (report.error || !report.data) return <ErrorBox error={report.error} />;
  const r = report.data;
  return (
    <form className="stack page-narrow" onSubmit={submit} noValidate>
      <BackLink to={reportPath(type, id)}>{r.title}</BackLink>
      <h1>{type === 'Found' ? 'Claim this item' : 'Tell the owner you may have found it'}</h1>
      <Notice>
        {type === 'Found'
          ? 'Describe the item in your own words and include things that are not on the listing: contents, damage, marks. The finder compares them with a detail they kept private.'
          : 'Say what you found, when and where, so the owner can judge whether it is theirs.'}
      </Notice>
      <FormAlert error={error} />
      <TextArea id="message" label="Your message" maxLength={1000} hint="Leave out passwords, PINs and full card or document numbers." error={errors.message?.message} {...register('message')} />
      {r.verificationQuestion ? <TextArea id="verificationAnswer" label={`The finder asks: ${r.verificationQuestion}`} maxLength={500} error={errors.verificationAnswer?.message} {...register('verificationAnswer')} /> : null}
      <p className="small muted">Your contact details are shared only if the reporter accepts. FindBack does not check ownership. If a claim is not accepted, you can try only once more, a day later.</p>
      <Button type="submit" busy={isSubmitting}>Send</Button>
    </form>
  );
}

const TONE = { Pending: 'warn', Accepted: 'found', Rejected: 'lost', Withdrawn: 'muted', Cancelled: 'muted' } as const;

export function ClaimDetailPage() {
  const id = Number(useParams().id);
  useTitle('Claim');
  const qc = useQueryClient();
  const claim = useQuery({ queryKey: ['claim', id], queryFn: () => claimsApi.get(id) });
  const contact = useQuery({ queryKey: ['claim-contact', id], queryFn: () => claimsApi.contact(id), enabled: claim.data?.status === 'Accepted' });
  const [note, setNote] = useState('');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<unknown>(null);

  if (claim.isLoading) return <Loading />;
  if (claim.error || !claim.data) return <ErrorBox error={claim.error} />;
  const c = claim.data;

  const act = async (fn: () => Promise<unknown>, confirm?: string) => {
    if (confirm && !window.confirm(confirm)) return;
    setBusy(true);
    setError(null);
    try {
      await fn();
      await claim.refetch();
      void qc.invalidateQueries({ queryKey: ['dashboard'] });
    } catch (e) {
      setError(e);
    } finally {
      setBusy(false);
    }
  };

  return (
    <div className="split">
      <article className="stack">
        <p className="mono small muted">C-{String(c.id).padStart(6, '0')} · on {refNo(c.itemType, c.itemId)}</p>
        <div className="row"><Stamp tone="info">{c.iAmClaimant ? 'Sent by you' : 'Received'}</Stamp><Stamp tone={TONE[c.status]} big>{c.status}</Stamp></div>
        <h1>{c.itemTitle}</h1>
        <p className="muted">Sent {formatDate(c.createdAt)}{c.claimantFirstName ? ` by ${c.claimantFirstName}` : ''}</p>
        <FormAlert error={error} />
        <div className="sheet">
          <h2>Message</h2>
          <p className="prewrap">{c.message}</p>
          {c.verificationQuestion ? <><h3>Answer to “{c.verificationQuestion}”</h3><p className="prewrap">{c.verificationAnswer ?? 'No answer given.'}</p></> : null}
          {c.responseNote ? <><h3>Reply from the reporter</h3><p className="prewrap">{c.responseNote}</p></> : null}
        </div>
        {c.claimantHistory ? <History h={c.claimantHistory} /> : null}
        <p><Link to={reportPath(c.itemType, c.itemId)}>Open the report</Link></p>
      </article>

      <aside className="stack">
        {!c.iAmClaimant && c.status === 'Pending' ? (
          <div className="sheet stack">
            <h2>Your decision</h2>
            <p className="small">Compare what they wrote with the detail you kept private. Accept only if you are reasonably sure. Accepting shows them your contact details and shows you theirs.</p>
            <TextArea id="note" label="Note to them (optional)" maxLength={500} value={note} onChange={(e) => setNote(e.target.value)} />
            <div className="row">
              <Button busy={busy} onClick={() => act(() => claimsApi.accept(id, note.trim() || undefined), 'Accept this claim and share contact details?')}><Icon name="check" size={18} />Accept</Button>
              <Button variant="outline" disabled={busy} onClick={() => act(() => claimsApi.reject(id, note.trim() || undefined))}><Icon name="cross" size={18} />Reject</Button>
            </div>
          </div>
        ) : null}
        {!c.iAmClaimant && c.status === 'Accepted' ? (
          <div className="sheet stack">
            <h2>Not working out?</h2>
            <p className="small">If they stopped replying or could not describe the item, release this claim. Your contact details stop being shared with them, and you can accept another claim.</p>
            <TextArea id="release-note" label="Note to them (optional)" maxLength={500} value={note} onChange={(e) => setNote(e.target.value)} />
            <div><Button variant="outline" busy={busy} onClick={() => act(() => claimsApi.release(id, note.trim() || undefined), 'Release this claim? They will no longer see your contact details.')}>Release this claim</Button></div>
          </div>
        ) : null}
        {c.iAmClaimant && (c.status === 'Pending' || c.status === 'Accepted') ? (
          <Button variant="plain" busy={busy} onClick={() => act(() => claimsApi.withdraw(id), 'Withdraw your claim?')}>Withdraw my claim</Button>
        ) : null}
        {c.status === 'Accepted' ? (
          contact.isLoading ? <Loading label="Loading contact details" /> : contact.error ? <ErrorBox error={contact.error} /> : contact.data ? (
            <div className="sheet stack">
              <h2>Contact details</h2>
              <Party label={c.iAmClaimant ? 'Reporter' : 'Claimant'} p={c.iAmClaimant ? contact.data.reportOwner : contact.data.claimant} />
              <Notice tone="warn" title="Before you meet">{contact.data.reminder}</Notice>
            </div>
          ) : null
        ) : null}
      </aside>
    </div>
  );
}

function History({ h }: { h: ClaimantHistory }) {
  const earlier = h.earlierOnThisReport;
  return (
    <div className="sheet stack">
      <h2>About this person</h2>
      {earlier.length > 0 ? (
        <Notice tone="warn" title="They have claimed this report before">
          <ul>
            {earlier.map((e) => <li key={e.id}>{formatDate(e.createdAt)}, {e.status.toLowerCase()}: {e.verificationAnswer ? `“${e.verificationAnswer}”` : 'no answer given'}</li>)}
          </ul>
          Be careful if the answers differ: they may be guessing.
        </Notice>
      ) : null}
      <dl className="fields">
        <dt>Member since</dt><dd>{formatDate(h.memberSince)}</dd>
        <dt>Claims made</dt><dd>{h.claimsMade} in total: {h.claimsAccepted} accepted, {h.claimsRejected} rejected</dd>
        {h.otherOpenClaims > 0 ? <><dt>Also claiming</dt><dd>{h.otherOpenClaims} other report{h.otherOpenClaims === 1 ? '' : 's'} right now</dd></> : null}
      </dl>
    </div>
  );
}

function Party({ label, p }: { label: string; p: ContactParty }) {
  return (
    <dl className="fields">
      <dt>{label}</dt><dd>{p.name}</dd>
      {p.email ? <><dt>Email</dt><dd><a href={`mailto:${p.email}`} className="row" style={{ gap: 6 }}><Icon name="mail" size={16} />{p.email}</a></dd></> : null}
      {p.phone ? <><dt>Phone</dt><dd><a href={`tel:${p.phone.replace(/[^+\d]/g, '')}`} className="row" style={{ gap: 6 }}><Icon name="phone" size={16} />{p.phone}</a></dd></> : null}
    </dl>
  );
}

export function ReportClaimsPage() {
  useTitle('Claims received');
  const { type, id } = useReportParams();
  const q = useQuery({ queryKey: ['report-claims', type, id], queryFn: () => reportsApi.claims(type, id) });
  return (
    <div className="stack" style={{ maxWidth: 820 }}>
      <BackLink to={reportPath(type, id)}>Back to the report</BackLink>
      <h1>Claims received</h1>
      {q.isLoading ? <Loading /> : q.error ? <ErrorBox error={q.error} /> : <ClaimLedger claims={q.data ?? []} />}
    </div>
  );
}

export function HistoryPage() {
  useTitle('Status history');
  const { type, id } = useReportParams();
  const q = useQuery({ queryKey: ['report-history', type, id], queryFn: () => reportsApi.history(type, id) });
  return (
    <div className="stack page-narrow">
      <BackLink to={reportPath(type, id)}>Back to the report</BackLink>
      <h1>Status history</h1>
      {q.isLoading ? <Loading /> : q.error ? <ErrorBox error={q.error} /> : !q.data?.length ? <Empty>No entries.</Empty> : (
        <ul className="ledger">
          {q.data.map((h, i) => (
            <li key={i}>
              <span className="ledger-ref">{formatDate(h.changedAt)}</span>
              <span>{h.note ?? ''} <span className="small muted">· {h.changedByOwner ? 'by you' : 'by FindBack or a moderator'}</span></span>
              <StatusStamp status={h.toStatus} />
            </li>
          ))}
        </ul>
      )}
    </div>
  );
}

const REASONS: { value: FlagReason; label: string }[] = [
  { value: 'Inaccurate', label: 'Wrong or misleading' },
  { value: 'Fraudulent', label: 'Looks like a scam' },
  { value: 'Offensive', label: 'Offensive' },
  { value: 'UnsafeImage', label: 'Photo shows personal information' },
  { value: 'Other', label: 'Something else' },
];

export function FlagPage() {
  useTitle('Report a problem');
  const { type, id } = useReportParams();
  const [done, setDone] = useState(false);
  const [error, setError] = useState<unknown>(null);
  const [reason, setReason] = useState<FlagReason>('Inaccurate');
  const { register, handleSubmit, formState: { errors, isSubmitting } } = useForm<z.infer<typeof flagSchema>>({ resolver: zodResolver(flagSchema), defaultValues: { reason: 'Inaccurate' } });
  const submit = handleSubmit(async (v) => {
    setError(null);
    try {
      await flagsApi.create(type, id, reason, v.details.trim());
      setDone(true);
    } catch (e) {
      setError(e);
    }
  });
  if (done) return <div className="page-narrow stack"><Notice tone="ok" title="Sent to the moderators">Thank you. The reporter is not told who flagged the listing.</Notice><p><Link to={reportPath(type, id)}>Back to the report</Link></p></div>;
  return (
    <form className="page-narrow stack" onSubmit={submit} noValidate>
      <BackLink to={reportPath(type, id)}>Back to the report</BackLink>
      <h1>Report a problem with this listing</h1>
      <FormAlert error={error} />
      <Choices<FlagReason> legend="What is wrong" name="reason" value={reason} options={REASONS} onChange={setReason} />
      <input type="hidden" {...register('reason')} value={reason} />
      <TextArea id="details" label="Details" maxLength={500} error={errors.details?.message} {...register('details')} />
      <Button type="submit" busy={isSubmitting}>Send to moderators</Button>
    </form>
  );
}
