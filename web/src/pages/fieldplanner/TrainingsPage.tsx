/**
 * Team Planner, "Trainings" (docs/field-planner.md, "Mandatory trainings"; Franz, 2026-12-07):
 * the master admin keeps the list of trainings that have to be repeated (NR-10, NR-35 ...), the
 * leads give them to the people of their team, and every person enters until when their
 * certificate is valid. Reminders go out by email from the server; from two months before the
 * expiry a training is a task on the dashboard. What somebody may change comes from the server
 * (`canAssign`, `access.activate`), never from a role decided here.
 */
import { useCallback, useEffect, useState } from 'react';
import { ApiError, FIELD_PLANNER_TRAININGS_PATH, fieldPlanner, trainings, trainingIsTask, type PlannerAccess, type PlannerDepartmentRef, type TeamTrainings, type Training, type TrainingType } from '../../lib/api';
import { navigate } from '../../lib/router';
import { errorText, useT } from '../../i18n';
import { DepartmentTabs } from './SchedulePage';
import { useDay } from './Timeline';

const code = (e: unknown) => (e instanceof ApiError ? e.code : 'unknown');

/** The badge of a training: its state, and how long until or since the expiry. */
export function TrainingBadge({ training }: { training: Training }) {
  const t = useT();
  const x = t.fieldPlanner.trainings;
  const kind = { Missing: 'status-invited', Valid: 'status-active', DueSoon: 'status-invited', Expired: 'status-error' }[training.state];
  const text = training.state === 'Missing' ? x.state.Missing
    : training.state === 'Valid' ? x.state.Valid
      : training.days !== null && training.days < 0 ? x.agoDays(-training.days) : x.inDays(training.days ?? 0);
  return <span className={`status ${kind}`}>{text}</span>;
}

/** The trainings of the signed-in person, loaded once; `reload` after a change. */
export function useMyTrainings() {
  const [list, setList] = useState<Training[] | null>(null);
  const reload = useCallback(() => { trainings.mine().then(setList, () => setList([])); }, []);
  useEffect(reload, [reload]);
  return { list, reload };
}

/** One line per training with a date field for its validity. */
function TrainingLines({ list, canEdit, onChanged }: { list: Training[]; canEdit: boolean; onChanged: () => void }) {
  const t = useT();
  const x = t.fieldPlanner.trainings;
  const day = useDay();
  const [typed, setTyped] = useState<Record<string, string>>({});
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState<string | null>(null);

  async function save(training: Training) {
    setBusy(training.id);
    setError(null);
    try {
      await trainings.setValidUntil(training.id, typed[training.id] || null);
      setTyped(({ [training.id]: _, ...rest }) => rest);
      onChanged();
    } catch (e) {
      setError(code(e));
    } finally {
      setBusy(null);
    }
  }

  return (
    <>
      {error && <p className="alert alert-bad" role="alert">{errorText(t, error)}</p>}
      <ul className="plain-list stack planner-trainings">
        {list.map((training) => {
          const value = typed[training.id] ?? training.validUntil ?? '';
          const changed = value !== (training.validUntil ?? '');
          return (
            <li key={training.id} className="row planner-training">
              <span className="grow">
                <strong>{training.name}</strong>
                {training.description && <span className="muted"> {training.description}</span>}
                <br />
                <TrainingBadge training={training} />
                {training.validUntil && <span className="muted"> {x.validUntil} {day(training.validUntil)}</span>}
              </span>
              {canEdit ? (
                <>
                  <label className="field planner-training-date">
                    <span>{x.validUntil}</span>
                    <input type="date" value={value} onChange={(e) => setTyped({ ...typed, [training.id]: e.target.value })} />
                  </label>
                  {changed && <button type="button" className="btn btn-primary" disabled={busy !== null} onClick={() => void save(training)}>{x.save}</button>}
                </>
              ) : null}
            </li>
          );
        })}
      </ul>
    </>
  );
}

/** Trainings that are tasks now, each opening the page where the person enters the new validity. */
export function TrainingTaskList({ list }: { list: Training[] }) {
  const t = useT();
  const x = t.fieldPlanner.trainings;
  return (
    <ul className="planner-updates">
      {list.map((training) => (
        <li key={training.id}>
          <button type="button" className="planner-line" onClick={() => navigate(FIELD_PLANNER_TRAININGS_PATH)}>
            <strong>{training.state === 'Missing' ? x.missingTask(training.name) : x.renewTask(training.name)}</strong>
          </button>
          <TrainingBadge training={training} />
        </li>
      ))}
    </ul>
  );
}

/** "My trainings": what the person must hold, and the field to enter the validity. */
export function MyTrainingsCard({ list, onChanged }: { list: Training[] | null; onChanged: () => void }) {
  const t = useT();
  const x = t.fieldPlanner.trainings;
  return (
    <section className="card stack">
      <h2>{x.mine}</h2>
      <p className="hint">{x.mineHint}</p>
      {list === null ? <p className="muted">{t.common.loading}</p>
        : list.length === 0 ? <p className="muted">{x.noneMine}</p>
          : <TrainingLines list={list} canEdit onChanged={onChanged} />}
    </section>
  );
}

/**
 * The trainings of a team as one table (UX review 2026-12-07): a line per person, a column per
 * training, both in a fixed order so that nothing jumps after a date is saved. A cell shows until
 * when the training is valid; the lead gives a training with "+", takes it away with "×" and can
 * enter the date for the person.
 */
function TeamTrainingsCard({ departmentId }: { departmentId: string }) {
  const t = useT();
  const x = t.fieldPlanner.trainings;
  const day = useDay();
  const [team, setTeam] = useState<TeamTrainings | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [saved, setSaved] = useState<string | null>(null);
  const load = useCallback(() => { trainings.team(departmentId).then(setTeam, (e) => setError(code(e))); }, [departmentId]);
  useEffect(load, [load]);

  async function run(key: string | null, work: () => Promise<unknown>) {
    setError(null);
    setSaved(null);
    try {
      await work();
      setSaved(key);
      load();
    } catch (e) {
      setError(code(e));
    }
  }

  if (!team) return error ? <p className="alert alert-bad" role="alert">{errorText(t, error)}</p> : <p className="muted">{t.common.loading}</p>;
  const tasks = team.people.reduce((n, p) => n + p.trainings.filter(trainingIsTask).length, 0);
  const people = [...team.people].sort((p, q) => p.name.localeCompare(q.name));
  const tone = { Missing: 'is-missing', Valid: 'is-valid', DueSoon: 'is-soon', Expired: 'is-expired' } as const;
  return (
    <section className="card stack">
      <h2>{x.teamTitle}</h2>
      <p className="hint">{team.canAssign ? x.matrixHint : x.teamReadHint}</p>
      {error && <p className="alert alert-bad" role="alert">{errorText(t, error)}</p>}
      {team.types.length === 0 && <p className="alert alert-warn">{x.noTypes}</p>}
      {tasks > 0 && <p className="muted">{x.toDo(tasks)}</p>}
      {people.length === 0 ? <p className="muted">{x.noTeam}</p> : team.types.length > 0 && (
        <div className="table-wrap planner-training-matrix">
          <table className="table">
            <thead>
              <tr>
                <th>{t.fieldPlanner.plan.person}</th>
                {team.types.map((type) => <th key={type.id} title={type.description || undefined}>{type.name}</th>)}
              </tr>
            </thead>
            <tbody>
              {people.map((p) => {
                const current = p.trainings.map((tr) => tr.trainingTypeId);
                return (
                  <tr key={p.personId}>
                    <th scope="row">
                      {p.name}
                      {(p.company || !p.hasAccount) && <span className="muted">{[p.company, p.hasAccount ? null : x.noAccount].filter(Boolean).join(' · ')}</span>}
                    </th>
                    {team.types.map((type) => {
                      const held = p.trainings.find((tr) => tr.trainingTypeId === type.id);
                      const label = `${p.name}, ${type.name}`;
                      if (!held) {
                        return (
                          <td key={type.id} className="is-none">
                            {team.canAssign
                              ? <button type="button" className="btn btn-ghost btn-small" aria-label={`${x.give}: ${label}`} title={x.give} onClick={() => void run(null, () => trainings.setForPerson(departmentId, p.personId, [...current, type.id]))}>+</button>
                              : <span className="muted" aria-label={x.notNeeded}>–</span>}
                          </td>
                        );
                      }
                      return (
                        <td key={type.id} className={tone[held.state]}>
                          <div className="row">
                            {team.canAssign ? (
                              <input type="date" key={held.validUntil ?? ''} defaultValue={held.validUntil ?? ''} aria-label={`${x.validUntil}: ${label}`}
                                onChange={(e) => { const value = e.target.value; if (value !== (held.validUntil ?? '') && (value === '' || value >= '2000-01-01')) void run(held.id, () => trainings.setValidUntil(held.id, value || null)); }} />
                            ) : <span>{held.validUntil ? day(held.validUntil) : '–'}</span>}
                            {team.canAssign && (
                              <button type="button" className="btn btn-ghost btn-small" aria-label={`${x.take}: ${label}`} title={x.take}
                                onClick={() => void run(null, () => trainings.setForPerson(departmentId, p.personId, current.filter((id) => id !== type.id)))}>×</button>
                            )}
                          </div>
                          <TrainingBadge training={held} />
                          {saved === held.id && <span className="status status-active" role="status">✓ {t.fieldPlanner.team.saved}</span>}
                        </td>
                      );
                    })}
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
      )}
    </section>
  );
}

/** Admin > Master admin > Trainings: the list of trainings of the whole installation. */
export function TrainingTypesSetup() {
  const t = useT();
  const x = t.fieldPlanner.trainings;
  const [list, setList] = useState<TrainingType[] | null>(null);
  const [fresh, setFresh] = useState({ name: '', description: '' });
  const [edited, setEdited] = useState<Record<string, { name: string; description: string }>>({});
  const [error, setError] = useState<string | null>(null);
  const load = () => trainings.types().then(setList, (e) => setError(code(e)));
  useEffect(() => { void load(); }, []);

  async function run(action: () => Promise<unknown>) {
    setError(null);
    try {
      await action();
      await load();
    } catch (e) {
      setError(code(e));
    }
  }

  const fields = (value: { name: string; description: string }, set: (v: { name: string; description: string }) => void, label: string) => (
    <>
      <input className="planner-input" maxLength={100} value={value.name} placeholder={x.name} aria-label={`${x.name}: ${label}`} onChange={(e) => set({ ...value, name: e.target.value })} />
      <input className="planner-input grow" maxLength={300} value={value.description} placeholder={x.description} aria-label={`${x.description}: ${label}`}
        onChange={(e) => set({ ...value, description: e.target.value })} />
    </>
  );

  return (
    <section className="card stack">
      <h2>{t.fieldPlanner.setup.tabs.trainings}</h2>
      <p className="hint">{x.typesHint}</p>
      {error && <p className="alert alert-bad" role="alert">{errorText(t, error)}</p>}
      {list === null ? !error && <p className="muted">{t.common.loading}</p> : (
        <ul className="plain-list stack">
          {list.map((type) => {
            const value = edited[type.id] ?? { name: type.name, description: type.description };
            const changed = value.name !== type.name || value.description !== type.description;
            return (
              <li key={type.id} className="row">
                {fields(value, (v) => setEdited({ ...edited, [type.id]: v }), type.name)}
                <span className="muted">{x.assigned(type.assigned)}</span>
                {changed && (
                  <button type="button" className="btn btn-ghost" disabled={!value.name.trim()}
                    onClick={() => void run(async () => { await trainings.putType(type.id, value); setEdited(({ [type.id]: _, ...rest }) => rest); })}>{x.save}</button>
                )}
                <button type="button" className="btn btn-ghost" disabled={type.assigned > 0} title={type.assigned > 0 ? x.inUse : undefined}
                  onClick={() => { if (window.confirm(x.confirmRemove(type.name))) void run(() => trainings.removeType(type.id)); }}>{x.remove}</button>
              </li>
            );
          })}
          <li className="row">
            {fields(fresh, setFresh, x.add)}
            <button type="button" className="btn btn-ghost" disabled={!fresh.name.trim()}
              onClick={() => void run(async () => { await trainings.putType(null, fresh); setFresh({ name: '', description: '' }); })}>{x.add}</button>
          </li>
        </ul>
      )}
    </section>
  );
}

/** "Trainings": the own ones for everybody in a team; a lead (and a master admin, reading) also the team per department. */
export function FieldPlannerTrainings({ access }: { access: PlannerAccess }) {
  const t = useT();
  const x = t.fieldPlanner.trainings;
  const { list, reload } = useMyTrainings();
  const [departments, setDepartments] = useState<PlannerDepartmentRef[]>(access.leadOf);
  const [departmentId, setDepartmentId] = useState(access.leadOf[0]?.id ?? '');
  useEffect(() => {
    if (!access.activate) { setDepartments(access.leadOf); return; }
    fieldPlanner.departments().then((all) => {
      const active = all.filter((d) => d.active).map((d) => ({ id: d.id, name: d.name }));
      setDepartments(active);
      setDepartmentId((id) => id || active[0]?.id || '');
    }, () => setDepartments(access.leadOf));
  }, [access]);
  const member = access.memberOf.length > 0 || (list?.length ?? 0) > 0;

  return (
    <div className="page stack">
      <h1>{x.title}</h1>
      <p className="muted">{x.intro}</p>
      {member && <MyTrainingsCard list={list} onChanged={reload} />}
      {departments.length > 0 && departmentId && (
        <>
          <DepartmentTabs departments={departments} departmentId={departmentId} onChange={setDepartmentId} />
          <TeamTrainingsCard key={departmentId} departmentId={departmentId} />
        </>
      )}
    </div>
  );
}
