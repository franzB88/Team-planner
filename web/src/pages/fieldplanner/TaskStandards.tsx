/**
 * Field Planner, Set-up, "Standard tasks" (docs/field-planner.md, "Planning tasks"): the standard
 * tasks of a department, which of them a project gives, and the task sets. Kept by the lead; a
 * master admin reads.
 */
import { useCallback, useEffect, useState, type FormEvent } from 'react';
import {
  ApiError, fieldPlanner, type PlannerProject, type StandardTask, type StandardTaskInput, type StandardTasks, type TaskSelection,
} from '../../lib/api';
import { errorText, useT } from '../../i18n';

const code = (e: unknown) => (e instanceof ApiError ? e.code : 'unknown');

const EMPTY_STANDARD: StandardTaskInput = { title: '', phase: '', anchor: 'FirstDay', offsetDays: 0, preselected: true, forProject: false };

/** One standard task as a line of fields: when it is due is "so many days before or after the first or last day". */
function StandardTaskRow({ value, onSave, onRemove }: { value: StandardTask | null; onSave: (input: StandardTaskInput) => Promise<void>; onRemove?: () => void }) {
  const t = useT();
  const x = t.fieldPlanner.tasks;
  const [input, setInput] = useState<StandardTaskInput>(value ?? EMPTY_STANDARD);
  const [dirty, setDirty] = useState(false);
  const set = (patch: Partial<StandardTaskInput>) => { setInput((v) => ({ ...v, ...patch })); setDirty(true); };
  const before = input.offsetDays < 0;
  async function submit(e: FormEvent) {
    e.preventDefault();
    await onSave(input);
    setDirty(false);
    if (!value) setInput(EMPTY_STANDARD);
  }
  return (
    <form className="row planner-standard" onSubmit={(e) => void submit(e)}>
      <input className="planner-input grow" required maxLength={200} value={input.title} placeholder={x.title} aria-label={x.title} onChange={(e) => set({ title: e.target.value })} />
      <input className="planner-input" maxLength={50} value={input.phase} placeholder={x.phase} aria-label={x.phase} onChange={(e) => set({ phase: e.target.value })} />
      <input className="planner-input planner-days" type="number" min={0} max={366} value={Math.abs(input.offsetDays)} aria-label={x.days}
        onChange={(e) => set({ offsetDays: (before ? -1 : 1) * Math.abs(Number(e.target.value)) })} />
      <select className="planner-input planner-when" value={`${before ? 'before' : 'after'}:${input.anchor}`} aria-label={x.when}
        onChange={(e) => {
          const [side, anchor] = e.target.value.split(':');
          set({ anchor: anchor as StandardTask['anchor'], offsetDays: (side === 'before' ? -1 : 1) * Math.abs(input.offsetDays) });
        }}>
        <option value="before:FirstDay">{x.whens.beforeFirst}</option>
        <option value="after:FirstDay">{x.whens.afterFirst}</option>
        <option value="before:LastDay">{x.whens.beforeLast}</option>
        <option value="after:LastDay">{x.whens.afterLast}</option>
      </select>
      <select className="planner-input planner-when" value={input.forProject ? 'project' : 'person'} aria-label={x.scope} title={x.scopeHint}
        onChange={(e) => set({ forProject: e.target.value === 'project' })}>
        <option value="person">{x.scopes.person}</option>
        <option value="project">{x.scopes.project}</option>
      </select>
      <label className="check" title={x.preselectedHint}><input type="checkbox" checked={input.preselected} onChange={(e) => set({ preselected: e.target.checked })} /> {x.preselected}</label>
      <button type="submit" className={`btn${value ? ' btn-ghost' : ''}`} disabled={value !== null && !dirty}>{value ? t.fieldPlanner.team.save : x.addStandard}</button>
      {onRemove && <button type="button" className="btn btn-ghost" onClick={onRemove}>{t.fieldPlanner.team.remove}</button>}
    </form>
  );
}

/** Checkboxes of the standard tasks: the choice of a project. */
function TaskChoice({ tasks, chosen, onChange }: { tasks: StandardTask[]; chosen: string[]; onChange: (ids: string[]) => void }) {
  return (
    <div className="choice-list">
      {tasks.map((task) => (
        <label key={task.id} className="check">
          <input type="checkbox" checked={chosen.includes(task.id)} onChange={(e) => onChange(e.target.checked ? [...chosen, task.id] : chosen.filter((id) => id !== task.id))} /> {task.title}
        </label>
      ))}
    </div>
  );
}

/** The standard tasks of one department and the choice per project. Job types (task sets) are gone (Franz, 2026-12-07). */
/** @param withProjects Whether the person reads the project register: only then the tasks are chosen per project here. */
export function StandardTasksSetup({ departmentId, withProjects = true }: { departmentId: string; withProjects?: boolean }) {
  const t = useT();
  const x = t.fieldPlanner.tasks;
  const [standard, setStandard] = useState<StandardTasks | null>(null);
  // Null while the register cannot be read: a team member with the "Admin" page keeps the lists, not the projects.
  const [projects, setProjects] = useState<PlannerProject[] | null>(null);
  const [projectId, setProjectId] = useState('');
  const [selection, setSelection] = useState<TaskSelection | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [saved, setSaved] = useState(false);
  const fail = (e: unknown) => setError(code(e));

  const load = useCallback(() => { setError(null); fieldPlanner.standardTasks(departmentId).then(setStandard, fail); }, [departmentId]);
  useEffect(load, [load]);
  const canEdit = standard?.canEdit ?? false;
  useEffect(() => {
    if (canEdit && withProjects) fieldPlanner.projects().then((list) => setProjects(list.items.filter((p) => p.status !== 'Closed')), () => setProjects(null));
  }, [canEdit, withProjects]);
  useEffect(() => {
    setSelection(null);
    setSaved(false);
    if (projectId) fieldPlanner.taskSelection(departmentId, projectId).then(setSelection, fail);
  }, [departmentId, projectId]);
  const run = (work: () => Promise<unknown>) => work().then(load, fail);

  if (!standard) return error ? <p className="alert alert-bad" role="alert">{errorText(t, error)}</p> : <p className="muted">{t.common.loading}</p>;
  return (
    <>
      {error && <p className="alert alert-bad" role="alert">{errorText(t, error)}</p>}
      <section className="card stack">
        <h2>{x.standard}</h2>
        <p className="hint">{x.standardHint} {x.scopeHint}</p>
        {standard.tasks.length === 0 && <p className="muted">{x.noStandard}</p>}
        {standard.tasks.map((task) => (canEdit ? (
          <StandardTaskRow key={task.id} value={task} onSave={(input) => run(() => fieldPlanner.putStandardTask(departmentId, task.id, input))}
            onRemove={() => { if (window.confirm(x.confirmRemoveStandard(task.title))) void run(() => fieldPlanner.removeStandardTask(departmentId, task.id)); }} />
        ) : <p key={task.id}>{task.title} <span className="muted">{[task.phase, task.forProject ? x.scopes.project : x.scopes.person].filter(Boolean).join(' · ')}</span></p>))}
        {canEdit && <StandardTaskRow value={null} onSave={(input) => run(() => fieldPlanner.putStandardTask(departmentId, null, input))} />}
      </section>
      {canEdit && standard.tasks.length > 0 && (
        <>
          {projects && <section className="card stack">
            <h2>{x.perProject}</h2>
            <p className="hint">{x.perProjectHint}</p>
            <select className="planner-input grow" value={projectId} aria-label={t.fieldPlanner.plan.project} onChange={(e) => setProjectId(e.target.value)}>
              <option value="">{t.fieldPlanner.plan.project}</option>
              {projects.map((p) => <option key={p.id} value={p.id}>{p.shortCode !== p.code ? `${p.shortCode} · ` : ''}{p.code} · {p.name}</option>)}
            </select>
            {selection && (
              <>
                {!selection.chosen && <p className="muted">{x.notChosen}</p>}
                <TaskChoice tasks={standard.tasks} chosen={selection.standardTaskIds} onChange={(ids) => { setSelection({ ...selection, standardTaskIds: ids }); setSaved(false); }} />
                <div className="row">
                  <button type="button" className="btn btn-primary"
                    onClick={() => { fieldPlanner.setTaskSelection(departmentId, projectId, selection.standardTaskIds).then((s) => { setSelection(s); setSaved(true); }, fail); }}>{t.fieldPlanner.team.save}</button>
                  {saved && <span className="muted">{t.fieldPlanner.team.saved}</span>}
                </div>
              </>
            )}
          </section>}
        </>
      )}
    </>
  );
}
