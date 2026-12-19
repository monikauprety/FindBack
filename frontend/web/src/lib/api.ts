import type { AuthResult, ProblemDetails } from '@shared/api-types';
import { solveChallenge, type PowChallenge } from '@shared/pow';
import { firebaseErrorText } from '@shared/firebase-config';

export const API_BASE_URL = (import.meta.env.VITE_API_BASE_URL as string | undefined)?.replace(/\/$/, '') ?? 'http://localhost:5080';

export class ApiError extends Error {
  /** HTTP status, or 0 when the server could not be reached at all (offline, server stopped, CORS refusal). */
  readonly status: number;
  readonly code?: string;
  readonly fieldErrors: Record<string, string[]>;
  /** Seconds until a rate-limited request may be retried, when the server says so. */
  readonly retryAfterSeconds?: number;

  constructor(status: number, problem: ProblemDetails & { retryAfterSeconds?: number }) {
    super(problem.title ?? defaultMessage(status));
    this.status = status;
    this.code = problem.code;
    this.fieldErrors = problem.errors ?? {};
    this.retryAfterSeconds = typeof problem.retryAfterSeconds === 'number' && problem.retryAfterSeconds > 0 ? problem.retryAfterSeconds : undefined;
  }

  fieldError(field: string): string | undefined {
    const key = Object.keys(this.fieldErrors).find((k) => k.toLowerCase() === field.toLowerCase());
    return key ? this.fieldErrors[key]?.[0] : undefined;
  }
}

export function defaultMessage(status: number): string {
  if (status === 0) return 'FindBack could not be reached. Check your connection and try again.';
  if (status === 401) return 'Your session has ended. Please sign in again.';
  if (status === 403) return 'You are not allowed to do that.';
  if (status === 404) return 'That item is no longer available.';
  if (status === 429) return 'Too many attempts in a short time. Wait a minute and try again.';
  if (status >= 500) return 'FindBack had a problem on its side. Nothing you entered was wrong. Please try again in a moment.';
  return 'The request could not be completed.';
}

export type ErrorKind = 'network' | 'server' | 'validation' | 'rate_limited' | 'bot_check' | 'conflict' | 'session' | 'forbidden' | 'not_found' | 'other';

/** A failure reported by the Firebase sign-in SDK (its codes all start with "auth/"). */
export function firebaseCode(err: unknown): string | undefined {
  const code = typeof err === 'object' && err !== null ? (err as { code?: unknown }).code : undefined;
  return typeof code === 'string' && code.startsWith('auth/') ? code : undefined;
}

/** Sorts a failure into a kind the UI can explain and act on. Anything that is not an ApiError is a client-side fault. */
export function errorKind(err: unknown): ErrorKind {
  const fb = firebaseCode(err);
  if (fb) return fb === 'auth/network-request-failed' ? 'network' : fb === 'auth/too-many-requests' ? 'rate_limited' : 'other';
  if (!(err instanceof ApiError)) return err instanceof TypeError ? 'network' : 'other';
  if (err.status === 0) return 'network';
  if (err.status === 429) return 'rate_limited';
  if (err.code === 'bot_check_failed') return 'bot_check';
  if (err.status >= 500) return 'server';
  if (err.status === 409) return 'conflict';
  if (err.status === 401) return 'session';
  if (err.status === 403) return 'forbidden';
  if (err.status === 404) return 'not_found';
  if (err.status === 400 || err.status === 422) return Object.keys(err.fieldErrors).length > 0 || err.code === 'validation_failed' ? 'validation' : 'other';
  return 'other';
}

export function errorText(err: unknown): string {
  const fb = firebaseCode(err);
  if (fb) return firebaseErrorText(fb);
  if (err instanceof ApiError) {
    const fields = Object.values(err.fieldErrors).flat();
    if (fields.length > 0 && err.code === 'validation_failed') return fields.join(' ');
    if (err.status === 429 && err.retryAfterSeconds) return `Too many attempts in a short time. You can try again in about ${waitText(err.retryAfterSeconds)}.`;
    return err.message;
  }
  // A fetch that never reached the server rejects with a TypeError.
  if (err instanceof TypeError) return defaultMessage(0);
  return 'The app ran into a problem it did not expect. Reload the page and try again.';
}

export function waitText(seconds: number): string {
  return seconds < 60 ? `${Math.ceil(seconds)} seconds` : `${Math.ceil(seconds / 60)} minute${seconds > 60 ? 's' : ''}`;
}

async function parseProblem(res: Response): Promise<ProblemDetails & { retryAfterSeconds?: number }> {
  try {
    const text = await res.text();
    const p = text ? (JSON.parse(text) as ProblemDetails & { retryAfterSeconds?: number }) : { status: res.status };
    // Server faults get the app's own wording, so they never read like a mistake by the person filling in the form.
    if (res.status >= 500) delete p.title;
    return p;
  } catch {
    return { status: res.status };
  }
}

/*
 * Session model for browsers: the short-lived access token lives only in memory. The refresh token is an HttpOnly,
 * SameSite=Strict cookie set by the API (X-FindBack-Client: web), so no script on the page can read it.
 */
let accessToken: string | null = null;
let onEnded: (() => void) | null = null;
let refreshing: Promise<AuthResult | null> | null = null;

export const session = {
  set: (r: AuthResult) => { accessToken = r.accessToken; },
  clear: () => { accessToken = null; },
  onEnded: (fn: () => void) => { onEnded = fn; },
  token: () => accessToken,
};

const BASE_HEADERS: Record<string, string> = { Accept: 'application/json', 'X-FindBack-Client': 'web' };

/**
 * Tabs of the same browser share one refresh cookie. The Web Locks API makes them refresh one after another, so the
 * second tab sends the cookie the first tab just received instead of the one that was rotated away.
 */
function withRefreshLock<T>(fn: () => Promise<T>): Promise<T> {
  const locks = typeof navigator !== 'undefined' ? (navigator as Navigator & { locks?: LockManager }).locks : undefined;
  return locks ? (locks.request('findback-refresh', fn) as Promise<T>) : fn();
}

export function refreshSession(): Promise<AuthResult | null> {
  refreshing ??= withRefreshLock(async () => {
    let res: Response;
    try {
      res = await fetch(`${API_BASE_URL}/api/auth/refresh`, {
        method: 'POST', credentials: 'include', headers: { ...BASE_HEADERS, 'Content-Type': 'application/json' }, body: '{}',
      });
    } catch {
      throw new ApiError(0, {});
    }
    if (res.status === 401) return null;
    if (!res.ok) throw new ApiError(res.status, await parseProblem(res));
    const r = (await res.json()) as AuthResult;
    accessToken = r.accessToken;
    return r;
  }).finally(() => { refreshing = null; });
  return refreshing;
}

export interface Options {
  method?: 'GET' | 'POST' | 'PUT' | 'DELETE';
  json?: unknown;
  form?: FormData;
  auth?: boolean;
  /** Solve the proof-of-work bot check first (the Firebase sign-in exchange). */
  botCheck?: boolean;
  /** Value of the form's hidden honeypot field; a non-empty value makes the API refuse the request. */
  honeypot?: string;
  /** Progress callback for forms that want to show what is happening (the bot check takes a moment). */
  onStage?: (stage: 'checking' | 'sending') => void;
}

const UNREADABLE: ProblemDetails = { code: 'bad_response', title: 'FindBack sent an answer the app could not read. Please try again.' };

/*
 * Every failure here must surface as an ApiError. Before, a network failure while fetching the challenge escaped as a
 * bare TypeError, which the forms could only report as "Something went wrong".
 */
async function proofHeader(): Promise<string> {
  let res: Response;
  try {
    res = await fetch(`${API_BASE_URL}/api/challenge`, { headers: BASE_HEADERS });
  } catch {
    throw new ApiError(0, {});
  }
  if (!res.ok) throw new ApiError(res.status, await parseProblem(res));
  let challenge: PowChallenge;
  try {
    challenge = (await res.json()) as PowChallenge;
  } catch {
    throw new ApiError(502, UNREADABLE);
  }
  try {
    return await solveChallenge(challenge);
  } catch {
    throw new ApiError(400, { code: 'bot_check_failed', title: 'The security check could not be completed. Please try again.' });
  }
}

export async function api<T>(path: string, o: Options = {}, retried = false): Promise<T> {
  const headers: Record<string, string> = { ...BASE_HEADERS };
  if (o.auth !== false && accessToken) headers.Authorization = `Bearer ${accessToken}`;
  let body: BodyInit | undefined;
  if (o.json !== undefined) {
    headers['Content-Type'] = 'application/json';
    body = JSON.stringify(o.json);
  } else if (o.form) body = o.form;
  if (o.botCheck) {
    o.onStage?.('checking');
    headers['X-FindBack-Proof'] = await proofHeader();
  }
  // Only "filled or not" matters to the server. Sending a fixed marker also avoids a TypeError from fetch when an
  // autofilled value contains characters that are not allowed in HTTP headers.
  if (o.honeypot) headers['X-FindBack-Hp'] = '1';
  o.onStage?.('sending');

  let res: Response;
  try {
    res = await fetch(`${API_BASE_URL}${path}`, {
      method: o.method ?? 'GET', headers, body,
      // The refresh cookie is scoped to /api/auth; credentials are only needed there.
      credentials: path.startsWith('/api/auth') || path.startsWith('/api/account') ? 'include' : 'omit',
    });
  } catch {
    throw new ApiError(0, {});
  }

  if (res.status === 401 && o.auth !== false && !retried && accessToken) {
    const r = await refreshSession().catch(() => null);
    if (r) return api<T>(path, o, true);
    accessToken = null;
    onEnded?.();
  }
  if (!res.ok) throw new ApiError(res.status, await parseProblem(res));
  if (res.status === 204) return undefined as T;
  try {
    const text = await res.text();
    return (text ? JSON.parse(text) : undefined) as T;
  } catch {
    throw new ApiError(502, UNREADABLE);
  }
}

export async function imageObjectUrl(path: string): Promise<string> {
  const res = await fetch(`${API_BASE_URL}${path}`, { headers: { ...BASE_HEADERS, ...(accessToken ? { Authorization: `Bearer ${accessToken}` } : {}) } });
  if (!res.ok) throw new ApiError(res.status, {});
  return URL.createObjectURL(await res.blob());
}

export function qs(params: Record<string, string | number | boolean | null | undefined>): string {
  const p = new URLSearchParams();
  for (const [k, v] of Object.entries(params)) if (v !== undefined && v !== null && v !== '') p.set(k, String(v));
  const s = p.toString();
  return s ? `?${s}` : '';
}
