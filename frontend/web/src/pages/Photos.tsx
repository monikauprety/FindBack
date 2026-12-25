import { useRef, useState, type ChangeEvent } from 'react';
import { Link, useSearchParams } from 'react-router-dom';
import { useQuery } from '@tanstack/react-query';
import { errorText } from '../lib/api';
import { reportsApi } from '../lib/endpoints';
import { BackLink, Button, ErrorBox, Loading, Notice, Photo, reportPath, useTitle } from '../components/ui';
import { Icon } from '../components/Icon';
import { useReportParams } from './ReportDetail';

const MAX = 6;
/** The seeded category group "Documents & cards" (CategoryRules.cs in the API). */
const DOCUMENTS = 2;
const MAX_BYTES = 5 * 1024 * 1024;

/** Downscales large photos in the browser before upload (keeps files small; the server strips metadata). */
export async function shrink(file: File, maxSide = 1600): Promise<File> {
  if (!/^image\/(jpeg|png)$/.test(file.type)) return file;
  try {
    const bitmap = await createImageBitmap(file, { imageOrientation: 'from-image' });
    const scale = Math.min(1, maxSide / Math.max(bitmap.width, bitmap.height));
    // A phone stores a sideways JPEG plus a note to turn it. The server drops that note, so turn the picture here.
    if (scale === 1 && file.size <= MAX_BYTES && file.type === 'image/png') return file;
    const canvas = document.createElement('canvas');
    canvas.width = Math.round(bitmap.width * scale);
    canvas.height = Math.round(bitmap.height * scale);
    canvas.getContext('2d')!.drawImage(bitmap, 0, 0, canvas.width, canvas.height);
    const blob = await new Promise<Blob | null>((r) => canvas.toBlob(r, 'image/jpeg', 0.82));
    return blob ? new File([blob], file.name.replace(/\.\w+$/, '') + '.jpg', { type: 'image/jpeg' }) : file;
  } catch {
    return file;
  }
}

export function PhotosPage() {
  useTitle('Photos');
  const { type, id } = useReportParams();
  const [params] = useSearchParams();
  const justFiled = params.get('new') === '1';
  const q = useQuery({ queryKey: ['report', type, id], queryFn: () => reportsApi.get(type, id) });
  const [ack, setAck] = useState(false);
  const [busy, setBusy] = useState(0);
  const [error, setError] = useState<string | null>(null);
  const input = useRef<HTMLInputElement>(null);

  if (q.isLoading) return <Loading />;
  if (q.error || !q.data) return <ErrorBox error={q.error} />;
  const images = q.data.images;
  const left = MAX - images.length;
  const isDocument = q.data.category.id === DOCUMENTS || q.data.category.parentId === DOCUMENTS;

  const upload = async (e: ChangeEvent<HTMLInputElement>) => {
    const files = Array.from(e.target.files ?? []).slice(0, left);
    e.target.value = '';
    setError(null);
    setBusy(files.length);
    try {
      for (const f of files) {
        if (!/^image\/(jpeg|png)$/.test(f.type)) throw new Error('Only JPEG and PNG photos can be added.');
        const small = await shrink(f);
        if (small.size > MAX_BYTES) throw new Error(`${f.name} is larger than 5 MB.`);
        await reportsApi.uploadImage(type, id, small);
        setBusy((n) => n - 1);
      }
    } catch (err) {
      setError(err instanceof Error && !('status' in err) ? err.message : errorText(err));
    } finally {
      setBusy(0);
      void q.refetch();
    }
  };

  const remove = async (imageId: string) => {
    if (!window.confirm('Remove this photo?')) return;
    try {
      await reportsApi.deleteImage(type, id, imageId);
      void q.refetch();
    } catch (err) {
      setError(errorText(err));
    }
  };

  return (
    <div className="stack" style={{ maxWidth: 760 }}>
      <BackLink to={reportPath(type, id)}>Back to the report</BackLink>
      {justFiled ? <Notice tone="ok" title="Report filed">The register is being checked in the background. You get a notice if a possible match turns up.</Notice> : null}
      <h1>Photos <span className="mono muted small">{images.length}/{MAX}</span></h1>
      <div className="sheet stack">
        <h2>Before you choose a photo</h2>
        <ul>
          <li>Photograph the item on its own, on a plain surface.</li>
          <li>Crop or cover faces, addresses, ID and card numbers, and anything else personal.</li>
          {type === 'Found' ? <li>Do not show the detail you are keeping private.</li> : null}
          {isDocument ? <li><strong>This is a document or card: cover the photo, the name and the number.</strong> We show these photos only to someone whose claim you have accepted.</li> : null}
          <li>Location data stored inside photos is removed when they are uploaded.</li>
        </ul>
        {!ack ? <Button variant="outline" onClick={() => setAck(true)}>Understood</Button> : null}
      </div>
      {error ? <Notice tone="bad">{error}</Notice> : null}
      {ack && left > 0 ? (
        <div className="row">
          <input ref={input} type="file" accept="image/jpeg,image/png" multiple hidden onChange={upload} />
          <Button busy={busy > 0} onClick={() => input.current?.click()}><Icon name="camera" size={18} />{busy > 0 ? `Uploading ${busy}` : 'Choose photos'}</Button>
          <span className="small muted">JPEG or PNG, up to 5 MB each.</span>
        </div>
      ) : null}
      {left <= 0 ? <Notice>This report has the maximum of {MAX} photos.</Notice> : null}
      <div className="row" style={{ alignItems: 'flex-start' }}>
        {images.map((img, i) => (
          <figure key={img.id} className="photo-tile" style={{ margin: 0 }}>
            <Photo path={img.url} alt={`Photo ${i + 1}`} className="thumb" />
            <Button variant="plain" onClick={() => remove(img.id)}>Remove</Button>
          </figure>
        ))}
      </div>
      <p><Link className="btn" to={reportPath(type, id)}>Done</Link></p>
    </div>
  );
}
