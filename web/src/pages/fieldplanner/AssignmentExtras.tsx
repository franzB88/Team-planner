/**
 * What belongs to an assignment besides the bar (docs/field-planner.md, build step 5): the travel
 * data, the moves by the team member, and for the person planned the days they may change. The
 * server says what the person may read and do (`AssignmentDetail`); nothing is decided here.
 */
import { useCallback, useEffect, useState, type FormEvent } from 'react';
import { ApiError, fieldPlanner, type AssignmentDetail, type PlannedAssignment, type Stay, type TravelMeans } from '../../lib/api';
import { errorText, useLanguage, useT } from '../../i18n';

const code = (e: unknown) => (e instanceof ApiError ? e.code : 'unknown');
const MEANS: TravelMeans[] = ['Car', 'Flight', 'PublicTransport'];
const EMPTY: Stay = { accommodationName: '', accommodationPlace: '', arrivalDay: null, arrivalMeans: null, departureDay: null, departureMeans: null, hoursOut: null, hoursBack: null };

export function AssignmentExtras({ departmentId, assignment, lead = false, onChanged }: {
  departmentId: string;
  assignment: PlannedAssignment;
  /** Shown to the lead who opened the assignment: the highlight of a move ends. */
  lead?: boolean;
  onChanged: () => void;
}) {
  const t = useT();
  const x = t.fieldPlanner.refine;
  const language = useLanguage();
  const [detail, setDetail] = useState<AssignmentDetail | null>(null);
  const [stays, setStays] = useState<Stay[]>([]);
  const [days, setDays] = useState({ firstDay: assignment.firstDay, lastDay: assignment.lastDay });
  const [error, setError] = useState<string | null>(null);
  const [saved, setSaved] = useState<'travel' | 'days' | null>(null);
  const day = (iso: string) => new Date(`${iso}T00:00:00Z`).toLocaleDateString(language, { timeZone: 'UTC', day: '2-digit', month: '2-digit', year: 'numeric' });

  const load = useCallback(() => {
    fieldPlanner.assignment(departmentId, assignment.id).then((d) => {
      setDetail(d);
      // Whoever enters the travel data starts with one stay to fill in.
      // The first stay starts with the days of the assignment: mostly that is when the person travels (UX review 2026-12-07).
      setStays(d.stays.length > 0 || !d.canEditTravel ? d.stays : [{ ...EMPTY, arrivalDay: assignment.firstDay, departureDay: assignment.lastDay }]);
    }, (e) => setError(code(e)));
  }, [departmentId, assignment.id]); // eslint-disable-line react-hooks/exhaustive-deps
  useEffect(load, [load]);
  useEffect(() => {
    if (lead && assignment.changed) void fieldPlanner.seen(departmentId, assignment.id).catch(() => undefined);
  }, [lead, assignment.changed, assignment.id, departmentId]);

  async function saveTravel(e?: FormEvent) {
    e?.preventDefault();
    setError(null);
    try {
      // A stay nothing was entered in is not one.
      await fieldPlanner.setStays(departmentId, assignment.id, stays.filter((s) => Object.values(s).some((v) => v !== null && v !== '' && v !== false && v !== true)));
      setSaved('travel');
      load();
      onChanged();
    } catch (err) {
      setError(code(err));
    }
  }

  async function saveDays() {
    setError(null);
    try {
      await fieldPlanner.moveOwn(departmentId, assignment.id, days.firstDay, days.lastDay);
      setSaved('days');
      onChanged();
    } catch (err) {
      setError(code(err));
    }
  }

  if (!detail) return error ? <p className="alert alert-bad" role="alert">{errorText(t, error)}</p> : null;
  const edit = detail.canEditTravel;
  const set = (index: number, patch: Partial<Stay>) => { setStays((list) => list.map((v, i) => (i === index ? { ...v, ...patch } : v))); setSaved(null); };
  const means = (value: TravelMeans | null, onChange: (m: TravelMeans | null) => void, label: string) => (
    <label className="field">
      <span>{label}</span>
      <select value={value ?? ''} disabled={!edit} onChange={(e) => onChange((e.target.value || null) as TravelMeans | null)}>
        <option value="" />
        {MEANS.map((m) => <option key={m} value={m}>{x.means[m]}</option>)}
      </select>
    </label>
  );
  const hours = (value: number | null, onChange: (h: number | null) => void, label: string) => (
    <label className="field">
      <span>{label}</span>
      <input type="number" min={0} max={99} step={0.5} value={value ?? ''} disabled={!edit} onChange={(e) => onChange(e.target.value === '' ? null : Number(e.target.value))} />
    </label>
  );
  // One block per stay on site: home in between and back again is a second stay (Franz, 2026-12-03).
  // A <form> cannot stand inside the form of the lead: there the fields are saved by their own button.
  const fields = (
    <>
      {stays.map((stay, i) => (
        <div key={i} className="stack planner-stay">
          <div className="row row-between">
            <strong>{x.stay(i + 1)}</strong>
            {edit && stays.length > 1 && <button type="button" className="btn btn-ghost btn-small" onClick={() => { setStays((list) => list.filter((_, n) => n !== i)); setSaved(null); }}>{x.removeStay}</button>}
          </div>
          <div className="form-grid">
            <label className="field">
              <span>{x.arrivalDay}</span>
              <input type="date" value={stay.arrivalDay ?? ''} disabled={!edit} onChange={(e) => set(i, { arrivalDay: e.target.value || null })} />
            </label>
            {means(stay.arrivalMeans, (m) => set(i, { arrivalMeans: m }), x.arrivalMeans)}
            {hours(stay.hoursOut, (h) => set(i, { hoursOut: h }), x.hoursOut)}
          </div>
          <div className="form-grid">
            <label className="field">
              <span>{x.departureDay}</span>
              <input type="date" value={stay.departureDay ?? ''} min={stay.arrivalDay ?? undefined} disabled={!edit} onChange={(e) => set(i, { departureDay: e.target.value || null })} />
            </label>
            {means(stay.departureMeans, (m) => set(i, { departureMeans: m }), x.departureMeans)}
            {hours(stay.hoursBack, (h) => set(i, { hoursBack: h }), x.hoursBack)}
          </div>
          <div className="form-grid">
            <label className="field">
              <span>{x.accommodation}</span>
              <input maxLength={200} value={stay.accommodationName} disabled={!edit} onChange={(e) => set(i, { accommodationName: e.target.value })} />
            </label>
            <label className="field">
              <span>{x.place}</span>
              <input maxLength={200} value={stay.accommodationPlace} disabled={!edit} onChange={(e) => set(i, { accommodationPlace: e.target.value })} />
            </label>
          </div>
        </div>
      ))}
      {edit && stays.length < 20 && (
        // The next stay starts where the person stayed before: the same accommodation, the same means.
        <button type="button" className="btn btn-ghost planner-back" onClick={() => {
          const last = stays[stays.length - 1];
          setStays((list) => [...list, last ? { ...EMPTY, accommodationName: last.accommodationName, accommodationPlace: last.accommodationPlace, arrivalMeans: last.arrivalMeans, departureMeans: last.departureMeans, hoursOut: last.hoursOut, hoursBack: last.hoursBack } : EMPTY]);
          setSaved(null);
        }}>{x.addStay}</button>
      )}
    </>
  );
  const complete = detail.stays.length > 0 && detail.stays.every((v) => v.complete);

  return (
    <div className="stack planner-extras">
      {detail.canMove && (
        <fieldset className="stack choice-set">
          <legend>{x.moveTitle}</legend>
          <p className="hint">{x.moveHint}</p>
          <div className="row">
            <label className="field">
              <span>{t.fieldPlanner.plan.firstDay}</span>
              <input type="date" required value={days.firstDay} onChange={(e) => { setDays({ firstDay: e.target.value, lastDay: days.lastDay < e.target.value ? e.target.value : days.lastDay }); setSaved(null); }} />
            </label>
            <label className="field">
              <span>{t.fieldPlanner.plan.lastDay}</span>
              <input type="date" required min={days.firstDay} value={days.lastDay} onChange={(e) => { setDays({ ...days, lastDay: e.target.value }); setSaved(null); }} />
            </label>
            <button type="button" className="btn btn-primary" disabled={!days.firstDay || !days.lastDay} onClick={() => void saveDays()}>{x.moveSave}</button>
            {saved === 'days' && <span className="status status-active" role="status">✓ {t.fieldPlanner.team.saved}</span>}
          </div>
        </fieldset>
      )}
      {detail.changes.length > 0 && (
        <fieldset className="stack choice-set">
          <legend>{x.changes}</legend>
          <ul className="plain-list stack">
            {detail.changes.map((c) => (
              <li key={c.at}>
                {x.changeLine(c.by, new Date(c.at).toLocaleString(language, { dateStyle: 'short', timeStyle: 'short' }), `${day(c.firstDayBefore)} – ${day(c.lastDayBefore)}`, `${day(c.firstDayAfter)} – ${day(c.lastDayAfter)}`)}
                {!c.seen && lead && <span className="status status-invited">{x.unseen}</span>}
              </li>
            ))}
          </ul>
        </fieldset>
      )}
      {detail.readsTravel && (
        <fieldset className="stack choice-set">
          <legend>{x.travel}{complete ? '' : ` · ${x.incomplete}`}</legend>
          {!detail.canEditTravel && detail.stays.length === 0 ? <p className="muted">{x.noTravel}</p> : detail.canEditTravel && !lead ? (
            <form className="stack" onSubmit={(e) => void saveTravel(e)}>
              <p className="hint">{x.travelHint} {x.staysHint}</p>
              {fields}
              <div className="row">
                <button type="submit" className="btn btn-primary">{x.travelSave}</button>
                {saved === 'travel' && <span className="status status-active" role="status">✓ {t.fieldPlanner.team.saved}</span>}
              </div>
            </form>
          ) : (
            <>
              {fields}
              {detail.canEditTravel && (
                <div className="row">
                  <button type="button" className="btn" onClick={() => void saveTravel()}>{x.travelSave}</button>
                  {saved === 'travel' && <span className="status status-active" role="status">✓ {t.fieldPlanner.team.saved}</span>}
                </div>
              )}
            </>
          )}
        </fieldset>
      )}
      {error && <p className="alert alert-bad" role="alert">{errorText(t, error)}</p>}
    </div>
  );
}

/** The calendar address of the person: subscribe in Outlook, renew, revoke. The address is shown once. */
/** The calendar address of the person; <c>bare</c> leaves card and heading to the tile around it. */
export function CalendarCard({ bare = false }: { bare?: boolean } = {}) {
  const t = useT();
  const x = t.fieldPlanner.calendar;
  const [feed, setFeed] = useState<{ active: boolean; path: string | null } | null>(null);
  const [copied, setCopied] = useState(false);
  const [error, setError] = useState<string | null>(null);
  useEffect(() => { fieldPlanner.calendar().then(setFeed, () => setFeed(null)); }, []);
  if (!feed) return null;
  const address = feed.path ? `${window.location.origin}${feed.path}` : null;
  const run = (work: () => Promise<{ active: boolean; path: string | null }>) => { setError(null); setCopied(false); work().then(setFeed, (e) => setError(code(e))); };
  return (
    <section className={bare ? 'stack' : 'card stack'}>
      {!bare && <h2>{x.title}</h2>}
      <p className="hint">{x.hint}</p>
      {address && (
        <>
          <p className="alert alert-good">{x.created}</p>
          <div className="row">
            <input className="planner-input grow" readOnly value={address} aria-label={x.address} onFocus={(e) => e.currentTarget.select()} />
            <button type="button" className="btn" onClick={() => { void navigator.clipboard?.writeText(address).then(() => setCopied(true)); }}>{copied ? x.copied : x.copy}</button>
          </div>
        </>
      )}
      {feed.active && !address && <p className="muted">{x.active}</p>}
      {error && <p className="alert alert-bad" role="alert">{errorText(t, error)}</p>}
      <div className="row">
        <button type="button" className={`btn${feed.active ? '' : ' btn-primary'}`} onClick={() => run(() => fieldPlanner.newCalendar())}>{feed.active ? x.renew : x.create}</button>
        {feed.active && <button type="button" className="btn btn-ghost" onClick={() => run(() => fieldPlanner.revokeCalendar().then(() => ({ active: false, path: null })))}>{x.revoke}</button>}
      </div>
    </section>
  );
}
