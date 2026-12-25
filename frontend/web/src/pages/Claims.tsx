import { useState } from 'react';
import { Link, useNavigate, useParams, useSearchParams } from 'react-router-dom';
import { Controller, useForm } from 'react-hook-form';
import { zodResolver } from '@hookform/resolvers/zod';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import type { z } from 'zod';
import type { ClaimantHistory, ContactMethod, ContactParty, FlagReason, NumberCheck, ReportDetail } from '@shared/api-types';

import { claimsApi, flagsApi, reportsApi } from '../lib/endpoints';
import { useAuth } from '../lib/auth';
import { CONTACT_OPTIONS, formatDate, formatTime } from '../lib/format';
import { claimSchema, flagSchema } from '../lib/validation';
import { BackLink, Button, Choices, Empty, ErrorBox, FormAlert, Loading, Notice, Stamp, StatusStamp, TextArea, TextInput, refNo, reportPath, useTitle } from '../components/ui';
import { ClaimLedger } from './Desk';
import { useReportParams } from './ReportDetail';
import { Icon } from '../components/Icon';

export function ClaimFormPage() {
  const { type, id } = useReportParams();
  const report = useQuery({ queryKey: ['report', type, id], queryFn: () => reportsApi.get(type, id) });
  useTitle(type === 'Found' ? 'Claim an item' : 'Contact the owner');
  if (report.isLoading) return <Loading />;
  if (report.error || !report.data) return <ErrorBox error={report.error} />;
  return <ClaimForm r={report.data} />;
}

function ClaimForm({ r }: { r: ReportDetail }) {
  const { type, id } = r;
  const [params] = useSearchParams();
  const matchId = params.get('match') ? Number(params.get('match')) : null;
  const navigate = useNavigate();
  const qc = useQueryClient();
  const [error, setError] = useState<unknown>(null);
  const { register, control, handleSubmit, watch, formState: { errors, isSubmitting } } = useForm<z.infer<typeof claimSchema>>({
    resolver: zodResolver(claimSchema),
    defaultValues: { message: '', answers: r.questions.map(() => ''), number: '', contactMethod: 'InApp' },
  });

  const submit = handleSubmit(async (v) => {
    setError(null);
    try {
      const c = await claimsApi.create({ itemType: type, itemId: id, matchId, message: v.message, answers: v.answers, number: v.number || null, contactMethod: v.contactMethod });
      void qc.invalidateQueries({ queryKey: ['dashboard'] });
      void qc.invalidateQueries({ queryKey: ['report', type, id] });
      navigate(`/claims/${c.id}`, { replace: true });
    } catch (e) {
      setError(e);
    }
  });

  return (
    <form className="stack page-narrow" onSubmit={submit} noValidate>
      <BackLink to={reportPath(type, id)}>{r.title}</BackLink>
      <h1>{type === 'Found' ? 'Claim this item' : 'Tell the owner you may have found it'}</h1>
      <Notice>
        {type === 'Found'
          ? 'Describe the item in your own words and include things that are not on the listing: contents, damage, marks. The finder compares your answers with the item.'
          : 'Say what you found, when and where, so the owner can judge whether it is theirs.'}
      </Notice>
      <FormAlert error={error} />
      <TextArea id="message" label="Your message" maxLength={1000} hint="Leave out passwords, PINs and full card or document numbers." error={errors.message?.message} {...register('message')} />
      {r.questions.map((question, i) => (
        <TextArea key={question} id={`answers-${i}`} label={`The finder asks: ${question}`} maxLength={500} rows={2} error={errors.answers?.[i]?.message} {...register(`answers.${i}`)} />
      ))}
      {r.asksForNumber ? (
        <TextInput id="number" label="Serial, IMEI or document number" optional className="mono" autoComplete="off" spellCheck={false} maxLength={80} error={errors.number?.message}
          hint="It is the strongest proof that the item is yours. We compare it with the finder's and do not keep it; the finder sees only whether it matches. For a bank card use only the last 4 digits." {...register('number')} />
      ) : null}
      <Controller control={control} name="contactMethod" render={({ field }) => (
        <Choices legend="If your claim is accepted, share my" name="contact" value={field.value} onChange={field.onChange} options={CONTACT_OPTIONS} />
      )} />
      <PhoneHint method={watch('contactMethod')} />
      <p className="small muted">FindBack does not check ownership. If a claim is not accepted, you can try only once more, a day later.</p>
      <Button type="submit" busy={isSubmitting}>Send</Button>
    </form>
  );
}

/** Choosing "phone" does nothing until the number is verified, so say so where the choice is made. */
export function PhoneHint({ method }: { method: ContactMethod }) {
  const { user } = useAuth();
  if (!user || user.phoneVerified || (method !== 'Phone' && method !== 'EmailOrPhone')) return null;
  return <Notice tone="warn">Your phone number is not verified yet, so it will not be shared. <Link to="/account">Verify it on your account page</Link>.</Notice>;
}

const TONE = { Pending: 'warn', Accepted: 'found', Rejected: 'lost', Withdrawn: 'muted', Cancelled: 'muted' } as const;

const NUMBER_CHECK: Record<Exclude<NumberCheck, 'NotAsked'>, { tone: 'ok' | 'warn' | 'bad' | 'info'; text: string }> = {
  Match: { tone: 'ok', text: 'The serial or document number they gave matches the one you recorded. This is strong evidence.' },
  NoMatch: { tone: 'bad', text: 'The serial or document number they gave is different from the one you recorded. Check the number on the item before you accept.' },
  NotGiven: { tone: 'warn', text: 'We asked for the serial or document number, but they did not give one.' },
  NothingToCompare: { tone: 'info', text: 'They gave a serial or document number, but your report has none to compare it with. Ask them for it in person.' },
};

export function ClaimDetailPage() {
  const id = Number(useParams().id);
  useTitle('Claim');
  const qc = useQueryClient();
  const claim = useQuery({ queryKey: ['claim', id], queryFn: () => claimsApi.get(id) });
  const contact = useQuery({ queryKey: ['claim-contact', id], queryFn: () => claimsApi.contact(id), enabled: claim.data?.status === 'Accepted' });
  const [note, setNote] = useState('');
  const [marks, setMarks] = useState<Record<number, boolean>>({});
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<unknown>(null);

  if (claim.isLoading) return <Loading />;
  if (claim.error || !claim.data) return <ErrorBox error={claim.error} />;
  const c = claim.data;
  const deciding = !c.iAmClaimant && c.status === 'Pending';
  const answerMatches = c.answers.map((a, i) => marks[i] ?? a.matches);
  const allMatch = answerMatches.every((m) => m === true);

  const act = async (fn: () => Promise<unknown>, confirm?: string) => {
    if (confirm && !window.confirm(confirm)) return;
    setBusy(true);
    setError(null);
    try {
      await fn();
      await claim.refetch();
      void qc.invalidateQueries({ queryKey: ['dashboard'] });
      void qc.invalidateQueries({ queryKey: ['report', c.itemType, c.itemId] });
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
        <FormAlert error={error} kept={false} />
        {c.handedOverAt ? <Notice tone="ok" title="Handed over">The hand-over was confirmed with the code on {formatDate(c.handedOverAt)}.</Notice> : null}
        <div className="sheet">
          <h2>Message</h2>
          <p className="prewrap">{c.message}</p>
          {c.responseNote ? <><h3>Reply from the reporter</h3><p className="prewrap">{c.responseNote}</p></> : null}
        </div>
        {c.answers.length > 0 ? (
          <div className="sheet stack">
            <h2>{c.iAmClaimant ? 'Your answers' : 'Their answers to your questions'}</h2>
            {deciding ? <p className="small">Compare each answer with the item in front of you.</p> : null}
            {c.answers.map((a, i) => (
              <div key={a.question} className="answer">
                <h3>{a.question}</h3>
                <p className="prewrap">{a.answer}</p>
                {deciding ? (
                  <Choices legend="Does this fit the item?" name={`match-${i}`} value={answerMatches[i] === null ? undefined : answerMatches[i] ? 'yes' : 'no'}
                    options={[{ value: 'yes', label: 'Matches' }, { value: 'no', label: 'Does not match' }]} onChange={(v) => setMarks({ ...marks, [i]: v === 'yes' })} />
                ) : a.matches !== null ? <Stamp tone={a.matches ? 'found' : 'lost'}>{a.matches ? 'Matches' : 'Does not match'}</Stamp> : null}
              </div>
            ))}
          </div>
        ) : null}
        {c.numberCheck && c.numberCheck !== 'NotAsked' ? <Notice tone={NUMBER_CHECK[c.numberCheck].tone}>{NUMBER_CHECK[c.numberCheck].text}</Notice> : null}
        {c.claimantHistory ? <History h={c.claimantHistory} /> : null}
        {c.status !== 'Pending' ? <Messages claimId={id} open={c.status === 'Accepted'} /> : null}
        <p><Link to={reportPath(c.itemType, c.itemId)}>Open the report</Link></p>
      </article>

      <aside className="stack">
        {deciding ? (
          <div className="sheet stack">
            <h2>Your decision</h2>
            <p className="small">Accept only if you are reasonably sure. You can then write to each other here, and each sees the contact details the other chose to share.</p>
            <TextArea id="note" label="Note to them (optional)" maxLength={500} value={note} onChange={(e) => setNote(e.target.value)} />
            <div className="row">
              <Button busy={busy} disabled={!allMatch} onClick={() => act(() => claimsApi.accept(id, answerMatches, note.trim() || undefined),
                c.numberCheck === 'NoMatch' ? 'The number they gave does NOT match the one you recorded. Accept this claim anyway?' : 'Accept this claim?')}><Icon name="check" size={18} />Accept</Button>
              <Button variant="outline" disabled={busy} onClick={() => act(() => claimsApi.reject(id, answerMatches, note.trim() || undefined))}><Icon name="cross" size={18} />Reject</Button>
            </div>
            {!allMatch ? <p className="small muted">To accept, mark every answer as matching.</p> : null}
            <p className="small muted">In your note, do not say which answer was wrong: they can try once more.</p>
          </div>
        ) : null}
        {c.showsHandoverCode ? <ShowCode claimId={id} /> : null}
        {c.entersHandoverCode ? <EnterCode claimId={id} onDone={() => act(async () => undefined)} /> : null}
        {c.status === 'Accepted' ? (
          contact.isLoading ? <Loading label="Loading contact details" /> : contact.error ? <ErrorBox error={contact.error} /> : contact.data ? (
            <div className="sheet stack">
              <h2>Contact details</h2>
              <Party label={c.iAmClaimant ? 'Reporter' : 'Claimant'} p={c.iAmClaimant ? contact.data.reportOwner : contact.data.claimant} />
              <Notice tone="warn" title="Before you meet">{contact.data.reminder}</Notice>
            </div>
          ) : null
        ) : null}
        {!c.iAmClaimant && c.status === 'Accepted' && !c.handedOverAt ? (
          <div className="sheet stack">
            <h2>Not working out?</h2>
            <p className="small">If they stopped replying or could not describe the item, release this claim. You are then no longer in contact, and you can accept another claim.</p>
            <TextArea id="release-note" label="Note to them (optional)" maxLength={500} value={note} onChange={(e) => setNote(e.target.value)} />
            <div><Button variant="outline" busy={busy} onClick={() => act(() => claimsApi.release(id, note.trim() || undefined), 'Release this claim? You will no longer be in contact.')}>Release this claim</Button></div>
          </div>
        ) : null}
        {c.iAmClaimant && (c.status === 'Pending' || c.status === 'Accepted') && !c.handedOverAt ? (
          <Button variant="plain" busy={busy} onClick={() => act(() => claimsApi.withdraw(id), 'Withdraw your claim?')}>Withdraw my claim</Button>
        ) : null}
        <ReportClaim claimId={id} done={c.reportedByMe} onDone={() => void claim.refetch()} />
      </aside>
    </div>
  );
}

/** The person who receives the item shows this code when they meet. */
function ShowCode({ claimId }: { claimId: number }) {
  const code = useMutation({ mutationFn: () => claimsApi.handoverCode(claimId) });
  return (
    <div className="sheet stack">
      <h2>Hand-over code</h2>
      <p className="small">Meet, check that the item is yours, then show this code. The other person enters it and gives you the item, which proves that the item went to the right person. Do not send it in advance.</p>
      <FormAlert error={code.error} kept={false} />
      {code.data ? (
        <>
          <p className="mono handover-code" aria-label={`Code ${code.data.code.split('').join(' ')}`}>{code.data.code}</p>
          <p className="small muted">Works once, until {formatTime(code.data.expiresAt)}.</p>
        </>
      ) : null}
      <div><Button variant={code.data ? 'plain' : 'solid'} busy={code.isPending} onClick={() => code.mutate()}>{code.data ? 'New code' : 'Show my code'}</Button></div>
    </div>
  );
}

/** The person who hands the item over enters the other one's code. */
function EnterCode({ claimId, onDone }: { claimId: number; onDone: () => void }) {
  const [code, setCode] = useState('');
  const enter = useMutation({ mutationFn: () => claimsApi.handover(claimId, code.trim()), onSuccess: onDone });
  return (
    <form className="sheet stack" onSubmit={(e) => { e.preventDefault(); enter.mutate(); }}>
      <h2>Handing it over</h2>
      <p className="small">When you meet, let them check the item, then ask for the 6-digit code on their claim page and enter it here before you let go of the item. No code, no hand-over.</p>
      <TextInput id="handover-code" label="Their code" inputMode="numeric" autoComplete="off" maxLength={6} className="mono code-input" value={code} onChange={(e) => setCode(e.target.value.replace(/\D/g, ''))} />
      <FormAlert error={enter.error} />
      <div><Button type="submit" busy={enter.isPending} disabled={code.length !== 6}>Confirm the hand-over</Button></div>
    </form>
  );
}

function Messages({ claimId, open }: { claimId: number; open: boolean }) {
  const [body, setBody] = useState('');
  const list = useQuery({ queryKey: ['claim-messages', claimId], queryFn: () => claimsApi.messages(claimId), refetchInterval: open ? 15_000 : false });
  const send = useMutation({ mutationFn: () => claimsApi.sendMessage(claimId, body.trim()), onSuccess: () => { setBody(''); void list.refetch(); } });
  if (!open && !list.data?.length) return null;
  return (
    <section className="sheet stack" aria-labelledby="messages-title">
      <h2 id="messages-title">Messages</h2>
      {open ? <p className="small muted">Only the two of you can read this. If one of you reports a problem with this claim, moderators can read it too.</p> : null}
      {list.error ? <ErrorBox error={list.error} /> : (
        <ol className="messages" aria-live="polite">
          {(list.data ?? []).map((m) => (
            <li key={m.id} className={m.mine ? 'is-mine' : undefined}>
              <p className="prewrap">{m.body}</p>
              <span className="small muted">{m.mine ? 'You' : 'They'}, {formatDate(m.createdAt)} {formatTime(m.createdAt)}</span>
            </li>
          ))}
        </ol>
      )}
      {open ? (
        <form className="stack" onSubmit={(e) => { e.preventDefault(); if (body.trim()) send.mutate(); }}>
          <TextArea id="message-body" label="Write a message" rows={3} maxLength={1000} value={body} onChange={(e) => setBody(e.target.value)} />
          <FormAlert error={send.error} />
          <div><Button type="submit" busy={send.isPending} disabled={!body.trim()}>Send message</Button></div>
        </form>
      ) : null}
    </section>
  );
}

function ReportClaim({ claimId, done, onDone }: { claimId: number; done: boolean; onDone: () => void }) {
  const [open, setOpen] = useState(false);
  const [reason, setReason] = useState('');
  const send = useMutation({ mutationFn: () => claimsApi.report(claimId, reason.trim()), onSuccess: onDone });
  if (done) return <Notice tone="ok">You asked the moderators to look at this claim.</Notice>;
  if (!open) return <Button variant="plain" onClick={() => setOpen(true)}><Icon name="flag" size={16} />Report this claim</Button>;
  return (
    <form className="sheet stack" onSubmit={(e) => { e.preventDefault(); send.mutate(); }}>
      <h2>Report this claim</h2>
      <p className="small">For example if they ask for money, refuse to meet, or seem to be guessing. Moderators will see the claim and your messages. The other person is not told.</p>
      <TextArea id="report-reason" label="What happened" maxLength={500} value={reason} onChange={(e) => setReason(e.target.value)} />
      <FormAlert error={send.error} />
      <div className="row"><Button type="submit" busy={send.isPending} disabled={reason.trim().length < 5}>Send to moderators</Button><Button type="button" variant="plain" onClick={() => setOpen(false)}>Cancel</Button></div>
    </form>
  );
}

function History({ h }: { h: ClaimantHistory }) {
  const earlier = h.earlierOnThisReport;
  return (
    <div className="sheet stack">
      <h2>About this person</h2>
      {h.claimsFraudulent > 0 ? <Notice tone="bad" title="Be careful">Moderators marked {h.claimsFraudulent} earlier claim{h.claimsFraudulent === 1 ? '' : 's'} of this person as fraudulent.</Notice> : null}
      {earlier.length > 0 ? (
        <Notice tone="warn" title="They have claimed this report before">
          <ul>
            {earlier.map((e) => <li key={e.id}>{formatDate(e.createdAt)}, {e.status.toLowerCase()}: {e.answers.length ? e.answers.map((a) => `“${a.answer}”`).join(', ') : 'no answers'}</li>)}
          </ul>
          Be careful if the answers differ: they may be guessing.
        </Notice>
      ) : null}
      <dl className="fields">
        <dt>Member since</dt><dd>{formatDate(h.memberSince)}</dd>
        <dt>Phone number</dt><dd>{h.phoneVerified ? 'Verified' : 'Not verified'}</dd>
        <dt>Claims made</dt><dd>{h.claimsMade} in total: {h.claimsAccepted} accepted, {h.claimsRejected} rejected</dd>
        {h.handoversConfirmed > 0 ? <><dt>Hand-overs</dt><dd>{h.handoversConfirmed} confirmed with a code</dd></> : null}
        {h.otherOpenClaims > 0 ? <><dt>Also claiming</dt><dd>{h.otherOpenClaims} other report{h.otherOpenClaims === 1 ? '' : 's'} right now</dd></> : null}
      </dl>
    </div>
  );
}

function Party({ label, p }: { label: string; p: ContactParty }) {
  return (
    <dl className="fields">
      <dt>{label}</dt><dd>{p.name}</dd>
      {!p.email && !p.phone ? <><dt>Shares</dt><dd>No email or phone. Write to them in the messages here.</dd></> : null}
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
