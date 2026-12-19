import { useMemo, useState, type FormEvent } from 'react';
import { useSearchParams } from 'react-router-dom';
import { useQuery } from '@tanstack/react-query';
import type { ItemType, SearchSort } from '@shared/api-types';
import { reportsApi } from '../lib/endpoints';
import { useCategories, CategorySelect } from '../components/Pickers';
import { Button, Choices, Empty, ErrorBox, Loading, Pager, TagCard, TextInput, useTitle } from '../components/ui';
import { Icon } from '../components/Icon';

/** Search state lives in the URL so results can be bookmarked and the back button works. */
export function SearchPage() {
  useTitle('Search the register');
  const [params, setParams] = useSearchParams();
  const get = (k: string) => params.get(k) ?? '';
  const [draft, setDraft] = useState({ q: get('q'), categoryId: get('categoryId'), area: get('area'), from: get('from'), to: get('to') });
  useCategories();

  const query = useMemo(() => ({
    q: get('q') || undefined,
    type: (get('type') || undefined) as ItemType | undefined,
    categoryId: get('categoryId') ? Number(get('categoryId')) : undefined,
    area: get('area') || undefined,
    from: get('from') || undefined,
    to: get('to') || undefined,
    sort: (get('sort') || 'Relevance') as SearchSort,
    page: Number(get('page') || 1),
    pageSize: 12,
  }), [params]); // eslint-disable-line react-hooks/exhaustive-deps

  const results = useQuery({ queryKey: ['search', query], queryFn: () => reportsApi.search(query) });

  const update = (patch: Record<string, string | undefined>) => {
    const next = new URLSearchParams(params);
    for (const [k, v] of Object.entries(patch)) {
      if (v) next.set(k, v);
      else next.delete(k);
    }
    if (!('page' in patch)) next.delete('page');
    setParams(next);
  };

  const submit = (e: FormEvent) => {
    e.preventDefault();
    update({ q: draft.q.trim(), categoryId: draft.categoryId, area: draft.area.trim(), from: draft.from, to: draft.to });
  };

  const total = results.data?.totalCount ?? 0;
  const filtered = !!(get('categoryId') || get('area') || get('from') || get('to'));
  return (
    <form className="search-page" onSubmit={submit} role="search" aria-label="Search the register">
      <div className="search-head">
        <h1 id="results-h">Search the register</h1>
        <div className="search-bar">
          <label htmlFor="q" className="sr-only">Words</label>
          <Icon name="search" size={20} className="search-bar-icon" />
          <input id="q" type="search" placeholder="What are you looking for? For example: black wallet, Samsung" value={draft.q} onChange={(e) => setDraft({ ...draft, q: e.target.value })} />
          <Button type="submit">Search</Button>
        </div>
        <div className="search-meta">
          <Choices<'All' | ItemType>
            legend="Show"
            name="type"
            value={(get('type') || 'All') as 'All' | ItemType}
            options={[{ value: 'All', label: 'Lost and found' }, { value: 'Lost', label: 'Lost only' }, { value: 'Found', label: 'Found only' }]}
            onChange={(v) => update({ type: v === 'All' ? undefined : v })}
          />
          {!results.isLoading && !results.error ? <p className="mono small muted search-count" aria-live="polite">{total} open report{total === 1 ? '' : 's'}</p> : null}
        </div>
      </div>

      <div className="split search-body">
        <section aria-labelledby="results-h" className="stack">
          {results.isLoading ? <Loading label="Searching" /> : results.error ? <ErrorBox error={results.error} retry={() => void results.refetch()} /> :
            results.data && results.data.items.length > 0 ? (
              <>
                {results.data.items.map((r) => <TagCard key={`${r.type}-${r.id}`} item={r} />)}
                <Pager page={results.data.page} pages={results.data.totalPages} onPage={(p) => update({ page: String(p) })} />
              </>
            ) : (
              <Empty>No open reports match. Try fewer words, a wider date range, or file a report so you hear about future matches.</Empty>
            )}
        </section>

        <aside>
          <fieldset className="filters stack">
            <legend>Narrow it down{filtered ? <span className="opt"> (filters on)</span> : null}</legend>
            <CategorySelect id="cat" label="Category" value={draft.categoryId} onChange={(v) => setDraft({ ...draft, categoryId: v })} allowAny />
            <TextInput id="area" label="Place or area" placeholder="North Campus" value={draft.area} onChange={(e) => setDraft({ ...draft, area: e.target.value })} />
            <div className="form-grid">
              <TextInput id="from" label="From" type="date" value={draft.from} onChange={(e) => setDraft({ ...draft, from: e.target.value })} />
              <TextInput id="to" label="To" type="date" value={draft.to} onChange={(e) => setDraft({ ...draft, to: e.target.value })} />
            </div>
            <div className="field">
              <label htmlFor="sort">Order</label>
              <select id="sort" value={get('sort') || 'Relevance'} onChange={(e) => update({ sort: e.target.value })}>
                <option value="Relevance">Best match to the words</option>
                <option value="Newest">Newest reports first</option>
                <option value="EventDateDesc">Most recent loss or find</option>
                <option value="Oldest">Oldest reports first</option>
              </select>
            </div>
            <div className="row">
              <Button type="submit" variant="outline">Apply filters</Button>
              <Button type="button" variant="plain" onClick={() => { setDraft({ q: '', categoryId: '', area: '', from: '', to: '' }); setParams(new URLSearchParams()); }}>Clear all</Button>
            </div>
          </fieldset>
        </aside>
      </div>
    </form>
  );
}
