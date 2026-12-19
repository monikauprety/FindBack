import { useState, type FormEvent } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import type { Category } from '@shared/api-types';
import { api } from '../lib/api';
import { Badge, ErrorBanner, Loading } from '../lib/ui';

interface Draft {
  id: number | null;
  name: string;
  description: string;
  parentId: number | null;
  isActive: boolean;
  sortOrder: number;
}

const EMPTY: Draft = { id: null, name: '', description: '', parentId: null, isActive: true, sortOrder: 0 };

export function CategoriesPage() {
  const qc = useQueryClient();
  const [draft, setDraft] = useState<Draft | null>(null);
  const categories = useQuery({ queryKey: ['admin-categories'], queryFn: () => api<Category[]>('/api/admin/categories') });

  const save = useMutation({
    mutationFn: (d: Draft) =>
      api<Category>(d.id ? `/api/admin/categories/${d.id}` : '/api/admin/categories', {
        method: d.id ? 'PUT' : 'POST',
        json: { name: d.name.trim(), description: d.description.trim() || null, parentId: d.parentId, isActive: d.isActive, sortOrder: d.sortOrder },
      }),
    onSuccess: () => {
      setDraft(null);
      void qc.invalidateQueries({ queryKey: ['admin-categories'] });
    },
  });

  const all = categories.data ?? [];
  const groups = all.filter((c) => c.parentId === null);

  const submit = (e: FormEvent) => {
    e.preventDefault();
    if (draft) save.mutate(draft);
  };

  return (
    <section>
      <div className="title-row">
        <h1>Categories</h1>
        <button className="btn btn-primary" onClick={() => setDraft({ ...EMPTY })}>Add category</button>
      </div>
      <p className="muted">Categories in the same group count as “related” for matching. Deactivate rather than delete categories that are in use.</p>
      <ErrorBanner error={categories.error ?? save.error} />

      {draft && (
        <form className="card form-grid" onSubmit={submit}>
          <h2>{draft.id ? 'Edit category' : 'New category'}</h2>
          <label>Name<input value={draft.name} onChange={(e) => setDraft({ ...draft, name: e.target.value })} required minLength={2} maxLength={80} /></label>
          <label>Group
            <select value={draft.parentId ?? ''} onChange={(e) => setDraft({ ...draft, parentId: e.target.value ? Number(e.target.value) : null })}>
              <option value="">(Top-level group)</option>
              {groups.filter((g) => g.id !== draft.id).map((g) => <option key={g.id} value={g.id}>{g.name}</option>)}
            </select>
          </label>
          <label>Description<input value={draft.description} onChange={(e) => setDraft({ ...draft, description: e.target.value })} maxLength={300} /></label>
          <label>Sort order<input type="number" min={0} max={10000} value={draft.sortOrder} onChange={(e) => setDraft({ ...draft, sortOrder: Number(e.target.value) })} /></label>
          <label className="checkbox"><input type="checkbox" checked={draft.isActive} onChange={(e) => setDraft({ ...draft, isActive: e.target.checked })} /> Active (available in report forms)</label>
          <div className="row">
            <button className="btn btn-primary" type="submit" disabled={save.isPending}>{save.isPending ? 'Saving…' : 'Save'}</button>
            <button className="btn btn-ghost" type="button" onClick={() => setDraft(null)}>Cancel</button>
          </div>
        </form>
      )}

      {categories.isLoading ? <Loading /> : (
        <div className="table-wrap">
          <table>
            <thead><tr><th>Name</th><th>Group</th><th>Status</th><th>Order</th><th /></tr></thead>
            <tbody>
              {groups.flatMap((g) => [g, ...all.filter((c) => c.parentId === g.id)]).map((c) => (
                <tr key={c.id} className={c.parentId === null ? 'row-group' : ''}>
                  <td>{c.parentId === null ? <strong>{c.name}</strong> : <span className="indent">{c.name}</span>}</td>
                  <td>{c.parentName ?? '—'}</td>
                  <td><Badge value={c.isActive ? 'Active' : 'Inactive'} /></td>
                  <td>{c.sortOrder}</td>
                  <td>
                    <button className="btn btn-ghost small" onClick={() => setDraft({ id: c.id, name: c.name, description: c.description ?? '', parentId: c.parentId, isActive: c.isActive, sortOrder: c.sortOrder })}>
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
