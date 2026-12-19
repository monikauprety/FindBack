import { afterEach, describe, expect, it, vi } from 'vitest';
import { api, ApiError, errorKind, errorText } from './api';

const json = (status: number, body: unknown) => new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } });

afterEach(() => vi.unstubAllGlobals());

describe('API client failures (sign-up "Something went wrong" regression)', () => {
  it('turns a network failure while fetching the bot-check challenge into a connection error', async () => {
    // Before the fix this TypeError escaped from the challenge request and the form showed "Something went wrong".
    vi.stubGlobal('fetch', vi.fn().mockRejectedValue(new TypeError('Failed to fetch')));
    const err = await api('/api/auth/register', { method: 'POST', json: {}, auth: false, botCheck: true }).catch((e: unknown) => e);
    expect(err).toBeInstanceOf(ApiError);
    expect((err as ApiError).status).toBe(0);
    expect(errorKind(err)).toBe('network');
    expect(errorText(err)).toMatch(/could not be reached/);
  });

  it('reports a server fault on the challenge as a server error, not a mistake by the user', async () => {
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(json(500, { title: 'Something went wrong on our side.', code: 'server_error' })));
    const err = await api('/api/auth/login', { method: 'POST', json: {}, auth: false, botCheck: true }).catch((e: unknown) => e);
    expect(errorKind(err)).toBe('server');
    expect(errorText(err)).toMatch(/Nothing you entered was wrong/);
  });

  it('sends a fixed honeypot marker, so autofilled non-Latin text cannot break the request headers', async () => {
    const fetchMock = vi.fn().mockResolvedValue(json(400, { title: 'The security check did not complete.', code: 'bot_check_failed' }));
    vi.stubGlobal('fetch', fetchMock);
    const err = await api('/api/auth/forgot-password', { method: 'POST', json: {}, auth: false, honeypot: 'काठमाडौं' }).catch((e: unknown) => e);
    expect((fetchMock.mock.calls[0][1] as RequestInit).headers).toMatchObject({ 'X-FindBack-Hp': '1' });
    expect(errorKind(err)).toBe('bot_check');
  });

  it('classifies rate limits and shows how long to wait', () => {
    const e = new ApiError(429, { title: 'Too many requests.', code: 'rate_limited', retryAfterSeconds: 42 });
    expect(errorKind(e)).toBe('rate_limited');
    expect(errorText(e)).toBe('Too many attempts in a short time. You can try again in about 42 seconds.');
  });

  it('tells validation, conflict and unreadable answers apart', async () => {
    expect(errorKind(new ApiError(400, { code: 'validation_failed', errors: { Email: ['Enter a valid email address.'] } }))).toBe('validation');
    expect(errorKind(new ApiError(409, { code: 'email_taken', title: 'An account with this email address already exists.' }))).toBe('conflict');
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(new Response('<html>proxy error page</html>', { status: 200 })));
    const err = await api('/api/auth/consent', { auth: false }).catch((e: unknown) => e);
    expect(err).toBeInstanceOf(ApiError);
    expect(errorKind(err)).toBe('server');
  });
});
