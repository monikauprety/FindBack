import { useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import type { AuditEntry, PagedResult } from '@shared/api-types';
import { api, qs } from '../lib/api';
import { Empty, ErrorBanner, Loading, Pager, formatDateTime } from '../lib/ui';

export function AuditPage() {
  const [action, setAction] = useState('');
  const [entityType, setEntityType] = useState('');
  const [entityId, setEntityId] = useState('');
  const [filters, setFilters] = useState({ action: '', entityType: '', entityId: '' });
  const [page, setPage] = useState(1);
  const audit = useQuery({
    queryKey: ['audit', filters, page],
    queryFn: () => api<PagedResult<AuditEntry>>(`/api/admin/audit${qs({ ...filters, page })}`),
  });

  return (
    <section>
      <h1>Audit log</h1>
      <p className="muted">Administrative actions and significant changes with actor and time. Entries contain identifiers only — no report content or contact details.</p>
      <form className="filters" onSubmit={(e) => { e.preventDefault(); setPage(1); setFilters({ action: action.trim(), entityType: entityType.trim(), entityId: entityId.trim() }); }}>
        <input aria-label="Action prefix" placeholder="Action (e.g. report., user.)" value={action} onChange={(e) => setAction(e.target.value)} />
        <select aria-label="Entity type" value={entityType} onChange={(e) => setEntityType(e.target.value)}>
          <option value="">Any entity</option>
          {['User', 'Lost', 'Found', 'Claim', 'ReportFlag', 'Category', 'Location', 'ItemImage', 'MatchingConfiguration', 'BackgroundJob'].map((t) => <option key={t} value={t}>{t}</option>)}
        </select>
        <input aria-label="Entity id" placeholder="Entity id" value={entityId} onChange={(e) => setEntityId(e.target.value)} />
        <button className="btn btn-primary" type="submit">Filter</button>
      </form>
      <ErrorBanner error={audit.error} />
      {audit.isLoading ? <Loading /> : !audit.data?.items.length ? <Empty>No audit entries match.</Empty> : (
        <>
          <div className="table-wrap">
            <table>
              <thead><tr><th>Time</th><th>Actor</th><th>Action</th><th>Entity</th><th>Details</th></tr></thead>
              <tbody>
                {audit.data.items.map((a) => (
                  <tr key={a.id}>
                    <td>{formatDateTime(a.timestamp)}</td>
                    <td>{a.actorName ?? (a.actorUserId ? <code>{a.actorUserId.slice(0, 8)}</code> : 'system')}</td>
                    <td><code>{a.action}</code></td>
                    <td>{a.entityType} <code className="break">{a.entityId}</code></td>
                    <td className="small">{a.details ?? '—'}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
          <Pager page={page} totalPages={audit.data.totalPages} onChange={setPage} />
        </>
      )}
    </section>
  );
}
