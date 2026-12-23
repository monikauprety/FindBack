import { describe, expect, it } from 'vitest';
import { qs, ApiError, errorText } from './api';
import { formatDate, isOpen } from './format';
import { claimSchema, claimSchemaWithQuestion, reportSchema } from './validation';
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

  it('requires an answer when the finder asked a question', () => {
    const claim = { message: 'I lost this wallet near the library last week.', verificationAnswer: ' ' };
    expect(claimSchema.safeParse(claim).success).toBe(true);
    expect(claimSchemaWithQuestion.safeParse(claim).success).toBe(false);
    expect(claimSchemaWithQuestion.safeParse({ ...claim, verificationAnswer: 'A black dog' }).success).toBe(true);
  });

  it('applies the same report rules as the API', () => {
    const today = new Date();
    const iso = `${today.getFullYear()}-${String(today.getMonth() + 1).padStart(2, '0')}-${String(today.getDate()).padStart(2, '0')}`;
    const base = { type: 'Found' as const, title: 'Keys', categoryId: 31, description: 'Three keys on a red ring.', eventDate: iso, preferredContactMethod: 'Email' as const };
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
