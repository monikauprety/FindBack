import { useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { catalogApi } from '../lib/endpoints';
import { Field, TextInput } from './ui';

export function useCategories() {
  return useQuery({ queryKey: ['categories'], queryFn: catalogApi.categories, staleTime: 60 * 60 * 1000 });
}

/** Native select with categories grouped under their parent (groups count as "related" for matching). */
export function CategorySelect({ id, label, value, onChange, error, allowAny, helps }: {
  id: string; label: string; value: string; onChange: (v: string) => void; error?: string; allowAny?: boolean; helps?: boolean;
}) {
  const { data = [] } = useCategories();
  const groups = data.filter((c) => c.parentId === null);
  return (
    <Field label={label} error={error} htmlFor={id} helps={helps}>
      <select id={id} value={value} onChange={(e) => onChange(e.target.value)} aria-invalid={error ? true : undefined}>
        <option value="">{allowAny ? 'Any category' : 'Choose a category'}</option>
        {groups.map((g) => {
          const children = data.filter((c) => c.parentId === g.id);
          return (
            <optgroup key={g.id} label={g.name}>
              {allowAny ? <option value={g.id}>All of {g.name.toLowerCase()}</option> : null}
              {(children.length ? children : [g]).map((c) => <option key={c.id} value={c.id}>{c.name}</option>)}
            </optgroup>
          );
        })}
      </select>
    </Field>
  );
}

export interface PlaceValue { placeId: number | null; placeName: string; placeArea: string }

/** Pick a listed place (with approximate coordinates) or type one. The browser's location is never requested. */
export function PlacePicker({ value, onChange }: { value: PlaceValue; onChange: (v: PlaceValue) => void }) {
  const [q, setQ] = useState('');
  const places = useQuery({ queryKey: ['places', q], queryFn: () => catalogApi.places(q), staleTime: 300_000 });
  if (value.placeId) {
    return (
      <div className="stack">
        <div className="label"><strong>Place</strong></div>
        <div className="row">
          <span>{value.placeName}{value.placeArea ? `, ${value.placeArea}` : ''}</span>
          <button type="button" className="btn btn-plain" onClick={() => onChange({ placeId: null, placeName: '', placeArea: '' })}>Change</button>
        </div>
      </div>
    );
  }
  return (
    <fieldset className="stack">
      <legend>Where <span className="helps">helps matching</span></legend>
      <p className="small muted" style={{ margin: 0 }}>Optional. An approximate place is fine. We never ask your browser for your location.</p>
      <TextInput id="place-q" label="Find a listed place" placeholder="library, station, market" value={q} onChange={(e) => setQ(e.target.value)} autoComplete="off" />
      {(places.data ?? []).length > 0 ? (
        <div className="choices" role="list" aria-label="Listed places">
          {(places.data ?? []).slice(0, 8).map((p) => (
            <button key={p.id} type="button" role="listitem" className="btn btn-outline place-option" onClick={() => onChange({ placeId: p.id, placeName: p.name, placeArea: p.areaOrCity ?? '' })}>
              {p.name}{p.areaOrCity ? <span className="muted small">&nbsp;· {p.areaOrCity}</span> : null}
            </button>
          ))}
        </div>
      ) : null}
      <div className="form-grid">
        <TextInput id="place-name" label="Or type the place" placeholder="Bus stop on Main Street" maxLength={120} value={value.placeName} onChange={(e) => onChange({ ...value, placeName: e.target.value })} />
        <TextInput id="place-area" label="Area or town" placeholder="City Centre" maxLength={120} value={value.placeArea} onChange={(e) => onChange({ ...value, placeArea: e.target.value })} />
      </div>
    </fieldset>
  );
}
