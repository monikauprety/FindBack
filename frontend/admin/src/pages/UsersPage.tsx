import { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Link } from 'react-router-dom';
import type { AccountState, AdminUser, PagedResult } from '@shared/api-types';
import { api, qs } from '../lib/api';
import { useAuth } from '../lib/auth';
import { Badge, Empty, ErrorBanner, Loading, Pager, ReasonForm, formatDate } from '../lib/ui';

export function UsersPage() {
  const { user: me } = useAuth();
  const qc = useQueryClient();
  const [q, setQ] = useState('');
  const [search, setSearch] = useState('');
  const [state, setState] = useState<AccountState | ''>('');
  const [page, setPage] = useState(1);
  const [acting, setActing] = useState<{ id: string; action: 'deactivate' | 'remove-content' | 'delete' } | null>(null);

  const users = useQuery({
    queryKey: ['users', search, state, page],
    queryFn: () => api<PagedResult<AdminUser>>(`/api/admin/users${qs({ q: search, state, page })}`),
  });

  const mutate = useMutation({
    mutationFn: ({ id, action, reason }: { id: string; action: 'deactivate' | 'remove-content' | 'reactivate' | 'delete'; reason?: string }) =>
      api(`/api/admin/users/${id}/${action}`, { method: 'POST', json: reason ? { reason } : {} }),
    onSuccess: () => {
      setActing(null);
      void qc.invalidateQueries({ queryKey: ['users'] });
    },
  });

  return (
    <section>
      <h1>User accounts</h1>
      <form
        className="filters"
        onSubmit={(e) => {
          e.preventDefault();
          setPage(1);
          setSearch(q.trim());
        }}
      >
        <input aria-label="Search by name or email" placeholder="Search name or email" value={q} onChange={(e) => setQ(e.target.value)} />
        <select aria-label="Account state" value={state} onChange={(e) => { setPage(1); setState(e.target.value as AccountState | ''); }}>
          <option value="">All states</option>
          <option value="Active">Active</option>
          <option value="PendingVerification">Pending verification</option>
          <option value="Deactivated">Deactivated</option>
          <option value="Deleted">Deleted</option>
        </select>
        <button className="btn btn-primary" type="submit">Search</button>
      </form>
      <ErrorBanner error={users.error ?? mutate.error} />
      {users.isLoading ? (
        <Loading />
      ) : !users.data?.items.length ? (
        <Empty>No users match these filters.</Empty>
      ) : (
        <>
          <div className="table-wrap">
            <table>
              <thead>
                <tr><th>Name</th><th>Email</th><th>Phone</th><th>State</th><th>Roles</th><th>Reports</th><th>Joined</th><th>Actions</th></tr>
              </thead>
              <tbody>
                {users.data.items.map((u) => (
                  <tr key={u.id}>
                    <td>{u.fullName}</td>
                    <td className="break">{u.email}</td>
                    <td>{u.phoneNumber ?? '—'}</td>
                    <td>
                      <Badge value={u.accountState} />
                      {u.deactivationReason && <div className="muted small">{u.deactivationReason}</div>}
                    </td>
                    <td>{u.roles.join(', ')}</td>
                    <td>{u.lostReports} lost · {u.foundReports} found<br /><Link to={`/claims?claimantId=${u.id}`}>Claims</Link></td>
                    <td>{formatDate(u.createdAt)}</td>
                    <td className="actions">
                      {u.id === me?.id ? (
                        <span className="muted small">You</span>
                      ) : acting?.id === u.id ? (
                        acting.action === 'deactivate' ? (
                          <ReasonForm label="Reason for deactivation. Also removes their open reports and ends their claims." submitLabel="Deactivate" danger busy={mutate.isPending}
                            onSubmit={(reason) => mutate.mutate({ id: u.id, action: 'deactivate', reason })} onCancel={() => setActing(null)} />
                        ) : acting.action === 'remove-content' ? (
                          <ReasonForm label="Remove all open reports and end all claims of this user. Reason (shown to them on each report):" submitLabel="Remove all content" danger busy={mutate.isPending}
                            onSubmit={(reason) => mutate.mutate({ id: u.id, action: 'remove-content', reason })} onCancel={() => setActing(null)} />
                        ) : (
                          <div className="reason-form">
                            <p>Delete this account and anonymise its data? Use only for a verified deletion request. This cannot be undone.</p>
                            <div className="row">
                              <button className="btn btn-danger" disabled={mutate.isPending} onClick={() => mutate.mutate({ id: u.id, action: 'delete' })}>Delete account</button>
                              <button className="btn btn-ghost" onClick={() => setActing(null)}>Cancel</button>
                            </div>
                          </div>
                        )
                      ) : u.accountState === 'Deleted' ? null : (
                        <div className="row">
                          {u.accountState === 'Deactivated' ? (
                            <button className="btn" onClick={() => mutate.mutate({ id: u.id, action: 'reactivate' })}>Reactivate</button>
                          ) : (
                            <button className="btn" onClick={() => setActing({ id: u.id, action: 'deactivate' })}>Deactivate</button>
                          )}
                          <button className="btn btn-ghost" onClick={() => setActing({ id: u.id, action: 'remove-content' })}>Remove content…</button>
                          <button className="btn btn-ghost" onClick={() => setActing({ id: u.id, action: 'delete' })}>Delete…</button>
                        </div>
                      )}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
          <Pager page={page} totalPages={users.data.totalPages} onChange={setPage} />
        </>
      )}
    </section>
  );
}
