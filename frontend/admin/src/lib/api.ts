import type { AuthResult, ProblemDetails } from '@shared/api-types';
import { solveChallenge, type PowChallenge } from '@shared/pow';

export const API_BASE_URL = (import.meta.env.VITE_API_BASE_URL as string | undefined)?.replace(/\/$/, '') ?? 'http://localhost:5080';

/** Error carrying the API's problem details; `message` is safe to show to the user. */
export class ApiError extends Error {
  readonly status: number;
  readonly problem: ProblemDetails;

  constructor(status: number, problem: ProblemDetails) {
    super(problem.title ?? `Request failed (${status})`);
    this.status = status;
    this.problem = problem;
  }

  /** Flattened field errors for forms. */
  get fieldErrors(): string[] {
    return Object.values(this.problem.errors ?? {}).flat();
  }
}

/**
 * Session handling. The access token lives only in memory. The refresh token is an HttpOnly, SameSite=Strict cookie
 * set by the API for this console (X-FindBack-Client: admin), so no script on the page can read it, and a reload
 * restores the session from that cookie.
 */
let accessToken: string | null = null;
let onSessionEnded: (() => void) | null = null;
let refreshInFlight: Promise<AuthResult | null> | null = null;

const CLIENT = { 'X-FindBack-Client': 'admin' } as const;

export const session = {
  set(result: AuthResult) {
    accessToken = result.accessToken;
  },
  clear() {
    accessToken = null;
  },
  onEnded(handler: () => void) {
    onSessionEnded = handler;
  },
  hasAccess: () => accessToken !== null,
};

export async function parseProblem(res: Response): Promise<ProblemDetails> {
  try {
    const text = await res.text();
    return text ? (JSON.parse(text) as ProblemDetails) : { status: res.status };
  } catch {
    return { status: res.status, title: `Request failed (${res.status})` };
  }
}

/** Exchanges the refresh cookie for a new session. Concurrent callers share one request. */
export function tryRefresh(): Promise<AuthResult | null> {
  refreshInFlight ??= (async () => {
    try {
      const res = await fetch(`${API_BASE_URL}/api/auth/refresh`, {
        method: 'POST',
        credentials: 'include',
        headers: { 'Content-Type': 'application/json', ...CLIENT },
        body: '{}',
      });
      if (!res.ok) {
        session.clear();
        return null;
      }
      const result = (await res.json()) as AuthResult;
      session.set(result);
      return result;
    } catch {
      return null;
    }
  })().finally(() => {
    refreshInFlight = null;
  });
  return refreshInFlight;
}

export async function api<T>(path: string, init: RequestInit & { json?: unknown } = {}, retry = true): Promise<T> {
  const headers = new Headers(init.headers);
  headers.set('X-FindBack-Client', 'admin');
  if (accessToken) headers.set('Authorization', `Bearer ${accessToken}`);
  let body = init.body;
  if (init.json !== undefined) {
    headers.set('Content-Type', 'application/json');
    body = JSON.stringify(init.json);
  }

  let res: Response;
  try {
    // The refresh cookie is scoped to /api/auth; credentials are only sent there.
    res = await fetch(`${API_BASE_URL}${path}`, { ...init, headers, body, credentials: path.startsWith('/api/auth') ? 'include' : 'omit' });
  } catch {
    throw new ApiError(0, { title: 'Cannot reach the FindBack API. Check your connection and the API address.' });
  }

  if (res.status === 401 && retry && accessToken) {
    if (await tryRefresh()) return api<T>(path, init, false);
    onSessionEnded?.();
  }

  if (!res.ok) throw new ApiError(res.status, await parseProblem(res));
  if (res.status === 204) return undefined as T;
  const text = await res.text();
  return (text ? JSON.parse(text) : undefined) as T;
}

/** Downloads an authorised image and returns an object URL (images are not publicly served). */
export async function fetchImageUrl(path: string): Promise<string> {
  const headers = new Headers(CLIENT);
  if (accessToken) headers.set('Authorization', `Bearer ${accessToken}`);
  const res = await fetch(`${API_BASE_URL}${path}`, { headers });
  if (!res.ok) throw new ApiError(res.status, await parseProblem(res));
  return URL.createObjectURL(await res.blob());
}

export function qs(params: Record<string, string | number | boolean | null | undefined>): string {
  const p = new URLSearchParams();
  for (const [k, v] of Object.entries(params)) {
    if (v !== undefined && v !== null && v !== '') p.set(k, String(v));
  }
  const s = p.toString();
  return s ? `?${s}` : '';
}

/** Solves the API's proof-of-work bot check; required on sign-in (header X-FindBack-Proof). */
export async function botCheckHeader(): Promise<Record<string, string>> {
  let res: Response;
  try {
    res = await fetch(`${API_BASE_URL}/api/challenge`);
  } catch {
    throw new ApiError(0, { title: 'Cannot reach the FindBack API. Check your connection and the API address.' });
  }
  if (!res.ok) throw new ApiError(res.status, await parseProblem(res));
  return { 'X-FindBack-Proof': await solveChallenge((await res.json()) as PowChallenge) };
}
