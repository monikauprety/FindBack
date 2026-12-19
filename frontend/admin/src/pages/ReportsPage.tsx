import { useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { Link } from 'react-router-dom';
import type { AdminReport, ItemType, PagedResult, ReportStatus } from '@shared/api-types';
import { api, qs } from '../lib/api';
import { Badge, Empty, ErrorBanner, Loading, Pager, formatDate } from '../lib/ui';

const STATUSES: ReportStatus[] = ['Active', 'Matched', 'Claimed', 'Recovered', 'Withdrawn', 'Removed'];

export function ReportsPage() {
  const [type, setType] = useState<ItemType | ''>('');
  const [status, setStatus] = useState<ReportStatus | ''>('');
  const [flaggedOnly, setFlaggedOnly] = useState(false);
  const [q, setQ] = useState('');
  const [search, setSearch] = useState('');
  const [page, setPage] = useState(1);

  const reports = useQuery({
    queryKey: ['admin-reports', type, status, flaggedOnly, search, page],
    queryFn: () => api<PagedResult<AdminReport>>(`/api/admin/reports${qs({ type, status, flaggedOnly, q: search, page })}`),
  });

  return (
    <section>
      <h1>Reports</h1>
      <form className="filters" onSubmit={(e) => { e.preventDefault(); setPage(1); setSearch(q.trim()); }}>
        <input aria-label="Keyword" placeholder="Keyword" value={q} onChange={(e) => setQ(e.target.value)} />
        <select aria-label="Type" value={type} onChange={(e) => { setPage(1); setType(e.target.value as ItemType | ''); }}>
          <option value="">Lost and found</option>
          <option value="Lost">Lost</option>
          <option value="Found">Found</option>
        </select>
        <select aria-label="Status" value={status} onChange={(e) => { setPage(1); setStatus(e.target.value as ReportStatus | ''); }}>
          <option value="">Any status</option>
          {STATUSES.map((s) => <option key={s} value={s}>{s}</option>)}
        </select>
        <label className="checkbox">
          <input type="checkbox" checked={flaggedOnly} onChange={(e) => { setPage(1); setFlaggedOnly(e.target.checked); }} /> Flagged only
        </label>
        <button className="btn btn-primary" type="submit">Search</button>
      </form>
      <ErrorBanner error={reports.error} />
      {reports.isLoading ? (
        <Loading />
      ) : !reports.data?.items.length ? (
        <Empty>No reports match these filters.</Empty>
      ) : (
        <>
          <div className="table-wrap">
            <table>
              <thead>
                <tr><th>Title</th><th>Type</th><th>Category</th><th>Status</th><th>Date</th><th>Owner</th><th>Flags</th><th>Images</th></tr>
              </thead>
              <tbody>
                {reports.data.items.map((r) => (
                  <tr key={`${r.type}-${r.id}`} className={r.pendingFlags > 0 ? 'row-alert' : ''}>
                    <td><Link to={`/reports/${r.type.toLowerCase()}/${r.id}`}>{r.title}</Link></td>
                    <td>{r.type}</td>
                    <td>{r.categoryName}</td>
                    <td><Badge value={r.status} /></td>
                    <td>{formatDate(r.eventDate)}</td>
                    <td>{r.ownerName}</td>
                    <td>{r.pendingFlags || '—'}</td>
                    <td>{r.imageCount}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
          <Pager page={page} totalPages={reports.data.totalPages} onChange={setPage} />
        </>
      )}
    </section>
  );
}
