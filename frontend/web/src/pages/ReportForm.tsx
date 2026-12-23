import { useEffect, useRef, useState } from 'react';
import { Link, useNavigate, useParams } from 'react-router-dom';
import { Controller, useForm, type FieldPath } from 'react-hook-form';
import { zodResolver } from '@hookform/resolvers/zod';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import type { FoundReportInput, IdentifierType, ItemType, LostReportInput, ReportDetail } from '@shared/api-types';
import { ApiError } from '../lib/api';
import { reportsApi } from '../lib/endpoints';
import { CONTACT_OPTIONS, holdingLabel, identifierLabel, looksLikeHomeAddress, toIsoDate } from '../lib/format';
import { reportSchema, type ReportFormValues } from '../lib/validation';
import { CategorySelect, PlacePicker } from '../components/Pickers';
import { Button, Choices, ErrorBox, FormAlert, Loading, Notice, TextArea, TextInput, reportPath, useTitle } from '../components/ui';
import { Icon } from '../components/Icon';
import { PhoneHint } from './Claims';

export function ReportChooserPage() {
  useTitle('New report');
  return (
    <div className="page-narrow stack">
      <h1>What happened?</h1>
      <div className="big-tags">
        <Link to="/report/lost/new" className="big-tag lost"><strong>I lost something</strong><span>We compare it with every found report from around that time.</span></Link>
        <Link to="/report/found/new" className="big-tag found"><strong>I found something</strong><span>Say where it is now and keep one detail to yourself.</span></Link>
      </div>
      <Notice>Five minutes of detail (brand, colour, marks, the date, roughly where) makes a match far more likely than a one-line description.</Notice>
      <p className="small muted">Looking for something that may already be reported? <Link to="/search">Search the register</Link> first.</p>
    </div>
  );
}

const SERVER_FIELDS: Record<string, FieldPath<ReportFormValues>> = {
  title: 'title', categoryid: 'categoryId', description: 'description', lostdate: 'eventDate', founddate: 'eventDate',
  color: 'color', brand: 'brand', model: 'model', material: 'material', size: 'size', identifyingmarks: 'identifyingMarks',
  'uniqueidentifier.value': 'identifierValue', holdinglocation: 'holdingLocation', withhelddetails: 'withheldDetails',
  questions: 'questions.0', placedetail: 'placeDetail', place: 'placeName',
};

function defaults(type: ItemType, r?: ReportDetail): ReportFormValues {
  return {
    type, title: r?.title ?? '', categoryId: r?.category.id ?? (undefined as unknown as number), description: r?.description ?? '',
    eventDate: r?.eventDate ?? toIsoDate(new Date()), color: r?.color ?? '', brand: r?.brand ?? '', model: r?.model ?? '',
    material: r?.material ?? '', size: r?.size ?? '', identifyingMarks: r?.identifyingMarks ?? '',
    identifierType: r?.uniqueIdentifierType ?? 'SerialNumber', identifierValue: '',
    placeId: r?.location?.isCurated ? r.location.id : null, placeName: r?.location?.name ?? '', placeArea: r?.location?.areaOrCity ?? '',
    placeDetail: r?.placeDetail ?? '', preferredContactMethod: r?.preferredContactMethod ?? 'InApp',
    holdingArrangement: r?.holdingArrangement ?? (type === 'Found' ? 'WithFinder' : undefined),
    holdingLocation: r?.holdingLocation ?? '', withheldDetails: r?.withheldDetails ?? '', questions: [0, 1, 2].map((i) => r?.questions[i] ?? ''),
  };
}

const blank = (s?: string | null) => (s && s.trim() ? s.trim() : null);

export function ReportFormPage() {
  const params = useParams();
  const type: ItemType = params.type === 'found' ? 'Found' : 'Lost';
  const id = params.id ? Number(params.id) : undefined;
  useTitle(id ? 'Edit report' : type === 'Lost' ? 'Report a lost item' : 'Report a found item');
  const navigate = useNavigate();
  const qc = useQueryClient();
  const existing = useQuery({ queryKey: ['report', type, id], queryFn: () => reportsApi.get(type, id!), enabled: !!id });
  const [error, setError] = useState<unknown>(null);
  const inFlight = useRef(false);
  const [clearId, setClearId] = useState(false);
  const { register, control, handleSubmit, reset, watch, setValue, setError: setFieldError, formState: { errors, isSubmitting } } =
    useForm<ReportFormValues>({ resolver: zodResolver(reportSchema), defaultValues: defaults(type) });

  useEffect(() => { if (existing.data) reset(defaults(type, existing.data)); }, [existing.data, reset, type]);

  const submit = handleSubmit(async (v) => {
    if (inFlight.current) return; // no duplicate reports from a double click
    inFlight.current = true;
    setError(null);
    const base = {
      title: v.title.trim(), categoryId: v.categoryId, description: v.description.trim(),
      color: blank(v.color), brand: blank(v.brand), model: blank(v.model), material: blank(v.material), size: blank(v.size),
      identifyingMarks: blank(v.identifyingMarks),
      uniqueIdentifier: v.identifierValue?.trim() ? { type: v.identifierType ?? 'Other', value: v.identifierValue.trim() } : null,
      clearUniqueIdentifier: clearId,
      place: v.placeId ? { locationId: v.placeId } : blank(v.placeName) || blank(v.placeArea) ? { name: blank(v.placeName), areaOrCity: blank(v.placeArea) } : null,
      placeDetail: blank(v.placeDetail), preferredContactMethod: v.preferredContactMethod,
    };
    try {
      let saved: ReportDetail;
      if (type === 'Lost') {
        const body: LostReportInput = { ...base, lostDate: v.eventDate };
        saved = id ? await reportsApi.updateLost(id, body) : await reportsApi.createLost(body);
      } else {
        const body: FoundReportInput = {
          ...base, foundDate: v.eventDate, holdingArrangement: v.holdingArrangement ?? 'WithFinder', holdingLocation: blank(v.holdingLocation),
          withheldDetails: blank(v.withheldDetails), questions: v.questions.map((x) => x.trim()).filter(Boolean),
        };
        saved = id ? await reportsApi.updateFound(id, body) : await reportsApi.createFound(body);
      }
      qc.setQueryData(['report', type, saved.id], saved);
      void qc.invalidateQueries({ queryKey: ['dashboard'] });
      navigate(id ? reportPath(type, saved.id) : `${reportPath(type, saved.id)}/photos?new=1`);
    } catch (e) {
      if (e instanceof ApiError) {
        for (const [k, m] of Object.entries(e.fieldErrors)) {
          const f = SERVER_FIELDS[k.toLowerCase()];
          if (f && m[0]) setFieldError(f, { message: m[0] });
        }
      }
      setError(e);
    } finally {
      inFlight.current = false;
    }
  });

  if (id && existing.isLoading) return <Loading />;
  if (id && existing.error) return <ErrorBox error={existing.error} retry={() => void existing.refetch()} />;
  const found = type === 'Found';
  const place = watch(['placeId', 'placeName', 'placeArea', 'placeDetail', 'holdingLocation']);
  const questions = watch('questions');
  const [title, categoryId, description, eventDate, holding] = watch(['title', 'categoryId', 'description', 'eventDate', 'holdingArrangement']);

  // Required answers, checked with the same thresholds as the validation rules, for the progress panel.
  const required = [
    { label: 'Short title', done: (title ?? '').trim().length >= 3, href: '#title' },
    { label: 'Category', done: !!categoryId, href: '#categoryId' },
    { label: 'Description', done: (description ?? '').trim().length >= 10, href: '#description' },
    { label: found ? 'Date found' : 'Date lost', done: /^\d{4}-\d{2}-\d{2}$/.test(eventDate ?? ''), href: '#eventDate' },
    ...(found ? [{ label: 'Where it is held', done: !!holding, href: '#sec-now' }, { label: 'A question for claimants', done: (questions?.[0] ?? '').trim().length >= 5, href: '#questions-0' }] : []),
  ];
  const doneCount = required.filter((r) => r.done).length;
  const sections = [
    { id: 'sec-item', label: 'The item' },
    { id: 'sec-details', label: 'Details' },
    { id: 'sec-number', label: 'Serial or ID number' },
    { id: 'sec-where', label: found ? 'Where you found it' : 'Where you lost it' },
    ...(found ? [{ id: 'sec-now', label: 'Where it is now' }, { id: 'sec-private', label: 'Questions for claimants' }] : []),
    { id: 'sec-contact', label: 'Contact' },
  ];
  const num = (sid: string) => String(sections.findIndex((x) => x.id === sid) + 1);
  const head = (sid: string, children: string, note?: string) => (
    <div className="form-section-head" id={sid}>
      <span className="form-section-n" aria-hidden="true">{num(sid)}</span>
      <h2>{children}</h2>
      {note ? <span className="form-section-note">{note}</span> : null}
    </div>
  );

  const meter = (
    <>
      <div className="meter" role="progressbar" aria-valuemin={0} aria-valuemax={required.length} aria-valuenow={doneCount} aria-label={`${doneCount} of ${required.length} required answers given`}>
        <span style={{ width: `${(doneCount / required.length) * 100}%` }} />
      </div>
      <p className="small"><strong>{doneCount} of {required.length}</strong> required answers given{doneCount === required.length ? '. Ready to file.' : '.'}</p>
    </>
  );

  return (
    <div className={`report-layout tone-${found ? 'found' : 'lost'}`}>
      <form onSubmit={submit} noValidate className="stack report-form">
        <h1>{id ? 'Edit report' : found ? 'Report a found item' : 'Report a lost item'}</h1>
        {!id ? <Notice>{found ? 'Thanks for handing this in. Describe it in general terms and keep one identifying detail to yourself, so the real owner can prove it is theirs.' : 'Only the first section is required. Fields marked "helps matching" make the biggest difference. You can come back and edit later.'}</Notice> : null}

        <div className="progress-inline">{meter}</div>

        <section className="form-section" aria-labelledby="sec-item">
          {head('sec-item', 'The item', 'Required')}
          <TextInput id="title" label="Short title" helps maxLength={120} placeholder={found ? 'Black wallet found on the 42 bus' : 'Black leather wallet'} error={errors.title?.message} {...register('title')} />
          <Controller control={control} name="categoryId" render={({ field }) => (
            <CategorySelect id="categoryId" label="Category" helps value={field.value ? String(field.value) : ''} onChange={(v) => field.onChange(v ? Number(v) : undefined)} error={errors.categoryId?.message} />
          )} />
          <TextArea id="description" label="Description" helps maxLength={2000} error={errors.description?.message}
            hint={found ? 'General terms only. Leave out names, card numbers and document numbers.' : 'What makes it yours: stickers, damage, what was inside, engravings.'} {...register('description')} />
          <TextInput id="eventDate" type="date" label={found ? 'Date found' : 'Date lost (best guess is fine)'} max={toIsoDate(new Date())} error={errors.eventDate?.message} {...register('eventDate')} />
        </section>

        <section className="form-section" aria-labelledby="sec-details">
          {head('sec-details', 'Details', 'Optional')}
          <div className="form-grid">
            <TextInput id="color" label="Colour" helps maxLength={60} error={errors.color?.message} {...register('color')} />
            <TextInput id="brand" label="Brand" helps maxLength={60} error={errors.brand?.message} {...register('brand')} />
            <TextInput id="model" label="Model" helps maxLength={60} error={errors.model?.message} {...register('model')} />
            <TextInput id="material" label="Material" helps maxLength={60} error={errors.material?.message} {...register('material')} />
            <TextInput id="size" label="Size" helps maxLength={60} error={errors.size?.message} {...register('size')} />
          </div>
          <TextArea id="identifyingMarks" label={found ? 'Visible marks (shown publicly)' : 'Distinguishing marks'} optional helps maxLength={500} error={errors.identifyingMarks?.message}
            hint={found ? 'Everyone can read this. Put the most telling detail in the private box further down instead.' : undefined} {...register('identifyingMarks')} />
        </section>

        <section className="form-section" aria-labelledby="sec-number">
          {head('sec-number', 'Serial, IMEI or document number', 'Optional · private')}
          <p className="private-note"><Icon name="shield" size={16} />For a bank card use only the last 4 digits. If both reports carry the same number, they go straight to the top of each other's list. It is stored scrambled, never shown to anyone, and never shown back to you in full.</p>
          {existing.data?.hasUniqueIdentifier && !clearId ? <Notice tone="ok">{`A ${identifierLabel[existing.data.uniqueIdentifierType ?? 'Other'].toLowerCase()} ending ${existing.data.uniqueIdentifierHint ?? ''} is on file. Type a new one to replace it.`}</Notice> : null}
          <Controller control={control} name="identifierType" render={({ field }) => (
            <Choices<IdentifierType> legend="Type of number" name="identifierType" value={field.value} onChange={field.onChange}
              options={(['SerialNumber', 'Imei', 'DocumentNumber', 'Other'] as const).map((v) => ({ value: v, label: identifierLabel[v] }))} />
          )} />
          <TextInput id="identifierValue" label="Number" optional className="mono" autoComplete="off" spellCheck={false} maxLength={80} error={errors.identifierValue?.message} {...register('identifierValue')} />
          {existing.data?.hasUniqueIdentifier ? <label className="checkline"><input type="checkbox" checked={clearId} onChange={(e) => setClearId(e.target.checked)} /><span>Remove the number on file</span></label> : null}
        </section>

        <section className="form-section" aria-labelledby="sec-where">
          {head('sec-where', found ? 'Where you found it' : 'Where you lost it', 'Optional · helps matching')}
          <PlacePicker value={{ placeId: place[0] ?? null, placeName: place[1] ?? '', placeArea: place[2] ?? '' }}
            onChange={(p) => { setValue('placeId', p.placeId); setValue('placeName', p.placeName); setValue('placeArea', p.placeArea); }} />
          <TextInput id="placeDetail" label="More about the spot" optional placeholder="second floor, by the lifts" maxLength={200} hint="Everyone can read this. Leave out home addresses." {...register('placeDetail')} />
          {looksLikeHomeAddress(place[1], place[2], place[3]) ? <Notice tone="warn" title="Is this a home address?">The listing is public. Name a nearby street corner, stop or landmark instead.</Notice> : null}
        </section>

        {found ? (
          <>
            <section className="form-section" aria-labelledby="sec-now">
              {head('sec-now', 'Where it is now', 'Required')}
              <Controller control={control} name="holdingArrangement" render={({ field }) => (
                <Choices legend="Held by" name="holding" value={field.value} onChange={field.onChange}
                  options={(['WithFinder', 'HandedToOffice', 'HandedToSecurity', 'Other'] as const).map((v) => ({ value: v, label: holdingLabel[v] }))} />
              )} />
              {errors.holdingArrangement ? <span className="field"><span className="error" role="alert"><Icon name="cross" size={14} />{errors.holdingArrangement.message}</span></span> : null}
              <TextInput id="holdingLocation" label="Kept at (shown publicly)" optional placeholder="Library front desk" maxLength={200} hint="A desk or office, not your home address." error={errors.holdingLocation?.message} {...register('holdingLocation')} />
              {looksLikeHomeAddress(place[4]) ? <Notice tone="warn" title="Is this a home address?">The listing is public. Write “with me” and agree on a public meeting place later.</Notice> : null}
            </section>
            <section className="form-section" aria-labelledby="sec-private">
              {head('sec-private', 'Telling the real owner apart', 'Required')}
              <TextArea id="withheldDetails" label="Private detail (only you see this)" optional maxLength={500} placeholder="A name on a card inside; a sticker on the back"
                hint="Never shown to others and never used for matching. Compare it with what a claimant tells you." error={errors.withheldDetails?.message} {...register('withheldDetails')} />
              <p className="small muted">Everyone who claims the item must answer your questions, and you judge each answer. Ask things that only the owner can know, that the listing and photos do not give away, and that are hard to guess.</p>
              {[0, 1, 2].map((i) => (
                <TextInput key={i} id={`questions-${i}`} label={`Question ${i + 1}`} optional={i > 0} maxLength={200}
                  placeholder={['What is in the front pocket?', 'What is written on the inside?', 'Where exactly did you lose it?'][i]}
                  error={errors.questions?.[i]?.message} {...register(`questions.${i}`)} />
              ))}
            </section>
          </>
        ) : null}

        <section className="form-section" aria-labelledby="sec-contact">
          {head('sec-contact', 'Contact')}
          <Controller control={control} name="preferredContactMethod" render={({ field }) => (
            <Choices legend="If you accept a claim, share my" name="contact" value={field.value} onChange={field.onChange}
              options={CONTACT_OPTIONS} />
          )} />
          <PhoneHint method={watch('preferredContactMethod')} />
          <p className="private-note"><Icon name="shield" size={16} />Nothing in this section appears on the listing. Once you accept a claim, you and the other person can always write to each other in FindBack. A phone number is shared only after you verified it on your account page.</p>
        </section>

        <FormAlert error={error} onRetry={() => void submit()} retrying={isSubmitting} />
        <div className="row form-actions">
          <Button type="submit" busy={isSubmitting} variant={found ? 'found' : 'lost'}>{isSubmitting ? 'Saving' : id ? 'Save changes' : 'File report and add photos'}</Button>
          <Link to={id ? reportPath(type, id) : '/desk'}>Cancel</Link>
        </div>
      </form>

      <aside className="report-aside" aria-label="Form progress">
        <div className="aside-card progress-card">
          <h2 className="aside-title">Required answers</h2>
          {meter}
          <ul className="check-list">
            {required.map((r) => (
              <li key={r.label} className={r.done ? 'is-done' : undefined}>
                <Icon name={r.done ? 'check' : 'plus'} size={14} /><a href={r.href}>{r.label}</a>{r.done ? <span className="sr-only"> (done)</span> : null}
              </li>
            ))}
          </ul>
          <h2 className="aside-title">Sections</h2>
          <ol className="section-nav">
            {sections.map((x) => <li key={x.id}><a href={`#${x.id}`}><span className="mono">{num(x.id)}</span> {x.label}</a></li>)}
          </ol>
        </div>
      </aside>
    </div>
  );
}
