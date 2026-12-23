import { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Link, useParams } from 'react-router-dom';
import type { ReportDetail, StatusHistoryEntry } from '@shared/api-types';
import { api } from '../lib/api';
import { AuthImage, Badge, ErrorBanner, Loading, ReasonForm, formatDate, formatDateTime } from '../lib/ui';

export function ReportDetailPage() {
  const { type = 'lost', id = '0' } = useParams();
  const qc = useQueryClient();
  const [removing, setRemoving] = useState(false);
  const [removingImage, setRemovingImage] = useState<string | null>(null);
  const key = ['admin-report', type, id];

  const report = useQuery({ queryKey: key, queryFn: () => api<ReportDetail>(`/api/admin/reports/${type}/${id}`) });
  const history = useQuery({ queryKey: [...key, 'history'], queryFn: () => api<StatusHistoryEntry[]>(`/api/admin/reports/${type}/${id}/history`) });

  const refresh = () => {
    void qc.invalidateQueries({ queryKey: key });
    void qc.invalidateQueries({ queryKey: ['admin-reports'] });
  };
  const remove = useMutation({
    mutationFn: (reason: string) => api(`/api/admin/reports/${type}/${id}/remove`, { method: 'POST', json: { reason } }),
    onSuccess: () => { setRemoving(false); refresh(); },
  });
  const restore = useMutation({
    mutationFn: () => api(`/api/admin/reports/${type}/${id}/restore`, { method: 'POST', json: {} }),
    onSuccess: refresh,
  });
  const removeImage = useMutation({
    mutationFn: ({ imageId, reason }: { imageId: string; reason: string }) => api(`/api/admin/images/${imageId}/remove`, { method: 'POST', json: { reason } }),
    onSuccess: () => { setRemovingImage(null); refresh(); },
  });

  if (report.isLoading) return <Loading />;
  if (!report.data) return <ErrorBanner error={report.error} />;
  const r = report.data;

  const fields: [string, string | null | undefined][] = [
    ['Category', r.category.name],
    [r.type === 'Lost' ? 'Date lost' : 'Date found', formatDate(r.eventDate)],
    ['Place', r.location ? `${r.location.name}${r.location.areaOrCity ? `, ${r.location.areaOrCity}` : ''}` : null],
    ['Place detail', r.placeDetail],
    ['Colour', r.color], ['Brand', r.brand], ['Model', r.model], ['Material', r.material], ['Size', r.size],
    ['Identifying marks', r.identifyingMarks],
    ['Unique identifier', r.hasUniqueIdentifier ? `${r.uniqueIdentifierType} recorded (stored only as a keyed hash)` : null],
    ['Holding arrangement', r.holdingArrangement], ['Held at', r.holdingLocation],
    ['Questions for claimants', r.questions.join(' · ')], ['Withheld details (private)', r.withheldDetails],
    ['Preferred contact', r.preferredContactMethod],
    ['Created', formatDateTime(r.createdAt)], ['Updated', formatDateTime(r.updatedAt)],
    ['Moderation note', r.moderationNote],
  ];

  return (
    <section>
      <p><Link to="/reports">← All reports</Link></p>
      <div className="title-row">
        <h1>{r.title}</h1>
        <Badge value={r.status} />
        {r.hiddenPendingReview && <span className="muted">Hidden until its flags are reviewed ·</span>}
        <span className="muted">{r.type} report #{r.id}</span>
        <Link to={`/claims?itemType=${r.type}&itemId=${r.id}`}>Claims on this report</Link>
      </div>
      <ErrorBanner error={remove.error ?? restore.error ?? removeImage.error} />

      <div className="grid-2">
        <div className="card">
          <h2>Description</h2>
          <p className="prewrap">{r.description || '—'}</p>
          <dl className="fields">
            {fields.filter(([, v]) => v).map(([k, v]) => (
              <div key={k}><dt>{k}</dt><dd>{v}</dd></div>
            ))}
          </dl>
        </div>

        <div className="card">
          <h2>Moderation</h2>
          {r.status === 'Removed' ? (
            <button className="btn btn-primary" disabled={restore.isPending} onClick={() => restore.mutate()}>Restore report</button>
          ) : removing ? (
            <ReasonForm label="Reason for removal (sent to the owner and recorded in the audit log)" submitLabel="Remove report" danger
              busy={remove.isPending} onSubmit={(reason) => remove.mutate(reason)} onCancel={() => setRemoving(false)} />
          ) : (
            <button className="btn btn-danger" onClick={() => setRemoving(true)}>Remove report…</button>
          )}

          <h2>Images ({r.images.length})</h2>
          {r.images.length === 0 && <p className="muted">No images.</p>}
          <div className="images">
            {r.images.map((img) => (
              <figure key={img.id}>
                <AuthImage path={img.url} alt={`Photo for ${r.title}`} />
                {removingImage === img.id ? (
                  <ReasonForm label="Why is this image unsafe?" submitLabel="Remove image" danger busy={removeImage.isPending}
                    onSubmit={(reason) => removeImage.mutate({ imageId: img.id, reason })} onCancel={() => setRemovingImage(null)} />
                ) : (
                  <button className="btn btn-ghost small" onClick={() => setRemovingImage(img.id)}>Remove unsafe image</button>
                )}
              </figure>
            ))}
          </div>

          <h2>Status history</h2>
          {history.isLoading ? <Loading /> : (
            <ol className="timeline">
              {history.data?.map((h, i) => (
                <li key={i}>
                  <Badge value={h.toStatus} /> <span className="muted">{formatDateTime(h.changedAt)}</span>
                  {h.note && <div className="small">{h.note}</div>}
                </li>
              ))}
            </ol>
          )}
        </div>
      </div>
    </section>
  );
}
