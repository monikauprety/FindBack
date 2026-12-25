import { describe, expect, it } from 'vitest';
import { qs, ApiError, errorText } from './api';
import { formatDate, isOpen, looksLikeHomeAddress } from './format';
import { claimSchema, reportSchema } from './validation';
import { refNo, reportPath } from '../components/ui';

describe('web helpers', () => {
  it('formats register reference numbers and paths', () => {
    expect(refNo('Lost', 42)).toBe('L-000042');
    expect(refNo('Found', 1234567)).toBe('F-1234567');
    expect(reportPath('Found', 7)).toBe('/r/found/7');
  });

  it('builds query strings without empty values', () => {
    expect(qs({ q: 'black wallet', page: 2, area: '', type: undefined })).toBe('?q=black+wallet&page=2');
  });

  it('turns validation problems into readable text', () => {
    const e = new ApiError(400, { title: 'One or more fields are invalid.', code: 'validation_failed', errors: { Title: ['Give the item a title.'] } });
    expect(errorText(e)).toBe('Give the item a title.');
    expect(errorText(new ApiError(0, {}))).toMatch(/could not be reached/);
  });

  it('keeps date-only values on the same calendar day', () => {
    expect(formatDate('2026-03-01')).toBe('1 Mar 2026');
    expect(isOpen('Withdrawn')).toBe(false);
  });

  it('requires an answer to every question of the finder', () => {
    const claim = { message: 'I lost this wallet near the library last week.', number: '', contactMethod: 'InApp' as const };
    expect(claimSchema.safeParse({ ...claim, answers: [] }).success).toBe(true);
    expect(claimSchema.safeParse({ ...claim, answers: ['A black dog', ' '] }).success).toBe(false);
    expect(claimSchema.safeParse({ ...claim, answers: ['A black dog', 'Blue'] }).success).toBe(true);
    expect(claimSchema.safeParse({ ...claim, answers: [], number: '12-' }).success).toBe(false);
  });

  it('warns about places that look like a home address', () => {
    for (const t of ['at my house', 'Flat 4, Green Tower', '12 Baker Street', '221B Old Mill Road', 'house no. 7']) expect(looksLikeHomeAddress(t), t).toBe(true);
    for (const t of ['Central Library', 'second floor, by the lifts', 'Bus stop on Main Street', 'bus 42', null]) expect(looksLikeHomeAddress(t), String(t)).toBe(false);
  });

  it('applies the same report rules as the API', () => {
    const today = new Date();
    const iso = `${today.getFullYear()}-${String(today.getMonth() + 1).padStart(2, '0')}-${String(today.getDate()).padStart(2, '0')}`;
    const base = { type: 'Found' as const, title: 'Keys', categoryId: 31, description: 'Three keys on a red ring.', eventDate: iso, questions: ['What is on the ring?', '', ''], preferredContactMethod: 'Email' as const };
    expect(reportSchema.safeParse(base).success).toBe(false); // found reports need a holding arrangement
    expect(reportSchema.safeParse({ ...base, holdingArrangement: 'HandedToOffice' }).success).toBe(true);
  });
});

describe('post-sign-in destination', () => {
  it('follows only same-site paths', async () => {
    const { safeNext } = await import('../components/Layout');
    expect(safeNext('/report/lost/new')).toBe('/report/lost/new');
    expect(safeNext('//evil.example/x')).toBeNull();
    expect(safeNext('/\\evil.example')).toBeNull();
    expect(safeNext('https://evil.example')).toBeNull();
    expect(safeNext(null)).toBeNull();
  });
});
