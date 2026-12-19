import { describe, expect, it } from 'vitest';
import { PROPOSAL_DEFAULTS, normaliseWeights, validateSettings, weightSum } from './weights';
import { qs } from './api';

describe('matching settings helpers', () => {
  it('accepts the proposal defaults', () => {
    expect(validateSettings(PROPOSAL_DEFAULTS)).toEqual([]);
    expect(weightSum(PROPOSAL_DEFAULTS)).toBeCloseTo(1, 10);
  });

  it('rejects weights that do not sum to one', () => {
    const errors = validateSettings({ ...PROPOSAL_DEFAULTS, textWeight: 0.5 });
    expect(errors.some((e) => e.includes('sum to 1'))).toBe(true);
  });

  it('rejects out-of-range values', () => {
    expect(validateSettings({ ...PROPOSAL_DEFAULTS, threshold: 1.2 })).not.toEqual([]);
    expect(validateSettings({ ...PROPOSAL_DEFAULTS, locationRadiusKm: 0 })).not.toEqual([]);
    expect(validateSettings({ ...PROPOSAL_DEFAULTS, maxCandidatesPerReport: 0 })).not.toEqual([]);
  });

  it('normalises weights proportionally to an exact sum of one', () => {
    const n = normaliseWeights({ ...PROPOSAL_DEFAULTS, textWeight: 0.6, categoryWeight: 0.4, locationWeight: 0.4, attributeWeight: 0.3, dateWeight: 0.3 });
    expect(weightSum(n)).toBeCloseTo(1, 6);
    expect(n.textWeight).toBeCloseTo(0.3, 3);
    expect(validateSettings(n)).toEqual([]);
  });

  it('falls back to proposal weights when all weights are zero', () => {
    const n = normaliseWeights({ ...PROPOSAL_DEFAULTS, textWeight: 0, categoryWeight: 0, locationWeight: 0, attributeWeight: 0, dateWeight: 0 });
    expect(n.textWeight).toBe(0.3);
  });
});

describe('query string builder', () => {
  it('omits empty values and encodes others', () => {
    expect(qs({ q: 'black wallet', page: 2, status: undefined, flaggedOnly: false, empty: '' })).toBe('?q=black+wallet&page=2&flaggedOnly=false');
    expect(qs({})).toBe('');
  });
});
