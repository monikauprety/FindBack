import type { MatchingSettings } from '@shared/api-types';

export const WEIGHT_KEYS = ['textWeight', 'categoryWeight', 'locationWeight', 'attributeWeight', 'dateWeight'] as const;

export const WEIGHT_LABELS: Record<(typeof WEIGHT_KEYS)[number], string> = {
  textWeight: 'Text similarity (w_t)',
  categoryWeight: 'Category similarity (w_c)',
  locationWeight: 'Location similarity (w_l)',
  attributeWeight: 'Attribute similarity (w_a)',
  dateWeight: 'Date proximity (w_d)',
};

/** Proposal Table 5 initial values — experimental, not validated. */
export const PROPOSAL_DEFAULTS: MatchingSettings = {
  textWeight: 0.3,
  categoryWeight: 0.2,
  locationWeight: 0.2,
  attributeWeight: 0.15,
  dateWeight: 0.15,
  threshold: 0.55,
  dateWindowDays: 30,
  dateToleranceDays: 2,
  locationRadiusKm: 5,
  relatedCategoryScore: 0.5,
  maxCandidatesPerReport: 20,
};

export function weightSum(s: MatchingSettings): number {
  return WEIGHT_KEYS.reduce((sum, k) => sum + (Number.isFinite(s[k]) ? s[k] : 0), 0);
}

/** Client-side mirror of the server rules (the server re-validates; this only gives faster feedback). */
export function validateSettings(s: MatchingSettings): string[] {
  const errors: string[] = [];
  for (const k of WEIGHT_KEYS) {
    if (!Number.isFinite(s[k]) || s[k] < 0 || s[k] > 1) errors.push(`${WEIGHT_LABELS[k]} must be between 0 and 1.`);
  }
  const sum = weightSum(s);
  if (Math.abs(sum - 1) > 0.001) errors.push(`Weights must sum to 1 (currently ${sum.toFixed(3)}).`);
  if (!(s.threshold >= 0 && s.threshold <= 1)) errors.push('Threshold must be between 0 and 1.');
  if (!(s.dateWindowDays >= 1 && s.dateWindowDays <= 3650)) errors.push('Date window must be 1–3650 days.');
  if (!(s.dateToleranceDays >= 0 && s.dateToleranceDays <= 60)) errors.push('Date tolerance must be 0–60 days.');
  if (!(s.locationRadiusKm > 0 && s.locationRadiusKm <= 1000)) errors.push('Location radius must be greater than 0 and at most 1000 km.');
  if (!(s.relatedCategoryScore >= 0 && s.relatedCategoryScore <= 1)) errors.push('Related category score must be between 0 and 1.');
  if (!(s.maxCandidatesPerReport >= 1 && s.maxCandidatesPerReport <= 200)) errors.push('Max candidates must be 1–200.');
  return errors;
}

/** Scales the five weights proportionally so they sum to exactly 1 (rounded to 3 decimals). */
export function normaliseWeights(s: MatchingSettings): MatchingSettings {
  const sum = weightSum(s);
  if (sum <= 0) return { ...s, ...pick(PROPOSAL_DEFAULTS) };
  const next = { ...s };
  let acc = 0;
  WEIGHT_KEYS.forEach((k, i) => {
    if (i === WEIGHT_KEYS.length - 1) next[k] = Math.round((1 - acc) * 1000) / 1000;
    else {
      next[k] = Math.round((s[k] / sum) * 1000) / 1000;
      acc += next[k];
    }
  });
  return next;
}

function pick(s: MatchingSettings) {
  return Object.fromEntries(WEIGHT_KEYS.map((k) => [k, s[k]])) as Pick<MatchingSettings, (typeof WEIGHT_KEYS)[number]>;
}
