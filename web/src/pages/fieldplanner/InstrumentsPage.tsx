/**
 * Team Planner, "Instruments" (docs/field-planner.md, "Measuring instruments"; Franz, 2026-12-07):
 * the measuring instruments of the company, who has which one, shown like the items of a game
 * (one slot per instrument with its name and a bar for the calibration left), and the list with
 * filters. Everybody takes and returns an instrument by typing its inventory number (no scanning:
 * "scan geht nicht"). Managers send several to calibration at once, enter calibrations and change
 * instruments; master admins import the SharePoint export. Team Planner leads the list; the Excel
 * download has the columns of the SharePoint list to bring it up to date every few months.
 */
import { useCallback, useEffect, useMemo, useRef, useState, type PointerEvent as ReactPointerEvent } from 'react';
import {
  ApiError, calibrationLeft, instrumentKey, instruments, inventories, isLent,
  type CalibrationKind, type CalibrationState, type Instrument, type InstrumentDetail, type InstrumentImportResult, type InstrumentInput, type InstrumentList, type InstrumentStatus,
} from '../../lib/api';
import { errorText, useT } from '../../i18n';
import { useDay } from './Timeline';

const code = (e: unknown) => (e instanceof ApiError ? e.code : 'unknown');
const today = () => new Date().toISOString().slice(0, 10);

type View = 'inventory' | 'list';
type CalFilter = 'all' | CalibrationState | 'away';
type StatusFilter = 'active' | 'storage' | 'lent' | InstrumentStatus | 'any';

const STATUSES: InstrumentStatus[] = ['Ok', 'AtCalibration', 'OutOfService', 'Lost', 'Retired'];
const KINDS: CalibrationKind[] = ['Unknown', 'Accredited', 'Traceable', 'NotRequired'];

/** The badge of an instrument's calibration. */
function CalibrationBadge({ i }: { i: Instrument }) {
  const t = useT();
  const x = t.fieldPlanner.instruments;
  if (i.status === 'AtCalibration') return <span className="status status-deactivated">{x.status.AtCalibration}</span>;
  const kind = { NotRequired: 'status-deactivated', Missing: 'status-invited', Valid: 'status-active', DueSoon: 'status-invited', Expired: 'status-error' }[i.calibration];
  const text = i.calibration === 'DueSoon' && i.days !== null ? x.inDays(i.days)
    : i.calibration === 'Expired' && i.days !== null ? x.agoDays(-i.days)
      : x.calibration[i.calibration];
  return <span className={`status ${kind}`}>{text}</span>;
}

/** Where an instrument is now, in a few words. */
function whereText(i: Instrument, x: ReturnType<typeof useT>['fieldPlanner']['instruments']) {
  if (i.status === 'AtCalibration') return [x.status.AtCalibration, i.location].filter(Boolean).join(' · ');
  if (i.status !== 'Ok') return x.status[i.status];
  if (i.holder) return [i.holder, i.location].filter(Boolean).join(' · ');
  return i.location || i.storage || x.storageUnknown;
}

/** Whole days since an instrument was taken (the small number in the corner of a slot). */
function heldDays(i: Instrument): number | null {
  if (!i.takenOn || !isLent(i)) return null;
  return Math.max(0, Math.floor((Date.now() - Date.parse(i.takenOn)) / 86_400_000));
}

/**
 * Dragging a slot (Franz, 2026-12-07: "per drag and drop ausleihen und zurückgeben"): onto a person's card
 * takes it for that person (from the cabinet or from a colleague), onto a storage card returns it there.
 * Pointer events, so mouse and touch work alike; on touch the slot is held a moment first, so that the page
 * still scrolls under a finger that only swipes.
 */
let lastDragEnd = 0;
const dragJustEnded = () => Date.now() - lastDragEnd < 300;

function useSlotDrag(onDrop: (i: Instrument, target: string) => void) {
  const drop = useRef(onDrop);
  drop.current = onDrop;
  return useCallback((e: ReactPointerEvent<HTMLElement>, i: Instrument) => {
    if (e.button !== 0) return;
    const slot = e.currentTarget;
    const startX = e.clientX;
    const startY = e.clientY;
    const touch = e.pointerType !== 'mouse';
    let ready = !touch;
    let ghost: HTMLElement | null = null;
    let over: HTMLElement | null = null;
    const hold = touch ? window.setTimeout(() => { ready = true; slot.classList.add('is-held'); navigator.vibrate?.(15); }, 280) : 0;
    const targetAt = (x: number, y: number) => {
      if (ghost) ghost.style.display = 'none';
      const el = document.elementFromPoint(x, y)?.closest<HTMLElement>('[data-drop]') ?? null;
      if (ghost) ghost.style.display = '';
      return el;
    };
    const blockScroll = (ev: TouchEvent) => { if (ready) ev.preventDefault(); };
    const move = (ev: PointerEvent) => {
      const far = Math.abs(ev.clientX - startX) + Math.abs(ev.clientY - startY) > 6;
      if (!ready) { if (far) end(); return; }
      if (!ghost && !far) return;
      if (!ghost) {
        ghost = slot.cloneNode(true) as HTMLElement;
        const r = slot.getBoundingClientRect();
        Object.assign(ghost.style, { width: `${r.width}px`, height: `${r.height}px` });
        ghost.classList.add('instrument-ghost');
        document.body.appendChild(ghost);
        document.body.classList.add('instrument-dragging');
        slot.classList.add('is-dragged');
      }
      ghost.style.transform = `translate(${ev.clientX - 30}px, ${ev.clientY - 30}px) rotate(-3deg)`;
      const el = targetAt(ev.clientX, ev.clientY);
      if (el !== over) { over?.classList.remove('is-drop-over'); el?.classList.add('is-drop-over'); over = el; }
    };
    const up = (ev: PointerEvent) => {
      const target = ghost ? targetAt(ev.clientX, ev.clientY)?.dataset.drop ?? null : null;
      const dragged = ghost !== null;
      end();
      if (dragged) {
        lastDragEnd = Date.now();
        if (target) drop.current(i, target);
      }
    };
    function end() {
      window.clearTimeout(hold);
      document.removeEventListener('pointermove', move);
      document.removeEventListener('pointerup', up);
      document.removeEventListener('pointercancel', end);
      document.removeEventListener('touchmove', blockScroll);
      ghost?.remove();
      over?.classList.remove('is-drop-over');
      document.body.classList.remove('instrument-dragging');
      slot.classList.remove('is-dragged', 'is-held');
    }
    document.addEventListener('pointermove', move);
    document.addEventListener('pointerup', up);
    document.addEventListener('pointercancel', end);
    document.addEventListener('touchmove', blockScroll, { passive: false });
  }, []);
}

/** One slot of an inventory: the name of the instrument (Franz: "statt icons besser die namen"), its number and the calibration bar. */
function Slot({ i, onOpen, onGrab, place }: { i: Instrument; onOpen: (id: string, at: HTMLElement) => void; onGrab?: (e: ReactPointerEvent<HTMLElement>, i: Instrument) => void; place?: string }) {
  const x = useT().fieldPlanner.instruments;
  const left = calibrationLeft(i);
  const tone = i.calibration === 'Expired' ? 'bad' : i.calibration === 'DueSoon' ? 'warn' : 'good';
  const days = heldDays(i);
  const tag = i.status === 'AtCalibration' ? 'CAL' : i.status === 'OutOfService' ? '×' : days !== null ? x.daysShort(days) : null;
  return (
    <button type="button" className={`instrument-slot${i.calibration === 'Expired' && i.status === 'Ok' ? ' is-expired' : ''}${i.status !== 'Ok' ? ' is-away' : ''}${i.status === 'OutOfService' ? ' is-broken' : ''}`}
      onClick={(e) => { if (!dragJustEnded()) onOpen(i.id, e.currentTarget); }} onPointerDown={onGrab ? (e) => onGrab(e, i) : undefined}
      onContextMenu={onGrab ? (e) => e.preventDefault() : undefined} title={`${i.number} · ${i.name}${i.model ? ` · ${i.model}` : ''}`}>
      {tag && <span className="instrument-slot-tag">{tag}</span>}
      <span className="instrument-slot-name">{i.name}</span>
      <span className="instrument-slot-number">{place ? <><b>{place}</b><br /></> : null}{i.number}</span>
      {left !== null && <span className="instrument-slot-bar"><i className={`is-${tone}`} style={{ width: `${Math.max(4, left * 100)}%` }} /></span>}
    </button>
  );
}

/** Put somewhere else than the office while nobody has it ("Sonstiges"). */
const OFFICE_WORDS = /escrit|office|büro|buero|armári|armario|cabinet|sala de ferramentas/i;
const isElsewhere = (i: Instrument) => i.location.trim() !== '' && i.location !== i.storage && !OFFICE_WORDS.test(i.location);

/** "Other": where the instrument is now, typed after dropping it on the card. */
function OtherPlace({ i, onCancel, onDone }: { i: Instrument; onCancel: () => void; onDone: (message: string) => void }) {
  const t = useT();
  const x = t.fieldPlanner.instruments;
  const [where, setWhere] = useState(isElsewhere(i) ? i.location : '');
  const [error, setError] = useState<string | null>(null);
  async function save() {
    try {
      await instruments.giveBack(i.number, where.trim());
      onDone(x.putAway(i.number, where.trim()));
    } catch (e) {
      setError(code(e));
    }
  }
  return (
    <section className="card stack instrument-take">
      <h2>{x.otherTitle(i.name, i.number)}</h2>
      <label className="field">
        <span>{x.whereNow}</span>
        <input autoFocus value={where} onChange={(e) => setWhere(e.target.value)} placeholder={x.wherePlaceholder}
          onKeyDown={(e) => { if (e.key === 'Enter' && where.trim()) void save(); }} />
      </label>
      <div className="row instrument-take-buttons">
        <button type="button" className="btn btn-primary" disabled={!where.trim()} onClick={() => void save()}>{x.save}</button>
        <button type="button" className="btn btn-ghost" onClick={onCancel}>{x.close}</button>
      </div>
      {error && <p className="alert alert-bad" role="alert">{errorText(t, error)}</p>}
    </section>
  );
}

/** "Take or return": the inventory number, typed; suggestions while typing. */
function TakeOrReturn({ data, start, onDone, onClose }: { data: InstrumentList; start: string; onDone: (message: string) => void; onClose: () => void }) {
  const t = useT();
  const x = t.fieldPlanner.instruments;
  const [number, setNumber] = useState(start);
  const [personId, setPersonId] = useState('');
  const [location, setLocation] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const key = instrumentKey(number);
  const match = key ? data.instruments.find((i) => instrumentKey(i.number) === key) ?? null : null;
  const suggestions = useMemo(() => {
    if (key.length < 2 || match) return [];
    const words = number.trim().toLowerCase();
    return data.instruments.filter((i) => instrumentKey(i.number).includes(key) || i.name.toLowerCase().includes(words)).slice(0, 6);
  }, [data.instruments, key, match, number]);
  const forWhom = personId || data.myPersonId;
  const mineAlready = match !== null && match.holderPersonId !== null && match.holderPersonId === forWhom;

  async function run(action: 'take' | 'return') {
    if (!match) return;
    setBusy(true);
    setError(null);
    try {
      if (action === 'take') await instruments.take(match.number, personId || null, location.trim() || undefined);
      else await instruments.giveBack(match.number, location.trim() || undefined);
      onDone(action === 'take' ? x.taken(match.number) : x.returned(match.number));
      setNumber('');
      setLocation('');
    } catch (e) {
      setError(code(e));
    } finally {
      setBusy(false);
    }
  }

  return (
    <section className="card stack instrument-take">
      <div className="row"><h2 className="grow">{x.takeTitle}</h2><button type="button" className="btn btn-ghost" onClick={onClose}>{x.close}</button></div>
      <label className="field">
        <span>{x.number}</span>
        <input autoFocus value={number} onChange={(e) => { setNumber(e.target.value); setError(null); }} placeholder={x.numberPlaceholder} autoComplete="off" autoCapitalize="characters" />
      </label>
      {suggestions.length > 0 && (
        <ul className="plain-list instrument-suggestions">
          {suggestions.map((i) => (
            <li key={i.id}><button type="button" className="planner-line" onClick={() => setNumber(i.number)}>
              <strong>{i.number}</strong> {i.name} <span className="muted">· {whereText(i, x)}</span>
            </button></li>
          ))}
        </ul>
      )}
      {key.length > 0 && !match && suggestions.length === 0 && <p className="muted">{x.noMatch}</p>}
      {match && (
        <div className="stack instrument-match">
          <p className="planner-facts-line"><strong>{match.name}</strong> <span className="muted">{match.number}{match.model ? ` · ${match.model}` : ''}</span></p>
          <p className="planner-facts-line">{whereText(match, x)} <CalibrationBadge i={match} /></p>
          {data.canManage && (
            <label className="field">
              <span>{x.forWhom}</span>
              <select value={personId} onChange={(e) => setPersonId(e.target.value)}>
                {/* "Me" only for somebody with an inventory of their own (a lead who is not in a team has none); the own name is not listed a second time. */}
                <option value="">{data.myPersonId ? x.forMe : x.choosePerson}</option>
                {data.people.filter((p) => p.id !== data.myPersonId).map((p) => <option key={p.id} value={p.id}>{p.name}</option>)}
              </select>
            </label>
          )}
          <label className="field">
            <span>{x.whereTo}</span>
            <input value={location} onChange={(e) => setLocation(e.target.value)} placeholder={isLent(match) ? match.storage : x.wherePlaceholder} />
          </label>
          <div className="row instrument-take-buttons">
            {match.status === 'Ok' && match.calibration !== 'Expired' && !mineAlready && (data.myPersonId || personId) && (
              <button type="button" className="btn btn-primary" disabled={busy} onClick={() => void run('take')}>{x.take(match.number)}</button>
            )}
            {isLent(match) && <button type="button" className={mineAlready ? 'btn btn-primary' : 'btn'} disabled={busy} onClick={() => void run('return')}>{x.giveBack(match.number)}</button>}
          </div>
          {match.status === 'Ok' && match.calibration === 'Expired' && <p className="hint">{errorText(t, 'instrument_calibration_expired')}</p>}
          {match.status === 'Ok' && !data.myPersonId && !personId && <p className="hint">{data.canManage ? x.notPlannedChoose : x.notPlanned}</p>}
          {isLent(match) && !mineAlready && match.status === 'Ok' && <p className="hint">{x.fromColleague(match.holder)}</p>}
        </div>
      )}
      {error && <p className="alert alert-bad" role="alert">{errorText(t, error)}</p>}
    </section>
  );
}

/** "Send to calibration" for the instruments ticked in the list. */
function SendToCalibration({ chosen, list, onDone, onCancel }: { chosen: string[]; list: Instrument[]; onDone: () => void; onCancel: () => void }) {
  const t = useT();
  const x = t.fieldPlanner.instruments;
  const [lab, setLab] = useState('');
  const [sentOn, setSentOn] = useState(today());
  const [back, setBack] = useState('');
  const [order, setOrder] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const withPeople = list.filter((i) => chosen.includes(i.id) && isLent(i));

  async function send() {
    setBusy(true);
    setError(null);
    try {
      await instruments.sendToCalibration({ ids: chosen, lab: lab.trim(), sentOn: sentOn || null, expectedBack: back || null, order: order.trim() });
      onDone();
    } catch (e) {
      setError(code(e));
    } finally {
      setBusy(false);
    }
  }

  return (
    <section className="card stack instrument-send">
      <h2>{x.sendTitle(chosen.length)}</h2>
      <div className="form-grid planner-drawer-grid">
        <label className="field planner-drawer-wide"><span>{x.lab}</span><input value={lab} onChange={(e) => setLab(e.target.value)} /></label>
        <label className="field"><span>{x.sentOn}</span><input type="date" value={sentOn} onChange={(e) => setSentOn(e.target.value)} /></label>
        <label className="field"><span>{x.expectedBack}</span><input type="date" value={back} onChange={(e) => setBack(e.target.value)} /></label>
        <label className="field planner-drawer-wide"><span>{x.order}</span><input value={order} onChange={(e) => setOrder(e.target.value)} /></label>
      </div>
      {withPeople.length > 0 && <p className="hint">{x.sendWithPeople(withPeople.map((i) => `${i.number} (${i.holder})`).join(', '))}</p>}
      {error && <p className="alert alert-bad" role="alert">{errorText(t, error)}</p>}
      <div className="row">
        <button type="button" className="btn btn-primary" disabled={busy} onClick={() => void send()}>{x.send}</button>
        <button type="button" className="btn btn-ghost" onClick={onCancel}>{t.common.cancel}</button>
      </div>
    </section>
  );
}

const emptyInput: InstrumentInput = {
  number: '', name: '', area: '', model: '', manufacturer: '', purpose: '', accuracy: '', range: '', responsible: '', calibrationKind: 'Traceable', calibrationLab: '',
  certificateNumber: '', intervalMonths: 12, lastCalibrated: null, validUntil: null, status: 'Ok', storage: '', location: '', invoice: '', note: '',
};

/** Adding or changing an instrument (managers). */
function InstrumentForm({ id, start, onSaved, onCancel }: { id: string | null; start: InstrumentInput; onSaved: (id: string) => void; onCancel: () => void }) {
  const t = useT();
  const x = t.fieldPlanner.instruments;
  const [form, setForm] = useState<InstrumentInput>(start);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const set = <K extends keyof InstrumentInput>(k: K, v: InstrumentInput[K]) => setForm((f) => ({ ...f, [k]: v }));
  const text = (k: 'number' | 'name' | 'area' | 'model' | 'manufacturer' | 'accuracy' | 'range' | 'calibrationLab' | 'certificateNumber' | 'storage' | 'location' | 'invoice', wide = false) => (
    <label className={`field${wide ? ' planner-drawer-wide' : ''}`}><span>{x.fields[k]}</span><input value={form[k]} onChange={(e) => set(k, e.target.value)} /></label>
  );

  async function save() {
    setBusy(true);
    setError(null);
    try {
      onSaved((await instruments.put(id, form)).id);
    } catch (e) {
      setError(code(e));
    } finally {
      setBusy(false);
    }
  }

  return (
    <div className="stack">
      <div className="form-grid planner-drawer-grid">
        {text('number')}
        {text('area')}
        {text('name', true)}
        {text('model')}
        {text('manufacturer')}
        {text('accuracy')}
        {text('range')}
        <label className="field planner-drawer-wide"><span>{x.fields.purpose}</span><textarea rows={2} value={form.purpose} onChange={(e) => set('purpose', e.target.value)} /></label>
        <label className="field">
          <span>{x.fields.calibrationKind}</span>
          <select value={form.calibrationKind} onChange={(e) => set('calibrationKind', e.target.value as CalibrationKind)}>
            {KINDS.map((k) => <option key={k} value={k}>{x.kind[k]}</option>)}
          </select>
        </label>
        <label className="field">
          <span>{x.fields.intervalMonths}</span>
          <input type="number" min={1} max={240} value={form.intervalMonths ?? ''} onChange={(e) => set('intervalMonths', e.target.value ? Number(e.target.value) : null)} />
        </label>
        {text('calibrationLab')}
        {text('certificateNumber')}
        <label className="field"><span>{x.fields.lastCalibrated}</span><input type="date" value={form.lastCalibrated ?? ''} onChange={(e) => set('lastCalibrated', e.target.value || null)} /></label>
        <label className="field"><span>{x.fields.validUntil}</span><input type="date" value={form.validUntil ?? ''} onChange={(e) => set('validUntil', e.target.value || null)} /></label>
        <label className="field">
          <span>{x.fields.status}</span>
          <select value={form.status} onChange={(e) => set('status', e.target.value as InstrumentStatus)}>
            {STATUSES.map((s) => <option key={s} value={s}>{x.status[s]}</option>)}
          </select>
        </label>
        {text('storage')}
        {text('location')}
        {text('invoice')}
        <label className="field planner-drawer-wide"><span>{x.fields.responsible}</span><input value={form.responsible} onChange={(e) => set('responsible', e.target.value)} /></label>
        <label className="field planner-drawer-wide"><span>{x.fields.note}</span><textarea rows={2} value={form.note} onChange={(e) => set('note', e.target.value)} /></label>
      </div>
      {error && <p className="alert alert-bad" role="alert">{errorText(t, error)}</p>}
      <div className="row">
        <button type="button" className="btn btn-primary" disabled={busy} onClick={() => void save()}>{x.save}</button>
        <button type="button" className="btn btn-ghost" onClick={onCancel}>{t.common.cancel}</button>
      </div>
    </div>
  );
}

/** "Back from calibration": the new date, certificate and lab. */
function CalibratedForm({ i, onDone }: { i: Instrument; onDone: () => void }) {
  const t = useT();
  const x = t.fieldPlanner.instruments;
  const [on, setOn] = useState(today());
  const [until, setUntil] = useState('');
  const [certificate, setCertificate] = useState('');
  const [lab, setLab] = useState(i.calibrationLab);
  const [error, setError] = useState<string | null>(null);

  async function save() {
    setError(null);
    try {
      await instruments.calibrated(i.id, { calibratedOn: on || null, validUntil: until || null, certificateNumber: certificate.trim(), lab: lab.trim() });
      onDone();
    } catch (e) {
      setError(code(e));
    }
  }

  return (
    <section className="card stack">
      <h3>{x.backTitle}</h3>
      <div className="form-grid planner-drawer-grid">
        <label className="field"><span>{x.calibratedOn}</span><input type="date" value={on} onChange={(e) => setOn(e.target.value)} /></label>
        <label className="field"><span>{x.fields.validUntil}</span><input type="date" value={until} onChange={(e) => setUntil(e.target.value)} placeholder={x.untilHint} /></label>
        <label className="field"><span>{x.fields.certificateNumber}</span><input value={certificate} onChange={(e) => setCertificate(e.target.value)} /></label>
        <label className="field"><span>{x.fields.calibrationLab}</span><input value={lab} onChange={(e) => setLab(e.target.value)} /></label>
      </div>
      {i.intervalMonths && <p className="hint">{x.untilFromInterval(i.intervalMonths)}</p>}
      {error && <p className="alert alert-bad" role="alert">{errorText(t, error)}</p>}
      <div className="row"><button type="button" className="btn btn-primary" onClick={() => void save()}>{x.backSave}</button></div>
    </section>
  );
}

/** The drawer of one instrument: everything known about it and its history. */
function InstrumentDrawer({ id, canManage, onClose, onChanged }: { id: string; canManage: boolean; onClose: () => void; onChanged: () => void }) {
  const t = useT();
  const x = t.fieldPlanner.instruments;
  const day = useDay();
  const [detail, setDetail] = useState<InstrumentDetail | null>(null);
  const [editing, setEditing] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const load = useCallback(() => { instruments.detail(id).then(setDetail, (e) => setError(code(e))); }, [id]);
  useEffect(load, [load]);
  const i = detail?.instrument;
  const fact = (label: string, value: string | null | undefined) => (value ? <p className="planner-facts-line"><span className="muted">{label}:</span> {value}</p> : null);

  return (
    <>
      <div className="planner-drawer-shade" onClick={onClose} />
      <aside className="planner-drawer stack" role="dialog" aria-label={i?.name}>
        <div className="row planner-drawer-head">
          <div className="grow">
            <h2>{i?.name ?? t.common.loading}</h2>
            {i && <p className="muted">{i.number}{i.model ? ` · ${i.model}` : ''}</p>}
          </div>
          <button type="button" className="btn btn-ghost" onClick={onClose}>{x.close}</button>
        </div>
        {error && <p className="alert alert-bad" role="alert">{errorText(t, error)}</p>}
        {i && !editing && (
          <>
            <p className="planner-facts-line">{whereText(i, x)} <CalibrationBadge i={i} /></p>
            {fact(x.fields.area, i.area)}
            {fact(x.fields.purpose, i.purpose)}
            {fact(x.fields.manufacturer, i.manufacturer)}
            {fact(x.fields.accuracy, i.accuracy)}
            {fact(x.fields.range, i.range)}
            {fact(x.fields.calibrationKind, i.calibrationKind === 'Unknown' ? '' : x.kind[i.calibrationKind])}
            {fact(x.fields.intervalMonths, i.intervalMonths ? x.months(i.intervalMonths) : '')}
            {fact(x.fields.lastCalibrated, i.lastCalibrated ? day(i.lastCalibrated) : '')}
            {fact(x.fields.validUntil, i.validUntil ? day(i.validUntil) : '')}
            {fact(x.fields.calibrationLab, i.calibrationLab)}
            {fact(x.fields.certificateNumber, i.certificateNumber)}
            {i.status === 'AtCalibration' && fact(x.sentOn, [i.sentOn ? day(i.sentOn) : '', i.order].filter(Boolean).join(' · '))}
            {i.status === 'AtCalibration' && fact(x.expectedBack, i.expectedBack ? day(i.expectedBack) : '')}
            {fact(x.takenOn, i.takenOn ? day(i.takenOn) : '')}
            {fact(x.fields.storage, i.storage)}
            {fact(x.fields.responsible, i.responsible)}
            {fact(x.fields.invoice, i.invoice)}
            {fact(x.fields.note, i.note)}
            {canManage && (
              <div className="row">
                <button type="button" className="btn" onClick={() => setEditing(true)}>{x.edit}</button>
              </div>
            )}
            {canManage && i.status === 'AtCalibration' && <CalibratedForm i={i} onDone={() => { load(); onChanged(); }} />}
            <h3>{x.history}</h3>
            <ul className="plain-list stack instrument-history">
              {detail!.history.map((e, n) => (
                <li key={n}>
                  <strong>{x.event[e.kind]}</strong>{e.person ? ` · ${e.person}` : ''}{e.detail ? <span className="muted"> · {e.detail}</span> : null}
                  <br /><span className="muted">{new Date(e.at).toLocaleString()}{e.by ? ` · ${e.by}` : ''}</span>
                </li>
              ))}
            </ul>
          </>
        )}
        {i && editing && (
          <InstrumentForm id={i.id} start={{ ...i }} onCancel={() => setEditing(false)} onSaved={() => { setEditing(false); load(); onChanged(); }} />
        )}
      </aside>
    </>
  );
}

/** Import of the SharePoint export (master admins): first what would happen, then "Take over". */
function ImportCard({ onDone, onClose }: { onDone: () => void; onClose: () => void }) {
  const t = useT();
  const x = t.fieldPlanner.instruments;
  const [file, setFile] = useState<File | null>(null);
  const [result, setResult] = useState<InstrumentImportResult | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  async function run(chosen: File, apply: boolean) {
    setBusy(true);
    setError(null);
    try {
      const answer = await instruments.importList(chosen, apply);
      setResult(answer);
      if (apply) onDone();
    } catch (e) {
      setError(code(e));
    } finally {
      setBusy(false);
    }
  }

  const count = (a: 'New' | 'Changed' | 'Same') => result?.lines.filter((l) => l.action === a).length ?? 0;
  const notable = result?.lines.filter((l) => l.problems.length > 0 || l.holderUnknown || l.action === 'Changed') ?? [];
  return (
    <section className="card stack">
      <div className="row"><h2 className="grow">{x.importTitle}</h2><button type="button" className="btn btn-ghost" onClick={onClose}>{x.close}</button></div>
      <p className="hint">{x.importHint}</p>
      <input type="file" accept=".xlsx,.xlsm" onChange={(e) => { const f = e.target.files?.[0] ?? null; setFile(f); setResult(null); if (f) void run(f, false); }} />
      {busy && <p className="muted">{t.common.loading}</p>}
      {error && <p className="alert alert-bad" role="alert">{errorText(t, error)}</p>}
      {result && (
        <>
          <p className={result.applied ? 'alert alert-good' : ''}>
            {result.applied ? x.importDone : x.importPreview} {x.importCounts(count('New'), count('Changed'), count('Same'), result.skipped.length)}
          </p>
          {result.missing.length > 0 && <p className="hint">{x.importMissing(result.missing.length)} {result.missing.slice(0, 20).join(', ')}{result.missing.length > 20 ? ' …' : ''}</p>}
          {result.skipped.length > 0 && (
            <details><summary>{x.importSkipped(result.skipped.length)}</summary>
              <ul className="plain-list">{result.skipped.map((s) => <li key={s.row}>{x.line(s.row)} {s.number} · {s.reason}</li>)}</ul>
            </details>
          )}
          {notable.length > 0 && (
            <details><summary>{x.importNotable(notable.length)}</summary>
              <ul className="plain-list">
                {notable.map((l) => (
                  <li key={l.row}>
                    {x.line(l.row)} <strong>{l.number}</strong> {l.name}
                    {l.action === 'Changed' && <span className="muted"> · {x.changedFields(l.changed.join(', '))}</span>}
                    {l.holderUnknown && <span className="muted"> · {x.holderUnknown(l.holder ?? '')}</span>}
                    {l.problems.map((p) => <span key={p} className="muted"> · {p}</span>)}
                  </li>
                ))}
              </ul>
            </details>
          )}
          {!result.applied && file && (count('New') + count('Changed') > 0) && (
            <div className="row"><button type="button" className="btn btn-primary" disabled={busy} onClick={() => void run(file, true)}>{x.importApply}</button></div>
          )}
        </>
      )}
    </section>
  );
}

/** The small window of a slot (picture of 2026-12-07): name, calibration, who has it since when, and what can be done. */
function SlotPopover({ i, at, onDetails, onTakeOrReturn, onClose }: {
  i: Instrument; at: DOMRect; onDetails: () => void; onTakeOrReturn: () => void; onClose: () => void;
}) {
  const t = useT();
  const x = t.fieldPlanner.instruments;
  const day = useDay();
  const box = useRef<HTMLDivElement>(null);
  useEffect(() => {
    const away = (e: MouseEvent) => { if (box.current && !box.current.contains(e.target as Node)) onClose(); };
    const key = (e: KeyboardEvent) => { if (e.key === 'Escape') onClose(); };
    const gone = () => onClose();
    setTimeout(() => document.addEventListener('mousedown', away), 0);
    document.addEventListener('keydown', key);
    window.addEventListener('scroll', gone, true);
    return () => { document.removeEventListener('mousedown', away); document.removeEventListener('keydown', key); window.removeEventListener('scroll', gone, true); };
  }, [onClose]);
  const width = 340;
  const left = Math.max(8, Math.min(at.left, window.innerWidth - width - 8));
  const below = at.bottom + 8 + 220 < window.innerHeight;
  const style = below ? { left, top: at.bottom + 6, width } : { left, bottom: window.innerHeight - at.top + 6, width };
  const days = heldDays(i);
  return (
    <div ref={box} className="instrument-popover card stack" style={style} role="dialog" aria-label={i.name}>
      <div>
        <strong className="instrument-popover-name">{i.name}</strong>
        <div className="muted">{[i.number, i.model, i.manufacturer].filter(Boolean).join(' · ')}</div>
      </div>
      <div><CalibrationBadge i={i} /></div>
      <p className="planner-facts-line">
        {isLent(i) && i.takenOn ? x.withSince(i.holder, day(i.takenOn), days ?? 0) : whereText(i, x)}
        {isLent(i) && i.location ? <><br /><span className="muted">{i.location}</span></> : null}
      </p>
      <div className="row instrument-take-buttons">
        <button type="button" className="btn" onClick={onDetails}>{x.details}</button>
        {(i.status === 'Ok') && <button type="button" className="btn btn-primary" onClick={onTakeOrReturn}>{x.takeOrReturnShort}</button>}
      </div>
    </div>
  );
}

export function FieldPlannerInstruments() {
  const t = useT();
  const x = t.fieldPlanner.instruments;
  const day = useDay();
  const [data, setData] = useState<InstrumentList | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const [view, setView] = useState<View>(() => (localStorage.getItem('ppm.instruments.view') === 'list' ? 'list' : 'inventory'));
  const [cal, setCal] = useState<CalFilter>('all');
  const [status, setStatus] = useState<StatusFilter>('active');
  const [area, setArea] = useState(() => localStorage.getItem('ppm.instruments.area') ?? '');
  const [search, setSearch] = useState('');
  const [chosen, setChosen] = useState<string[]>([]);
  const [sending, setSending] = useState(false);
  const [open, setOpen] = useState<string | null>(null);
  const [pop, setPop] = useState<{ id: string; at: DOMRect } | null>(null);
  const [taking, setTaking] = useState<string | null>(null);
  const closePop = useCallback(() => setPop(null), []);
  const [asking, setAsking] = useState<Instrument | null>(null);
  const [sendOne, setSendOne] = useState<string | null>(null);
  const grab = useSlotDrag((i, target) => {
    if (!data) return;
    const [kind, value] = [target.slice(0, target.indexOf(':')), target.slice(target.indexOf(':') + 1)];
    let work: Promise<unknown> | null = null;
    let done = '';
    if (kind === 'person') {
      if (i.holderPersonId === value) return;
      if (value !== data.myPersonId && !data.canManage) { setNotice(x.dragOnlyMe); return; }
      work = instruments.take(i.number, value === data.myPersonId ? null : value);
      done = x.taken(i.number);
    } else if (kind === 'office') {
      if (!isLent(i) && !isElsewhere(i)) return;
      work = instruments.giveBack(i.number);
      done = isLent(i) ? x.returned(i.number) : x.putAway(i.number, x.office);
    } else if (kind === 'other') {
      setAsking(i);
      return;
    } else if (kind === 'calibration') {
      if (!data.canManage) { setNotice(x.dragOnlyLeadCalibration); return; }
      if (i.status === 'Ok') setSendOne(i.id);
      return;
    }
    work?.then(() => { setNotice(done); load(); }, (e) => setNotice(errorText(t, code(e))));
  });
  const [adding, setAdding] = useState(false);
  const [importing, setImporting] = useState(false);
  const top = useRef<HTMLDivElement>(null);
  const load = useCallback(() => { instruments.list().then(setData, (e) => setError(code(e))); }, []);
  useEffect(load, [load]);
  useEffect(() => { localStorage.setItem('ppm.instruments.view', view); }, [view]);
  useEffect(() => { localStorage.setItem('ppm.instruments.area', area); }, [area]);
  const openSlot = useCallback((id: string, at: HTMLElement) => setPop({ id, at: at.getBoundingClientRect() }), []);

  const areas = useMemo(() => [...new Set((data?.instruments ?? []).map((i) => i.area).filter(Boolean))].sort((a, b) => a.localeCompare(b)), [data]);
  const shown = useMemo(() => {
    const words = search.trim().toLowerCase();
    return (data?.instruments ?? []).filter((i) => {
      if (area && i.area !== area) return false;
      if (words && ![i.number, i.name, i.model, i.holder, i.location, i.storage, i.manufacturer].some((s) => s.toLowerCase().includes(words))) return false;
      if (cal === 'away' ? i.status !== 'AtCalibration' : cal !== 'all' && (i.calibration !== cal || i.status === 'AtCalibration')) return false;
      switch (status) {
        case 'active': return i.status !== 'Lost' && i.status !== 'Retired';
        case 'storage': return i.status === 'Ok' && !i.holder;
        case 'lent': return isLent(i);
        case 'any': return true;
        default: return i.status === status;
      }
    });
  }, [data, area, search, cal, status]);
  const calCount = (c: CalFilter) => (data?.instruments ?? []).filter((i) => i.status !== 'Lost' && i.status !== 'Retired'
    && (c === 'all' || (c === 'away' ? i.status === 'AtCalibration' : i.calibration === c && i.status !== 'AtCalibration'))).length;

  if (error) return <div className="page"><p className="alert alert-bad" role="alert">{errorText(t, error)}</p></div>;
  if (!data) return <div className="page"><p className="muted">{t.common.loading}</p></div>;

  const people = inventories(shown, data.myPersonId, x.myInventory);
  // Where an instrument can be (Franz, 2026-12-07): with a person, in the office, at calibration, or
  // somewhere else ("Sonstiges", with where).
  const office = shown.filter((i) => !isLent(i) && (i.status === 'Ok' || i.status === 'OutOfService') && !isElsewhere(i));
  const elsewhere = shown.filter((i) => !isLent(i) && i.status === 'Ok' && isElsewhere(i));
  const atCalibration = shown.filter((i) => i.status === 'AtCalibration');
  const allChosen = shown.length > 0 && shown.every((i) => chosen.includes(i.id));
  const active = data.instruments.filter((i) => (!area || i.area === area) && i.status !== 'Lost' && i.status !== 'Retired');
  const popped = pop ? data.instruments.find((i) => i.id === pop.id) ?? null : null;
  const fill = (n: number) => Array.from({ length: n < 5 ? 5 - n : (5 - (n % 5)) % 5 }, (_, k) => <span key={`e${k}`} className="instrument-slot is-empty" aria-hidden />);
  const initials = (name: string) => name.replace(/\(.*?\)/g, '').split(/\s+/).filter((w) => /^\p{L}/u.test(w)).slice(0, 2).map((w) => w[0]!.toUpperCase()).join('');

  return (
    <div className="page page-wide stack" ref={top}>
      <div className="row page-head">
        <div className="grow">
          <h1>{view === 'inventory' ? x.inventory : x.title}</h1>
          <p className="muted">{x.summary(active.length, active.filter(isLent).length, active.filter((i) => !isLent(i) && i.status === 'Ok').length, active.filter((i) => i.status === 'AtCalibration').length)}</p>
        </div>
        <div className="row instrument-head-buttons">
          <div className="instrument-views" role="group">
            <button type="button" className={view === 'list' ? 'is-active' : ''} onClick={() => setView('list')}>☰ {x.list}</button>
            <button type="button" className={view === 'inventory' ? 'is-active' : ''} onClick={() => setView('inventory')}>▦ {x.inventoryShort}</button>
          </div>
          <button type="button" className="btn instrument-take-button" onClick={() => setTaking(taking === null ? '' : null)}># {x.takeOrReturnShort}</button>
        </div>
      </div>
      {view === 'list' && (data.canManage || data.canImport) && (
        <div className="row instrument-manage">
          {data.canManage && <a className="btn btn-ghost" href={instruments.workbook} download>{x.excel}</a>}
          {data.canImport && <button type="button" className="btn btn-ghost" onClick={() => setImporting(true)}>{x.import}</button>}
          {data.canManage && <button type="button" className="btn btn-ghost" onClick={() => setAdding(true)}>+ {x.add}</button>}
        </div>
      )}
      {notice && <p className="alert alert-good" role="status">{notice}</p>}
      {taking !== null && <TakeOrReturn key={taking} data={data} start={taking} onClose={() => setTaking(null)} onDone={(message) => { setNotice(message); setTaking(null); load(); }} />}
      {importing && <ImportCard onClose={() => setImporting(false)} onDone={load} />}
      {adding && (
        <section className="card stack">
          <h2>{x.add}</h2>
          <InstrumentForm id={null} start={emptyInput} onCancel={() => setAdding(false)} onSaved={(id) => { setAdding(false); load(); setOpen(id); }} />
        </section>
      )}

      <div className="row instrument-filters">
        <select value={area} onChange={(e) => setArea(e.target.value)}>
          <option value="">{x.allAreas}</option>
          {areas.map((a) => <option key={a} value={a}>{a}</option>)}
        </select>
        <input className="grow" value={search} onChange={(e) => setSearch(e.target.value)} placeholder={x.search} />
        {view === 'list' && (
          <select value={status} onChange={(e) => setStatus(e.target.value as StatusFilter)}>
            {(['active', 'storage', 'lent', 'AtCalibration', 'OutOfService', 'Lost', 'Retired', 'any'] as StatusFilter[]).map((st) => (
              <option key={st} value={st}>{(x.statusFilter as Record<string, string>)[st] ?? x.status[st as InstrumentStatus]}</option>
            ))}
          </select>
        )}
      </div>
      {view === 'list' ? (
        <div className="row instrument-cal-filters">
          <span className="muted">{x.calibrationLabel}</span>
          {(['all', 'Valid', 'DueSoon', 'Expired', 'Missing', 'NotRequired', 'away'] as CalFilter[]).map((c) => (
            <button key={c} type="button" className={`chip-button${cal === c ? ' is-active' : ''}`} onClick={() => setCal(c)}>
              {(c === 'all' ? x.all : c === 'away' ? x.status.AtCalibration : x.calibrationFilter[c])} {calCount(c)}
            </button>
          ))}
        </div>
      ) : (
        <p className="muted instrument-legend">{x.legend}</p>
      )}

      {view === 'inventory' ? (
        <div className="stack">
          <div className="instrument-inventories">
            {people.map((p) => {
              const places = [...new Set(p.instruments.map((i) => i.location).filter(Boolean))];
              return (
                <section key={p.key} className={`card stack instrument-inventory${p.mine ? ' is-mine' : ''}`} data-drop={p.personId ? `person:${p.personId}` : undefined}>
                  <div className="row instrument-inventory-head">
                    <span className="instrument-avatar" aria-hidden>{initials(p.name) || '?'}</span>
                    <div className="grow">
                      <strong>{p.mine ? `${x.myInventory}` : p.name}</strong>
                      <div className="muted">{[places.slice(0, 2).join(', '), x.items(p.instruments.length), p.personId === null ? x.notInPlanner : ''].filter(Boolean).join(' · ')}</div>
                    </div>
                  </div>
                  <div className="instrument-slots">
                    {p.instruments.map((i) => <Slot key={i.id} i={i} onOpen={openSlot} onGrab={i.status === 'Ok' ? grab : undefined} />)}
                    {fill(p.instruments.length)}
                  </div>
                </section>
              );
            })}
          </div>
          {sendOne && (
            <SendToCalibration chosen={[sendOne]} list={data.instruments} onCancel={() => setSendOne(null)}
              onDone={() => { setNotice(x.sent(1)); setSendOne(null); load(); }} />
          )}
          {asking && <OtherPlace i={asking} onCancel={() => setAsking(null)} onDone={(message) => { setNotice(message); setAsking(null); load(); }} />}
          {([
            ['office', x.office, '🏢', office, [x.available(office.filter((i) => i.status === 'Ok').length), office.some((i) => i.status === 'OutOfService') ? x.brokenCount(office.filter((i) => i.status === 'OutOfService').length) : ''].filter(Boolean).join(' · ')],
            ['other', x.other, '📍', elsewhere, x.otherHint],
            ['calibration', x.awayTitle, '🔬', atCalibration, x.items(atCalibration.length)],
          ] as const).map(([kind, title, icon, list, sub]) => (
            <section key={kind} className={`card stack instrument-cabinet is-${kind}`} data-drop={`${kind}:`}>
              <div className="row instrument-inventory-head">
                <span className="instrument-avatar is-cabinet" aria-hidden>{icon}</span>
                <div className="grow">
                  <strong>{title}</strong>
                  <div className="muted">{sub}</div>
                </div>
              </div>
              <div className="instrument-slots is-cabinet">
                {list.map((i) => <Slot key={i.id} i={i} onOpen={openSlot} onGrab={i.status === 'Ok' ? grab : undefined} place={kind === 'other' ? i.location : undefined} />)}
                {list.length === 0 && <span className="instrument-slot is-empty" aria-hidden />}
              </div>
            </section>
          ))}
          {popped && pop && (
            <SlotPopover i={popped} at={pop.at} onClose={closePop}
              onDetails={() => { setPop(null); setOpen(popped.id); }}
              onTakeOrReturn={() => { setPop(null); setTaking(popped.number); top.current?.scrollIntoView(); }} />
          )}
        </div>
      ) : (
        <div className="stack">
          {data.canManage && chosen.length > 0 && !sending && (
            <div className="row instrument-chosen">
              <strong className="grow">{x.chosen(chosen.length)}</strong>
              <button type="button" className="btn btn-ghost" onClick={() => setChosen([])}>{x.clear}</button>
              {data.canImport && (
                <button type="button" className="btn btn-danger" onClick={() => {
                  if (!confirm(x.confirmDelete(chosen.length))) return;
                  const n = chosen.length;
                  instruments.remove(chosen).then(() => { setNotice(x.deleted(n)); setChosen([]); load(); }, (e) => setNotice(errorText(t, code(e))));
                }}>{x.deleteButton}</button>
              )}
              <button type="button" className="btn btn-primary" onClick={() => setSending(true)}>{x.sendButton}</button>
            </div>
          )}
          {sending && (
            <SendToCalibration chosen={chosen} list={data.instruments} onCancel={() => setSending(false)}
              onDone={() => { setNotice(x.sent(chosen.length)); setSending(false); setChosen([]); load(); top.current?.scrollIntoView(); }} />
          )}
          <div className="card instrument-table-wrap">
            <table className="instrument-table">
              <thead>
                <tr>
                  {data.canManage && <th><input type="checkbox" checked={allChosen} aria-label={x.chooseAll}
                    onChange={(e) => setChosen(e.target.checked ? [...new Set([...chosen, ...shown.map((i) => i.id)])] : chosen.filter((id) => !shown.some((i) => i.id === id)))} /></th>}
                  <th>{x.fields.number}</th>
                  <th>{x.fields.name}</th>
                  <th>{x.fields.area}</th>
                  <th>{x.where}</th>
                  <th>{x.fields.validUntil}</th>
                </tr>
              </thead>
              <tbody>
                {shown.map((i) => (
                  <tr key={i.id} className={chosen.includes(i.id) ? 'is-chosen' : ''}>
                    {data.canManage && <td><input type="checkbox" checked={chosen.includes(i.id)} aria-label={i.number}
                      onChange={(e) => setChosen(e.target.checked ? [...chosen, i.id] : chosen.filter((id) => id !== i.id))} /></td>}
                    <td><button type="button" className="instrument-link" onClick={() => setOpen(i.id)}><strong>{i.number}</strong></button></td>
                    <td>{i.name}{i.model ? <span className="muted"> · {i.model}</span> : null}</td>
                    <td className="muted">{i.area}</td>
                    <td>{whereText(i, x)}</td>
                    <td>{i.validUntil ? `${day(i.validUntil)} ` : ''}<CalibrationBadge i={i} /></td>
                  </tr>
                ))}
              </tbody>
            </table>
            {shown.length === 0 && <p className="muted">{x.nothingHere}</p>}
          </div>
        </div>
      )}
      {open && <InstrumentDrawer id={open} canManage={data.canManage} onClose={() => setOpen(null)} onChanged={load} />}
    </div>
  );
}
