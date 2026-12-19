import { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import type { Job, JobStatus, PagedResult } from '@shared/api-types';
import { api, qs } from '../lib/api';
import { Badge, Empty, ErrorBanner, Loading, Pager, formatDateTime } from '../lib/ui';

export function JobsPage() {
  const qc = useQueryClient();
  const [status, setStatus] = useState<JobStatus | ''>('Failed');
  const [page, setPage] = useState(1);
  const jobs = useQuery({ queryKey: ['jobs', status, page], queryFn: () => api<PagedResult<Job>>(`/api/admin/jobs${qs({ status, page })}`) });
  const retry = useMutation({
    mutationFn: (id: number) => api(`/api/admin/jobs/${id}/retry`, { method: 'POST', json: {} }),
    onSuccess: () => void qc.invalidateQueries({ queryKey: ['jobs'] }),
  });

  return (
    <section>
      <h1>Background jobs</h1>
      <p className="muted">Matching runs in the background after a report is saved. Failed jobs are retried automatically with back-off; after the final attempt they appear here. Undeliverable emails are listed for monitoring only.</p>
      <div className="filters">
        <select aria-label="Job status" value={status} onChange={(e) => { setPage(1); setStatus(e.target.value as JobStatus | ''); }}>
          <option value="Failed">Failed</option>
          <option value="Pending">Pending</option>
          <option value="Running">Running</option>
          <option value="Succeeded">Succeeded</option>
          <option value="">All</option>
        </select>
        <button className="btn btn-ghost" onClick={() => void jobs.refetch()}>Refresh</button>
      </div>
      <ErrorBanner error={jobs.error ?? retry.error} />
      {jobs.isLoading ? <Loading /> : !jobs.data?.items.length ? <Empty>No jobs with this status.</Empty> : (
        <>
          <div className="table-wrap">
            <table>
              <thead><tr><th>#</th><th>Type</th><th>Payload</th><th>Status</th><th>Attempts</th><th>Created</th><th>Completed</th><th>Last error</th><th /></tr></thead>
              <tbody>
                {jobs.data.items.map((j) => (
                  <tr key={j.id}>
                    <td>{j.id}</td><td>{j.jobType}</td><td><code>{j.payload}</code></td><td><Badge value={j.status} /></td><td>{j.attempts}</td>
                    <td>{formatDateTime(j.createdAt)}</td><td>{formatDateTime(j.completedAt)}</td>
                    <td className="break small">{j.lastError ?? '—'}</td>
                    <td>{j.status === 'Failed' && j.jobType !== 'send-email' && (
                      <button className="btn btn-ghost small" disabled={retry.isPending} onClick={() => retry.mutate(j.id)}>Retry</button>
                    )}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
          <Pager page={page} totalPages={jobs.data.totalPages} onChange={setPage} />
        </>
      )}
    </section>
  );
}
