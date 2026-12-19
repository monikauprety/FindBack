import { useState, type FormEvent } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import type { Place } from '@shared/api-types';
import { api } from '../lib/api';
import { Empty, ErrorBanner, Loading } from '../lib/ui';

interface Draft {
  id: number | null;
  name: string;
  areaOrCity: string;
  latitude: string;
  longitude: string;
}

export function PlacesPage() {
  const qc = useQueryClient();
  const [draft, setDraft] = useState<Draft | null>(null);
  const places = useQuery({ queryKey: ['admin-places'], queryFn: () => api<Place[]>('/api/admin/places') });
  const save = useMutation({
    mutationFn: (d: Draft) =>
      api<Place>(d.id ? `/api/admin/places/${d.id}` : '/api/admin/places', {
        method: d.id ? 'PUT' : 'POST',
        json: {
          name: d.name.trim(),
          areaOrCity: d.areaOrCity.trim() || null,
          latitude: d.latitude.trim() ? Number(d.latitude) : null,
          longitude: d.longitude.trim() ? Number(d.longitude) : null,
        },
      }),
    onSuccess: () => {
      setDraft(null);
      void qc.invalidateQueries({ queryKey: ['admin-places'] });
    },
  });

  const submit = (e: FormEvent) => {
    e.preventDefault();
    if (draft) save.mutate(draft);
  };

  return (
    <section>
      <div className="title-row">
        <h1>Suggested places</h1>
        <button className="btn btn-primary" onClick={() => setDraft({ id: null, name: '', areaOrCity: '', latitude: '', longitude: '' })}>Add place</button>
      </div>
      <p className="muted">Curated places appear as suggestions in the app. Approximate coordinates (e.g. a building's centre) enable distance-based matching; users are never asked for their precise position.</p>
      <ErrorBanner error={places.error ?? save.error} />
      {draft && (
        <form className="card form-grid" onSubmit={submit}>
          <h2>{draft.id ? 'Edit place' : 'New place'}</h2>
          <label>Name<input value={draft.name} onChange={(e) => setDraft({ ...draft, name: e.target.value })} required minLength={2} maxLength={120} /></label>
          <label>Area or city<input value={draft.areaOrCity} onChange={(e) => setDraft({ ...draft, areaOrCity: e.target.value })} maxLength={120} /></label>
          <label>Latitude<input inputMode="decimal" value={draft.latitude} onChange={(e) => setDraft({ ...draft, latitude: e.target.value })} placeholder="optional, −90 to 90" /></label>
          <label>Longitude<input inputMode="decimal" value={draft.longitude} onChange={(e) => setDraft({ ...draft, longitude: e.target.value })} placeholder="optional, −180 to 180" /></label>
          <div className="row">
            <button className="btn btn-primary" type="submit" disabled={save.isPending}>{save.isPending ? 'Saving…' : 'Save'}</button>
            <button className="btn btn-ghost" type="button" onClick={() => setDraft(null)}>Cancel</button>
          </div>
        </form>
      )}
      {places.isLoading ? <Loading /> : !places.data?.length ? <Empty>No curated places yet.</Empty> : (
        <div className="table-wrap">
          <table>
            <thead><tr><th>Name</th><th>Area</th><th>Coordinates</th><th /></tr></thead>
            <tbody>
              {places.data.map((p) => (
                <tr key={p.id}>
                  <td>{p.name}</td>
                  <td>{p.areaOrCity ?? '—'}</td>
                  <td>{p.latitude !== null && p.longitude !== null ? `${p.latitude.toFixed(4)}, ${p.longitude.toFixed(4)}` : '—'}</td>
                  <td>
                    <button className="btn btn-ghost small" onClick={() => setDraft({ id: p.id, name: p.name, areaOrCity: p.areaOrCity ?? '', latitude: p.latitude?.toString() ?? '', longitude: p.longitude?.toString() ?? '' })}>
                      Edit
                    </button>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </section>
  );
}
