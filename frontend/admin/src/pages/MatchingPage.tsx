import { useEffect, useState, type FormEvent } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import type { MatchingSettings } from '@shared/api-types';
import { api } from '../lib/api';
import { ErrorBanner, Loading, formatDateTime } from '../lib/ui';
import { PROPOSAL_DEFAULTS, WEIGHT_KEYS, WEIGHT_LABELS, normaliseWeights, validateSettings, weightSum } from '../lib/weights';

export function MatchingPage() {
  const qc = useQueryClient();
  const current = useQuery({ queryKey: ['matching-settings'], queryFn: () => api<MatchingSettings>('/api/admin/matching-settings') });
  const [form, setForm] = useState<MatchingSettings | null>(null);
  const [saved, setSaved] = useState(false);

  useEffect(() => {
    if (current.data && !form) setForm(current.data);
  }, [current.data, form]);

  const save = useMutation({
    mutationFn: (s: MatchingSettings) => api<MatchingSettings>('/api/admin/matching-settings', { method: 'PUT', json: s }),
    onSuccess: (s) => {
      setForm(s);
      setSaved(true);
      void qc.invalidateQueries({ queryKey: ['matching-settings'] });
    },
  });

  if (current.isLoading || !form) return current.error ? <ErrorBanner error={current.error} /> : <Loading />;
  const errors = validateSettings(form);
  const set = (k: keyof MatchingSettings, v: string) => {
    setSaved(false);
    setForm({ ...form, [k]: v === '' ? Number.NaN : Number(v) });
  };
  const submit = (e: FormEvent) => {
    e.preventDefault();
    if (errors.length === 0) save.mutate(form);
  };

  return (
    <section>
      <h1>Matching configuration</h1>
      <div className="banner banner-info">
        The proposal's initial weights and threshold are <strong>experimental values, not validated results</strong>. See
        <code> docs/evaluation/matching-evaluation-results.md</code> for measurements on the synthetic dataset before changing them.
        Saving recomputes candidate matches for all open reports in the background.
      </div>
      <ErrorBanner error={save.error} />
      {saved && <div className="banner banner-ok" role="status">Saved. Candidate matches are being recomputed.</div>}
      <form className="card form-grid" onSubmit={submit}>
        <h2>Component weights (must sum to 1)</h2>
        {WEIGHT_KEYS.map((k) => (
          <label key={k}>
            {WEIGHT_LABELS[k]}
            <input type="number" step="0.01" min={0} max={1} value={Number.isNaN(form[k]) ? '' : form[k]} onChange={(e) => set(k, e.target.value)} />
          </label>
        ))}
        <p className={Math.abs(weightSum(form) - 1) > 0.001 ? 'text-bad' : 'muted'}>Sum: {weightSum(form).toFixed(3)}</p>
        <div className="row">
          <button type="button" className="btn" onClick={() => setForm(normaliseWeights(form))}>Scale weights to sum to 1</button>
          <button type="button" className="btn btn-ghost" onClick={() => setForm({ ...PROPOSAL_DEFAULTS })}>Reset to proposal values</button>
        </div>

        <h2>Threshold and windows</h2>
        <label>Threshold θ (0–1)<input type="number" step="0.01" min={0} max={1} value={Number.isNaN(form.threshold) ? '' : form.threshold} onChange={(e) => set('threshold', e.target.value)} /></label>
        <label>Date window T_max (days)<input type="number" min={1} max={3650} value={Number.isNaN(form.dateWindowDays) ? '' : form.dateWindowDays} onChange={(e) => set('dateWindowDays', e.target.value)} /></label>
        <label>Found-before-lost tolerance (days)<input type="number" min={0} max={60} value={Number.isNaN(form.dateToleranceDays) ? '' : form.dateToleranceDays} onChange={(e) => set('dateToleranceDays', e.target.value)} /></label>
        <label>Location radius D_max (km)<input type="number" step="0.1" min={0.1} max={1000} value={Number.isNaN(form.locationRadiusKm) ? '' : form.locationRadiusKm} onChange={(e) => set('locationRadiusKm', e.target.value)} /></label>
        <label>Related-category score (0–1)<input type="number" step="0.05" min={0} max={1} value={Number.isNaN(form.relatedCategoryScore) ? '' : form.relatedCategoryScore} onChange={(e) => set('relatedCategoryScore', e.target.value)} /></label>
        <label>Max candidates stored per report<input type="number" min={1} max={200} value={Number.isNaN(form.maxCandidatesPerReport) ? '' : form.maxCandidatesPerReport} onChange={(e) => set('maxCandidatesPerReport', e.target.value)} /></label>

        {errors.length > 0 && (
          <ul className="banner banner-error">{errors.map((e) => <li key={e}>{e}</li>)}</ul>
        )}
        <div className="row">
          <button className="btn btn-primary" type="submit" disabled={errors.length > 0 || save.isPending}>{save.isPending ? 'Saving…' : 'Save and recompute'}</button>
          <span className="muted small">Version {form.version ?? '—'} · last updated {formatDateTime(form.updatedAt)}</span>
        </div>
      </form>
    </section>
  );
}
