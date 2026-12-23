import { useEffect, useState, type FormEvent, type ReactNode } from 'react';
import { firebaseErrorText } from '@shared/firebase-config';
import type { ReportStatus } from '@shared/api-types';
import { ApiError, fetchImageUrl } from './api';
import { setTheme, useTheme } from './theme';

export function formatDate(value: string | null | undefined): string {
  if (!value) return '—';
  const d = value.length === 10 ? new Date(`${value}T00:00:00`) : new Date(value);
  return Number.isNaN(d.getTime()) ? value : d.toLocaleDateString(undefined, { year: 'numeric', month: 'short', day: 'numeric' });
}

export function formatDateTime(value: string | null | undefined): string {
  if (!value) return '—';
  const d = new Date(value.endsWith('Z') || value.includes('+') ? value : `${value}Z`);
  return Number.isNaN(d.getTime()) ? value : d.toLocaleString();
}

export function errorMessage(err: unknown): string {
  const code = typeof err === 'object' && err !== null ? (err as { code?: unknown }).code : undefined;
  if (typeof code === 'string' && code.startsWith('auth/')) return firebaseErrorText(code);
  if (err instanceof ApiError) {
    const fields = err.fieldErrors;
    return fields.length ? `${err.message} ${fields.join(' ')}` : err.message;
  }
  return 'Something went wrong. Please try again.';
}

export function ErrorBanner({ error }: { error: unknown }) {
  if (!error) return null;
  return (
    <div className="banner banner-error" role="alert">
      {errorMessage(error)}
    </div>
  );
}

export function Loading({ label = 'Loading…' }: { label?: string }) {
  return (
    <div className="loading" role="status" aria-live="polite">
      <span className="spinner" aria-hidden="true" />
      {label}
    </div>
  );
}

export function Empty({ children }: { children: ReactNode }) {
  return <div className="empty">{children}</div>;
}

const statusTone: Record<string, string> = {
  Active: 'tone-ok', Matched: 'tone-info', Claimed: 'tone-info', Recovered: 'tone-muted', Withdrawn: 'tone-muted', Removed: 'tone-bad',
  Pending: 'tone-warn', Upheld: 'tone-bad', Dismissed: 'tone-muted', Failed: 'tone-bad', Succeeded: 'tone-ok', Running: 'tone-info',
  Accepted: 'tone-ok', Rejected: 'tone-muted', Cancelled: 'tone-muted', Fraudulent: 'tone-bad', Reported: 'tone-warn',
  Deactivated: 'tone-bad', PendingVerification: 'tone-warn', Deleted: 'tone-muted',
};

export function Badge({ value }: { value: ReportStatus | string }) {
  return <span className={`badge ${statusTone[value] ?? 'tone-muted'}`}>{value.replace(/([a-z])([A-Z])/g, '$1 $2')}</span>;
}

export function Pager({ page, totalPages, onChange }: { page: number; totalPages: number; onChange: (p: number) => void }) {
  if (totalPages <= 1) return null;
  return (
    <nav className="pager" aria-label="Pagination">
      <button className="btn btn-ghost" disabled={page <= 1} onClick={() => onChange(page - 1)}>
        Previous
      </button>
      <span>
        Page {page} of {totalPages}
      </span>
      <button className="btn btn-ghost" disabled={page >= totalPages} onClick={() => onChange(page + 1)}>
        Next
      </button>
    </nav>
  );
}

/** Loads an access-controlled image with the bearer token. */
export function AuthImage({ path, alt }: { path: string; alt: string }) {
  const [url, setUrl] = useState<string | null>(null);
  const [failed, setFailed] = useState(false);
  useEffect(() => {
    let revoked = false;
    let objectUrl: string | null = null;
    fetchImageUrl(path)
      .then((u) => {
        objectUrl = u;
        if (!revoked) setUrl(u);
      })
      .catch(() => setFailed(true));
    return () => {
      revoked = true;
      if (objectUrl) URL.revokeObjectURL(objectUrl);
    };
  }, [path]);
  if (failed) return <div className="thumb thumb-missing">Image unavailable</div>;
  if (!url) return <div className="thumb thumb-loading" aria-label="Loading image" />;
  return <img className="thumb" src={url} alt={alt} />;
}

/** Inline form asking for a reason before a moderation action (reasons are recorded in the audit trail). */
export function ReasonForm({
  label, submitLabel, danger, onSubmit, onCancel, busy,
}: {
  label: string;
  submitLabel: string;
  danger?: boolean;
  busy?: boolean;
  onSubmit: (reason: string) => void;
  onCancel: () => void;
}) {
  const [reason, setReason] = useState('');
  const submit = (e: FormEvent) => {
    e.preventDefault();
    if (reason.trim().length >= 3) onSubmit(reason.trim());
  };
  return (
    <form className="reason-form" onSubmit={submit}>
      <label>
        {label}
        <textarea value={reason} onChange={(e) => setReason(e.target.value)} maxLength={300} rows={2} required minLength={3} autoFocus />
      </label>
      <div className="row">
        <button type="submit" className={`btn ${danger ? 'btn-danger' : 'btn-primary'}`} disabled={busy || reason.trim().length < 3}>
          {busy ? 'Saving…' : submitLabel}
        </button>
        <button type="button" className="btn btn-ghost" onClick={onCancel}>
          Cancel
        </button>
      </div>
    </form>
  );
}

const THEME_ICONS = {
  sun: 'M12 16a4 4 0 1 0 0-8 4 4 0 0 0 0 8zM12 2.5v2.5M12 19v2.5M2.5 12H5M19 12h2.5M5.3 5.3l1.8 1.8M16.9 16.9l1.8 1.8M5.3 18.7l1.8-1.8M16.9 7.1l1.8-1.8',
  moon: 'M19.5 14.5A8 8 0 0 1 9.5 4.5a8 8 0 1 0 10 10z',
};

/** Light/dark switch (same icons as the web app's masthead button). */
export function ThemeToggle({ className = '' }: { className?: string }) {
  const theme = useTheme();
  const next = theme === 'dark' ? 'light' : 'dark';
  const label = next === 'dark' ? 'Switch to dark mode' : 'Switch to light mode';
  return (
    <button type="button" className={`btn btn-ghost theme-toggle ${className}`.trim()} data-theme-toggle aria-label={label} title={label} onClick={() => setTheme(next)}>
      <svg width={20} height={20} viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth={1.75} strokeLinecap="square" aria-hidden="true">
        <path d={THEME_ICONS[next === 'dark' ? 'moon' : 'sun']} />
      </svg>
    </button>
  );
}
