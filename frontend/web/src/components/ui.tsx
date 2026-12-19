import { useEffect, useState, type ButtonHTMLAttributes, type InputHTMLAttributes, type ReactNode, type SelectHTMLAttributes, type TextareaHTMLAttributes } from 'react';
import { Link } from 'react-router-dom';
import type { ItemType, ReportStatus, ReportSummary } from '@shared/api-types';
import { API_BASE_URL, errorKind, errorText, imageObjectUrl, type ErrorKind } from '../lib/api';
import { formatDate, statusLabel } from '../lib/format';
import { Icon } from './Icon';

/** Register-style reference number shown on every report, e.g. L-000042 / F-000017. */
export const refNo = (type: ItemType, id: number) => `${type === 'Lost' ? 'L' : 'F'}-${String(id).padStart(6, '0')}`;

export const reportPath = (type: ItemType, id: number) => `/r/${type.toLowerCase()}/${id}`;

export function Stamp({ children, tone = 'muted', big }: { children: ReactNode; tone?: 'lost' | 'found' | 'info' | 'muted' | 'warn'; big?: boolean }) {
  return <span className={`stamp stamp-${tone}${big ? ' stamp-big' : ''}`}>{children}</span>;
}

export function TypeStamp({ type, big }: { type: ItemType; big?: boolean }) {
  return <Stamp tone={type === 'Lost' ? 'lost' : 'found'} big={big}>{type === 'Lost' ? 'Lost' : 'Found'}</Stamp>;
}

export function StatusStamp({ status }: { status: ReportStatus }) {
  const tone = status === 'Active' ? 'muted' : status === 'Removed' ? 'lost' : status === 'Recovered' ? 'found' : 'info';
  return <Stamp tone={tone}>{statusLabel[status]}</Stamp>;
}

export function Spinner() {
  return <span className="spin" aria-hidden="true" />;
}

export function Button({ busy, children, variant = 'solid', ...rest }: ButtonHTMLAttributes<HTMLButtonElement> & { busy?: boolean; variant?: 'solid' | 'outline' | 'plain' | 'danger' | 'lost' | 'found' }) {
  const cls = variant === 'solid' ? 'btn' : `btn btn-${variant}`;
  return (
    <button className={cls} disabled={busy || rest.disabled} aria-busy={busy || undefined} {...rest}>
      {busy ? <Spinner /> : null}
      {children}
    </button>
  );
}

export function Field({ label, hint, error, helps, optional, htmlFor, children }: { label: string; hint?: string; error?: string; helps?: boolean; optional?: boolean; htmlFor: string; children: ReactNode }) {
  return (
    <div className="field">
      <label htmlFor={htmlFor}>
        {label}
        {optional ? <span className="opt"> (optional)</span> : null}
        {helps ? <span className="helps">helps matching</span> : null}
      </label>
      {hint ? <span className="hint" id={`${htmlFor}-hint`}>{hint}</span> : null}
      {children}
      {error ? <span className="error" id={`${htmlFor}-err`} role="alert"><Icon name="cross" size={14} />{error}</span> : null}
    </div>
  );
}

/** aria-describedby for a field: the error first (read first), then the hint, which now stays visible. */
const describedBy = (id: string, hint?: string, error?: string) => [error ? `${id}-err` : '', hint ? `${id}-hint` : ''].filter(Boolean).join(' ') || undefined;

type FieldBase = { id: string; label: string; hint?: string; error?: string; helps?: boolean; optional?: boolean };

export function TextInput({ id, label, hint, error, helps, optional, ...rest }: FieldBase & InputHTMLAttributes<HTMLInputElement>) {
  return (
    <Field label={label} hint={hint} error={error} helps={helps} optional={optional} htmlFor={id}>
      <input id={id} aria-invalid={error ? true : undefined} aria-describedby={describedBy(id, hint, error)} {...rest} />
    </Field>
  );
}

export function TextArea({ id, label, hint, error, helps, optional, ...rest }: FieldBase & TextareaHTMLAttributes<HTMLTextAreaElement>) {
  return (
    <Field label={label} hint={hint} error={error} helps={helps} optional={optional} htmlFor={id}>
      <textarea id={id} aria-invalid={error ? true : undefined} aria-describedby={describedBy(id, hint, error)} {...rest} />
    </Field>
  );
}

export function Select({ id, label, hint, error, helps, optional, children, ...rest }: FieldBase & SelectHTMLAttributes<HTMLSelectElement>) {
  return (
    <Field label={label} hint={hint} error={error} helps={helps} optional={optional} htmlFor={id}>
      <select id={id} aria-invalid={error ? true : undefined} aria-describedby={describedBy(id, hint, error)} {...rest}>{children}</select>
    </Field>
  );
}

/** Radio group rendered as ledger-style choice chips. */
export function Choices<V extends string>({ legend, name, value, options, onChange, optional }: { legend: string; name: string; value: V | undefined; options: { value: V; label: string }[]; onChange: (v: V) => void; optional?: boolean }) {
  return (
    <fieldset className="choices-set">
      <legend>{legend}{optional ? <span className="opt"> (optional)</span> : null}</legend>
      <div className="choices">
        {options.map((o) => (
          <label key={o.value} className="choice">
            <input type="radio" name={name} value={o.value} checked={value === o.value} onChange={() => onChange(o.value)} />
            <span>{o.label}</span>
          </label>
        ))}
      </div>
    </fieldset>
  );
}

/** Hidden field that people never see or fill; automated form-fillers usually do. Sent to the API as X-FindBack-Hp. */
export function Honeypot({ value, onChange }: { value: string; onChange: (v: string) => void }) {
  return (
    <div className="hp" aria-hidden="true">
      {/* Deliberately not called "website" or "url": browsers and password managers autofill such fields, and a filled
          honeypot makes the server refuse a real person with "the security check did not complete". */}
      <label htmlFor="fb-hp-check">Leave this empty</label>
      <input id="fb-hp-check" name="fb_hp_check" type="text" tabIndex={-1} autoComplete="off" data-lpignore="true" data-1p-ignore="true" data-form-type="other" value={value} onChange={(e) => onChange(e.target.value)} />
    </div>
  );
}

export function Notice({ tone = 'info', title, children }: { tone?: 'info' | 'warn' | 'bad' | 'ok'; title?: string; children: ReactNode }) {
  return (
    <div className={`notice${tone === 'info' ? '' : ` notice-${tone}`}`} role={tone === 'bad' ? 'alert' : undefined}>
      {title ? <strong>{title}</strong> : null}
      {children}
    </div>
  );
}

const ALERT_TITLE: Record<ErrorKind, string> = {
  network: 'FindBack could not be reached',
  server: 'FindBack had a problem on its side',
  validation: 'Some answers need a change',
  rate_limited: 'Too many attempts for now',
  bot_check: 'The automatic security check did not finish',
  conflict: 'That cannot be done as it stands',
  session: 'Please sign in again',
  forbidden: 'Not allowed',
  not_found: 'Not found',
  other: 'That did not work',
};

/** Kinds whose body would only repeat the title get their own sentence instead. */
const ALERT_BODY: Partial<Record<ErrorKind, string>> = {
  network: 'The request did not reach FindBack, so nothing was sent or saved.',
  server: 'Nothing you entered was wrong, and nothing was lost. Please try again in a moment.',
};

const ALERT_ADVICE: Partial<Record<ErrorKind, string>> = {
  network: 'Check that you are online. If you are, FindBack may be restarting: wait a few seconds and try again.',
  bot_check: 'Try again. If it keeps failing, reload the page, or pause browser extensions that fill in forms for you.',
  validation: 'The fields that need attention are marked below.',
};

/** Development-only pointer for the most common local failure: the API is not running, or the page is on another address. */
function DevNetworkHint() {
  if (!import.meta.env.DEV) return null;
  return (
    <p className="small dev-hint">
      <strong>Development:</strong> this page talks to the API at <code>{API_BASE_URL}</code>. Start it from the <code>backend</code> folder with{' '}
      <code>dotnet run --project src/FindBack.Api --launch-profile sqlite</code> if there is no SQL Server, and open this page at{' '}
      <code>http://localhost:5174</code>: the API only accepts requests from that address.
    </p>
  );
}

/**
 * Explains a failed request in plain words, matched to what the person can do about it, and offers a retry where one
 * can help. `kept` reassures that the form still holds what they typed.
 */
export function FormAlert({ error, onRetry, retrying, kept = true }: { error: unknown; onRetry?: () => void; retrying?: boolean; kept?: boolean }) {
  if (!error) return null;
  const kind = errorKind(error);
  const canRetry = onRetry && (kind === 'network' || kind === 'server' || kind === 'bot_check' || kind === 'rate_limited' || kind === 'other');
  return (
    <div className="alert" role="alert" data-kind={kind}>
      <strong className="alert-title">{ALERT_TITLE[kind]}</strong>
      <p>{ALERT_BODY[kind] ?? errorText(error)}</p>
      {ALERT_ADVICE[kind] ? <p className="small">{ALERT_ADVICE[kind]}</p> : null}
      {kind === 'network' ? <DevNetworkHint /> : null}
      {kept && kind !== 'session' ? <p className="small alert-kept"><Icon name="check" size={14} />Everything you typed is still filled in.</p> : null}
      {canRetry ? <Button type="button" variant="outline" busy={retrying} onClick={onRetry}>Try again</Button> : null}
    </div>
  );
}

export function ErrorBox({ error, retry }: { error: unknown; retry?: () => void }) {
  if (!error) return null;
  return <FormAlert error={error} onRetry={retry} kept={false} />;
}

/** Numbered progress through a short multi-page flow (sign-up, confirm email, first report). */
export function Steps({ steps, current }: { steps: string[]; current: number }) {
  return (
    <ol className="steps-bar" aria-label={`Step ${current} of ${steps.length}`}>
      {steps.map((label, i) => {
        const n = i + 1;
        const state = n < current ? 'done' : n === current ? 'now' : 'next';
        return (
          <li key={label} className={`step-${state}`} aria-current={state === 'now' ? 'step' : undefined}>
            <span className="step-n" aria-hidden="true">{state === 'done' ? <Icon name="check" size={14} /> : n}</span>
            <span>{label}{state === 'done' ? <span className="sr-only"> (done)</span> : null}</span>
          </li>
        );
      })}
    </ol>
  );
}

export function Loading({ label = 'Loading' }: { label?: string }) {
  return <div className="loading" role="status"><Spinner />{label}…</div>;
}

export function Empty({ children }: { children: ReactNode }) {
  return <div className="empty">{children}</div>;
}

/** Report photo fetched with the bearer token (photos are never publicly served). */
export function Photo({ path, alt, className = 'thumb' }: { path: string | null; alt: string; className?: string }) {
  const [url, setUrl] = useState<string | null>(null);
  const [failed, setFailed] = useState(false);
  useEffect(() => {
    if (!path) return;
    let alive = true;
    let made: string | null = null;
    imageObjectUrl(path).then((u) => { made = u; if (alive) setUrl(u); }).catch(() => setFailed(true));
    return () => { alive = false; if (made) URL.revokeObjectURL(made); };
  }, [path]);
  if (!path || failed) return <div className={className} role="img" aria-label={`${alt}: no photo`}>No photo</div>;
  if (!url) return <div className={className} aria-hidden="true" />;
  return <img className={className} src={url} alt={alt} />;
}

export function TagCard({ item }: { item: ReportSummary }) {
  return (
    <Link to={reportPath(item.type, item.id)} className={`tag-card is-${item.type === 'Lost' ? 'lost' : 'found'}`}>
      <Photo path={item.thumbnailUrl} alt={item.title} />
      <div>
        <div className="row"><TypeStamp type={item.type} />{item.status !== 'Active' ? <StatusStamp status={item.status} /> : null}</div>
        <div className="tag-title">{item.title}</div>
        <div className="tag-meta">{item.categoryName}{item.placeName ? `, ${item.placeName}` : ''}</div>
        <div className="tag-ref"><span className={item.type === 'Lost' ? 'ref-lost' : 'ref-found'}>{refNo(item.type, item.id)}</span>, {item.type === 'Lost' ? 'lost' : 'found'} {formatDate(item.eventDate)}</div>
      </div>
    </Link>
  );
}

export function Pager({ page, pages, onPage }: { page: number; pages: number; onPage: (p: number) => void }) {
  if (pages <= 1) return null;
  return (
    <nav className="pager" aria-label="Pages">
      <Button variant="outline" disabled={page <= 1} onClick={() => onPage(page - 1)}>Previous</Button>
      <span className="mono">{page} / {pages}</span>
      <Button variant="outline" disabled={page >= pages} onClick={() => onPage(page + 1)}>Next</Button>
    </nav>
  );
}

export function BackLink({ to, children }: { to: string; children: ReactNode }) {
  return <p><Link to={to} className="row small" style={{ gap: 6 }}><Icon name="back" size={16} />{children}</Link></p>;
}

export function useTitle(title: string) {
  useEffect(() => {
    document.title = `${title} · FindBack`;
  }, [title]);
}
