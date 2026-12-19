import { useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import type { AppNotification } from '@shared/api-types';
import { notificationsApi } from '../lib/endpoints';
import { relativeTime } from '../lib/format';
import { Button, Empty, ErrorBox, Loading, Pager, reportPath, useTitle } from '../components/ui';

export function NotificationsPage() {
  useTitle('Notices');
  const navigate = useNavigate();
  const qc = useQueryClient();
  const [page, setPage] = useState(1);
  const q = useQuery({ queryKey: ['notifications', page], queryFn: () => notificationsApi.list(page) });

  const refresh = () => {
    void qc.invalidateQueries({ queryKey: ['notifications'] });
    void qc.invalidateQueries({ queryKey: ['unread-count'] });
    void qc.invalidateQueries({ queryKey: ['dashboard'] });
  };

  const open = async (n: AppNotification) => {
    if (!n.isRead) {
      await notificationsApi.markRead(n.id).catch(() => undefined);
      refresh();
    }
    const id = Number(n.relatedEntityId);
    const type = n.relatedEntityType === 'LostItem' || n.relatedEntityType === 'Lost' ? 'Lost' : n.relatedEntityType === 'FoundItem' || n.relatedEntityType === 'Found' ? 'Found' : null;
    if (n.relatedEntityType === 'Claim') navigate(`/claims/${id}`);
    else if (n.relatedEntityType === 'Match') navigate('/desk/matches');
    else if (type) navigate(n.type === 'CandidateMatch' ? `${reportPath(type, id)}/matches` : reportPath(type, id));
  };

  const items = q.data?.items ?? [];
  return (
    <div className="stack" style={{ maxWidth: 820 }}>
      <div className="spread">
        <h1>Notices</h1>
        {items.some((n) => !n.isRead) ? <Button variant="outline" onClick={async () => { await notificationsApi.markAllRead().catch(() => undefined); refresh(); }}>Mark all as read</Button> : null}
      </div>
      {q.isLoading ? <Loading /> : q.error ? <ErrorBox error={q.error} retry={() => void q.refetch()} /> : items.length === 0 ? (
        <Empty>No notices yet. Possible matches, claims and changes to your reports appear here.</Empty>
      ) : (
        <ul className="ledger">
          {items.map((n) => (
            <li key={n.id} style={n.isRead ? undefined : { boxShadow: 'inset 4px 0 0 var(--tag)' }}>
              <span className="ledger-ref">{relativeTime(n.createdAt)}</span>
              <button type="button" className="btn-plain" style={{ textAlign: 'left', background: 'none', border: 0, padding: 0, cursor: 'pointer', color: 'inherit', font: 'inherit' }} onClick={() => void open(n)}>
                <span className="ledger-title">{n.isRead ? '' : <span className="sr-only">Unread: </span>}{n.title}</span>
                <span className="small muted" style={{ display: 'block' }}>{n.message}</span>
              </button>
              <span />
            </li>
          ))}
        </ul>
      )}
      {q.data ? <Pager page={q.data.page} pages={q.data.totalPages} onPage={setPage} /> : null}
    </div>
  );
}
