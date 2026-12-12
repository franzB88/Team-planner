/**
 * Field Planner, the planning tasks as overview (docs/field-planner.md, "Planning tasks"): all
 * tasks of a department by project or by person, one task opened at the side with its note and
 * its documents and pictures, and the form a lead gives tasks with. Used by the tasks page, the
 * page of a project, the page of a team member and the opened position of the schedule.
 */
import { useCallback, useEffect, useRef, useState, type FormEvent, type ReactNode } from 'react';
import {
  ApiError, fieldPlanner, type PlannerProject, type PlannerTask, type PlannerTaskDetail, type StandardTasks,
  type Team,
} from '../../lib/api';
import { navigate } from '../../lib/router';
import { prepareAttachment } from '../../lib/photos';
import { errorText, useLanguage, useT } from '../../i18n';
import { Drawer, ProjectLinks } from './AssignmentDrawer';
import { ClipIcon } from '../shared/ClipIcon';
import { addDays, today } from './schedule';

const code = (e: unknown) => (e instanceof ApiError ? e.code : 'unknown');
/** What the file field offers; the server decides by the content. */
const FILE_TYPES = 'image/*,.pdf,.doc,.docx,.xls,.xlsx,.ppt,.pptx';

function useDay() {
  const language = useLanguage();
  return (iso: string) => new Date(`${iso}T00:00:00Z`).toLocaleDateString(language, { timeZone: 'UTC', day: '2-digit', month: '2-digit', year: 'numeric' });
}

const late = (task: PlannerTask) => !task.done && task.dueDay !== null && task.dueDay < today();

/** Planning tasks as lines: the tick for whoever may tick, a click on the line opens the task. */
export function TaskList({ tasks, withPerson = false, withProject = true, plain = false, canTick, onDone, onOpen }: {
  tasks: PlannerTask[];
  withPerson?: boolean;
  withProject?: boolean;
  /** Only the task itself and its due day, as in an opened job (Franz, 2026-12-07). */
  plain?: boolean;
  canTick: boolean;
  onDone: (task: PlannerTask, done: boolean) => void;
  onOpen: (task: PlannerTask) => void;
}) {
  const t = useT();
  const x = t.fieldPlanner.tasks;
  const day = useDay();
  return (
    <ul className="plain-list planner-tasks">
      {tasks.map((task) => (
        <li key={task.id} className={task.done ? 'is-done' : undefined}>
          {canTick && <input type="checkbox" checked={task.done} aria-label={x.done} onChange={(e) => onDone(task, e.target.checked)} />}
          <button type="button" className="planner-task-line" onClick={() => onOpen(task)}>
            <strong>{task.title}{task.files > 0 && <span className="planner-task-clip" role="img" aria-label={x.attached(task.files)} title={x.attached(task.files)}><ClipIcon /></span>}</strong>
            {!plain && <span className="muted">
              {[withPerson ? task.person : null, withProject ? task.project : null, task.role, task.phase, task.forProject ? x.forProject : null, task.standard ? null : x.individual]
                .filter(Boolean).join(' · ')}
            </span>}
          </button>
          {task.dueDay && <span className={`status ${late(task) ? 'status-error' : 'status-deactivated'}`}>{x.due(day(task.dueDay))}</span>}
        </li>
      ))}
    </ul>
  );
}

/** The tasks in groups, one per project or per person; the heading opens that project or person where the page knows the way. */
export function TaskGroups({ tasks, by, canTick, onDone, onOpen, link, folded = false, showPerson = by === 'project', showProject = by === 'person' }: {
  tasks: PlannerTask[];
  by: 'project' | 'person';
  canTick: boolean;
  onDone: (task: PlannerTask, done: boolean) => void;
  onOpen: (task: PlannerTask) => void;
  /** Where the heading of a group leads; null for a group without a page. */
  link?: (task: PlannerTask) => string | null;
  /** Whether a line names the person and the project; not where the page is about that one already. */
  showPerson?: boolean;
  showProject?: boolean;
  /** The groups start folded: only their headings with the counters (long lists of a department). */
  folded?: boolean;
}) {
  const t = useT();
  const x = t.fieldPlanner.tasks;
  const key = (task: PlannerTask) => (by === 'project' ? task.projectId ?? '' : task.personId);
  const groups = new Map<string, PlannerTask[]>();
  for (const task of tasks) groups.set(key(task), [...(groups.get(key(task)) ?? []), task]);
  const name = (task: PlannerTask) => (by === 'project' ? task.project ?? x.noProject : task.person);
  const sorted = [...groups.values()].sort((a, b) => name(a[0]).localeCompare(name(b[0])));
  return (
    <div className="stack">
      {sorted.map((list) => {
        const to = link?.(list[0]) ?? null;
        const open = list.filter((task) => !task.done).length;
        const overdue = list.filter(late).length;
        return (
          <details key={key(list[0])} className="planner-task-fold" open={!folded}>
            <summary className="row planner-task-group">
              {to ? <button type="button" className="plan-link" onClick={() => navigate(to)}><strong>{name(list[0])}</strong></button> : <strong>{name(list[0])}</strong>}
              <span className="status status-deactivated">{x.open(open)}</span>
              {overdue > 0 && <span className="status status-error">{x.late(overdue)}</span>}
            </summary>
            <TaskList tasks={list} withPerson={showPerson} withProject={showProject} canTick={canTick} onDone={onDone} onOpen={onOpen} />
          </details>
        );
      })}
    </div>
  );
}

/** One task opened at the side: what it is, the note, the documents and pictures, the tick. */
export function TaskDrawer({ taskId, onClose, onChanged }: { taskId: string; onClose: () => void; onChanged: () => void }) {
  const t = useT();
  const x = t.fieldPlanner.tasks;
  const day = useDay();
  const [detail, setDetail] = useState<PlannerTaskDetail | null>(null);
  const [edit, setEdit] = useState({ title: '', dueDay: '', note: '' });
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const picker = useRef<HTMLInputElement>(null);

  const load = useCallback(() => fieldPlanner.task(taskId).then((d) => {
    setDetail(d);
    setEdit({ title: d.task.title, dueDay: d.task.dueDay ?? '', note: d.note });
  }, (e) => setError(code(e))), [taskId]);
  useEffect(() => { void load(); }, [load]);

  const run = async (work: () => Promise<unknown>) => {
    setError(null);
    try {
      await work();
      await load();
      onChanged();
    } catch (e) {
      setError(code(e));
    }
  };
  // Every field is saved when it is left; there is no form to send.
  const save = (patch: Partial<typeof edit>) => {
    const next = { ...edit, ...patch };
    if (!detail || !next.title.trim() || (next.title === detail.task.title && next.dueDay === (detail.task.dueDay ?? '') && next.note === detail.note)) return;
    void run(() => fieldPlanner.changeTask(taskId, { title: next.title, dueDay: next.dueDay || null, note: next.note }));
  };
  async function attach(files: FileList | null) {
    if (!files || files.length === 0) return;
    setBusy(true);
    await run(async () => {
      for (const file of files) {
        const { blob, name } = await prepareAttachment(file);
        await fieldPlanner.attachTaskFile(taskId, blob, name);
      }
    });
    setBusy(false);
    if (picker.current) picker.current.value = '';
  }

  if (!detail) return <Drawer title={x.title} onClose={onClose}>{error ? <p className="alert alert-bad" role="alert">{errorText(t, error)}</p> : <p className="muted">{t.common.loading}</p>}</Drawer>;
  const { task } = detail;
  const pictures = detail.files.filter((f) => f.isImage);
  const documents = detail.files.filter((f) => !f.isImage);
  return (
    <Drawer title={task.title} onClose={onClose}
      subtitle={<span className={`status ${task.done ? 'status-active' : late(task) ? 'status-error' : 'status-deactivated'}`}>{task.done ? x.stateDone : late(task) ? x.stateLate : x.stateOpen}</span>}>
      {error && <p className="alert alert-bad" role="alert">{errorText(t, error)}</p>}
      {task.projectId && task.projectInUse && <ProjectLinks projectId={task.projectId} />}
      <dl className="planner-facts">
        <dt>{t.fieldPlanner.plan.person}</dt><dd>{task.person}</dd>
        {task.project && <><dt>{t.fieldPlanner.plan.project}</dt><dd>{task.project}</dd></>}
        {!detail.canEdit && task.dueDay && <><dt>{x.dueDay}</dt><dd>{day(task.dueDay)}</dd></>}
        {task.phase && <><dt>{x.phase}</dt><dd>{task.phase}</dd></>}
        <dt>{x.kind}</dt><dd>{[task.standard ? x.standardKind : x.individual, task.forProject ? x.projectKind : null].filter(Boolean).join(' · ')}</dd>
        {detail.createdBy && <><dt>{x.givenBy}</dt><dd>{detail.createdBy}</dd></>}
      </dl>
      {detail.canEdit ? (
        <>
          <div className="form-grid planner-drawer-grid">
            <label className="field">
              <span>{x.title}</span>
              <input maxLength={200} value={edit.title} onChange={(e) => setEdit({ ...edit, title: e.target.value })} onBlur={() => save({})} />
            </label>
            <label className="field">
              <span>{x.dueDay}</span>
              <input type="date" value={edit.dueDay} onChange={(e) => { setEdit({ ...edit, dueDay: e.target.value }); save({ dueDay: e.target.value }); }} />
            </label>
          </div>
          <label className="field">
            <span>{t.fieldPlanner.plan.note}</span>
            <textarea rows={3} maxLength={2000} value={edit.note} onChange={(e) => setEdit({ ...edit, note: e.target.value })} onBlur={() => save({})} />
          </label>
        </>
      ) : detail.note && <p className="planner-task-note">{detail.note}</p>}
      {detail.handOverTo && detail.handOverTo.length > 0 && !task.done && (
        <label className="field">
          <span>{x.handOver}</span>
          <select value="" onChange={(e) => { if (e.target.value) void run(() => fieldPlanner.handOverTask(taskId, e.target.value)); }}>
            <option value="">{task.person}</option>
            {detail.handOverTo.map((who) => <option key={who.id} value={who.id}>{who.name}</option>)}
          </select>
          <span className="hint">{x.handOverHint}</span>
        </label>
      )}
      <fieldset className="stack choice-set">
        <legend>{x.files}</legend>
        {pictures.length > 0 && (
          <div className="planner-thumbs">
            {pictures.map((f) => (
              <figure key={f.id}>
                <a href={f.url} target="_blank" rel="noreferrer"><img src={f.url} alt={f.fileName ?? ''} /></a>
                {f.canRemove && <button type="button" className="planner-thumb-x" aria-label={`${t.fieldPlanner.team.remove}: ${f.fileName ?? ''}`} onClick={() => void run(() => fieldPlanner.removeTaskFile(taskId, f.id))}>×</button>}
              </figure>
            ))}
          </div>
        )}
        {documents.length > 0 && (
          <ul className="plain-list planner-tasks">
            {documents.map((f) => (
              <li key={f.id}>
                <span className="chip planner-file-kind">{(f.fileName?.split('.').pop() ?? '').toUpperCase().slice(0, 4)}</span>
                <a className="grow planner-file-name" href={f.url} target="_blank" rel="noreferrer">{f.fileName ?? x.file}</a>
                {f.canRemove && <button type="button" className="btn btn-ghost btn-small" onClick={() => void run(() => fieldPlanner.removeTaskFile(taskId, f.id))}>{t.fieldPlanner.team.remove}</button>}
              </li>
            ))}
          </ul>
        )}
        {detail.files.length === 0 && <p className="muted">{x.noFiles}</p>}
        {detail.canTick && (
          <>
            <input ref={picker} type="file" hidden multiple accept={FILE_TYPES} onChange={(e) => void attach(e.target.files)} />
            <div className="row">
              <button type="button" className="btn" disabled={busy} onClick={() => picker.current?.click()}>{busy ? x.attaching : x.attach}</button>
            </div>
            <p className="hint">{x.filesHint}</p>
          </>
        )}
      </fieldset>
      <div className="row">
        {detail.canTick && <button type="button" className="btn btn-primary" onClick={() => void run(() => fieldPlanner.setTaskDone(taskId, !task.done))}>{task.done ? x.markOpen : x.markDone}</button>}
        {detail.canEdit && (
          <button type="button" className="btn btn-ghost btn-danger"
            onClick={() => { fieldPlanner.removeTask(task.departmentId, taskId).then(() => { onChanged(); onClose(); }, (e) => setError(code(e))); }}>{x.removeTask}</button>
        )}
      </div>
    </Drawer>
  );
}

/**
 * A lead gives tasks: to one person, for a project or without one, the standard tasks of the
 * department by ticking them and as many individual ones as needed.
 */
export function AssignTasks({ departmentId, team, standard, personId, projectId, onClose, onDone }: {
  departmentId: string;
  team: Team;
  standard: StandardTasks;
  /** Given by the page the form was opened on. */
  personId?: string;
  projectId?: string;
  onClose: () => void;
  onDone: () => void;
}) {
  const t = useT();
  const x = t.fieldPlanner.tasks;
  const [projects, setProjects] = useState<PlannerProject[]>([]);
  const [person, setPerson] = useState(personId ?? '');
  const [project, setProject] = useState(projectId ?? '');
  const [chosen, setChosen] = useState<string[]>([]);
  const [own, setOwn] = useState([{ title: '', dueDay: '', forProject: false }]);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  useEffect(() => { fieldPlanner.projects().then((list) => setProjects(list.items.filter((p) => p.status !== 'Closed' || p.id === projectId)), () => undefined); }, [projectId]);
  const people = team.members.filter((m) => m.userId);
  const written = own.filter((o) => o.title.trim());

  async function submit(e: FormEvent) {
    e.preventDefault();
    setBusy(true);
    setError(null);
    try {
      for (const id of chosen) await fieldPlanner.addTask(departmentId, { personId: person, title: '', dueDay: null, projectId: project || null, standardTaskId: id });
      for (const o of written) await fieldPlanner.addTask(departmentId, { personId: person, title: o.title.trim(), dueDay: o.dueDay || null, projectId: project || null, forProject: o.forProject && !!project });
      onDone();
    } catch (err) {
      setError(code(err));
      setBusy(false);
    }
  }

  return (
    <Drawer title={x.assign} onClose={onClose}>
      <form className="stack" onSubmit={(e) => void submit(e)}>
        {error && <p className="alert alert-bad" role="alert">{errorText(t, error)}</p>}
        <label className="field">
          <span>{t.fieldPlanner.plan.person}</span>
          <select required value={person} onChange={(e) => setPerson(e.target.value)}>
            <option value="" />
            {people.map((m) => <option key={m.personId} value={m.personId}>{m.name}</option>)}
          </select>
        </label>
        <p className="hint">{x.assignPeopleHint}</p>
        <label className="field">
          <span>{t.fieldPlanner.plan.project}</span>
          <select value={project} onChange={(e) => setProject(e.target.value)}>
            <option value="">{x.noProject}</option>
            {projects.map((p) => <option key={p.id} value={p.id}>{p.shortCode} · {p.code} · {p.name}</option>)}
          </select>
        </label>
        {/* The individual tasks first, the list of all standard tasks after them (Franz, 2026-12-07). */}
        <fieldset className="stack choice-set">
          <legend>{x.individualTasks}</legend>
          {own.map((o, i) => (
            <div key={i} className="row">
              <input className="planner-input grow" maxLength={200} value={o.title} placeholder={x.title} aria-label={`${x.title} ${i + 1}`}
                onChange={(e) => setOwn(own.map((v, n) => (n === i ? { ...v, title: e.target.value } : v)))} />
              <input className="planner-input planner-when" type="date" value={o.dueDay} aria-label={`${x.dueDay} ${i + 1}`}
                onChange={(e) => setOwn(own.map((v, n) => (n === i ? { ...v, dueDay: e.target.value } : v)))} />
              {project && (
                <label className="check" title={x.scopeHint}>
                  <input type="checkbox" checked={o.forProject} onChange={(e) => setOwn(own.map((v, n) => (n === i ? { ...v, forProject: e.target.checked } : v)))} /> {x.forProject}
                </label>
              )}
            </div>
          ))}
          <div className="row"><button type="button" className="btn btn-ghost planner-back" onClick={() => setOwn([...own, { title: '', dueDay: '', forProject: false }])}>{x.anotherTask}</button></div>
        </fieldset>
        {standard.tasks.length > 0 && (
          <fieldset className="stack choice-set">
            <legend>{x.standard}</legend>
            {standard.tasks.map((task) => (
              <label key={task.id} className="check">
                <input type="checkbox" checked={chosen.includes(task.id)} onChange={(e) => setChosen(e.target.checked ? [...chosen, task.id] : chosen.filter((id) => id !== task.id))} />
                {' '}{task.title}<span className="muted">{[task.phase, task.forProject ? x.forProject : null].filter(Boolean).map((v) => ` · ${v}`).join('')}</span>
              </label>
            ))}
          </fieldset>
        )}
        <div className="row">
          <button type="submit" className="btn btn-primary" disabled={busy || !person || chosen.length + written.length === 0}>{x.assignSubmit(chosen.length + written.length)}</button>
          <button type="button" className="btn btn-ghost" onClick={onClose}>{t.common.cancel}</button>
        </div>
      </form>
    </Drawer>
  );
}

/**
 * The own tasks in one project, for the person who opens the own position in the schedule: a team
 * member does not read the tasks of the department, only the own ones.
 */
export function OwnProjectTasks({ projectId }: { projectId: string }) {
  const t = useT();
  const [tasks, setTasks] = useState<PlannerTask[] | null>(null);
  const [opened, setOpened] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const load = useCallback(() => {
    fieldPlanner.myTasks().then((mine) => { setTasks(mine.tasks.filter((task) => task.projectId === projectId)); setError(null); }, (e) => setError(code(e)));
  }, [projectId]);
  useEffect(load, [load]);
  if (error) return <p className="alert alert-bad" role="alert">{errorText(t, error)}</p>;
  if (!tasks) return <p className="muted">{t.common.loading}</p>;
  return (
    <>
      {tasks.length === 0 ? <p className="muted">{t.fieldPlanner.tasks.noneMine}</p>
        : <TaskList tasks={tasks} plain canTick onDone={(task, value) => { fieldPlanner.setTaskDone(task.id, value).then(load, (e) => setError(code(e))); }} onOpen={(task) => setOpened(task.id)} />}
      {opened && <TaskDrawer key={opened} taskId={opened} onClose={() => setOpened(null)} onChanged={load} />}
    </>
  );
}

/**
 * The planning tasks of a department: three numbers that set the filter when clicked, the tasks with their filters, a click
 * for more, and for a lead "Assign tasks". Cut to one project or one person on their pages.
 */
export function DepartmentTasks({ departmentId, projectId, personId, title, bare = false }: {
  departmentId: string;
  projectId?: string;
  personId?: string;
  title?: ReactNode;
  /** Inside an opened job: no numbers, no card, no filters; only the tasks and "Assign tasks". */
  bare?: boolean;
}) {
  const t = useT();
  const x = t.fieldPlanner.tasks;
  const [tasks, setTasks] = useState<PlannerTask[] | null>(null);
  const [standard, setStandard] = useState<StandardTasks | null>(null);
  const [team, setTeam] = useState<Team | null>(null);
  // The filters (Franz, 2026-12-03): one list, cut by project, person, state and due day.
  const [filter, setFilter] = useState({ project: '', person: '', state: 'open', due: '' });
  // A department's list is grouped, by person or by project (UX review 2026-12-07): 19 nearly equal lines were hard to read.
  const [groupBy, setGroupBy] = useState<'person' | 'project'>('person');
  const [opened, setOpened] = useState<string | null>(null);
  const [assigning, setAssigning] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const fail = (e: unknown) => setError(code(e));

  const load = useCallback(() => { fieldPlanner.tasks(departmentId, { projectId, personId }).then((list) => { setTasks(list); setError(null); }, fail); }, [departmentId, projectId, personId]);
  useEffect(load, [load]);
  useEffect(() => {
    fieldPlanner.standardTasks(departmentId).then(setStandard, () => undefined);
    fieldPlanner.team(departmentId).then(setTeam, () => undefined);
  }, [departmentId]);

  if (!tasks) return error ? <p className="alert alert-bad" role="alert">{errorText(t, error)}</p> : <p className="muted">{t.common.loading}</p>;
  const canEdit = standard?.canEdit ?? false;
  const done = (task: PlannerTask, value: boolean) => { fieldPlanner.setTaskDone(task.id, value).then(load, fail); };
  const distinct = (pairs: [string, string][]) => [...new Map(pairs).entries()].sort((a, b) => a[1].localeCompare(b[1]));
  const projectsIn = distinct(tasks.filter((task) => task.projectId).map((task) => [task.projectId!, task.project ?? '']));
  const peopleIn = distinct(tasks.map((task) => [task.personId, task.person]));
  const until = filter.due ? addDays(today(), Number(filter.due)) : null;
  // Inside a job every task of it stands there, without filters.
  const shown = bare ? tasks : tasks.filter((task) => (!filter.project || (filter.project === '-' ? !task.projectId : task.projectId === filter.project))
    && (!filter.person || task.personId === filter.person)
    && (filter.state === 'all' || (filter.state === 'open' && !task.done) || (filter.state === 'late' && late(task)) || (filter.state === 'done' && task.done))
    && (!until || (task.dueDay !== null && task.dueDay <= until)));
  const body = (
    <>
      <div className="row planner-task-head">
        {title ? <h2>{title}</h2> : <span />}
        {canEdit && team && standard && <button type="button" className="btn btn-primary" onClick={() => setAssigning(true)}>{x.assign}</button>}
      </div>
      {error && <p className="alert alert-bad" role="alert">{errorText(t, error)}</p>}
      {!bare && <div className="row planner-task-filters">
        {!projectId && !personId && (
          <span className="seg" role="group" aria-label={x.groupBy}>
            <button type="button" className={`btn btn-small${groupBy === 'person' ? ' btn-primary' : ''}`} aria-pressed={groupBy === 'person'} onClick={() => setGroupBy('person')}>{x.byPerson}</button>
            <button type="button" className={`btn btn-small${groupBy === 'project' ? ' btn-primary' : ''}`} aria-pressed={groupBy === 'project'} onClick={() => setGroupBy('project')}>{x.byProject}</button>
          </span>
        )}
        {!projectId && (
          <select className="planner-input" value={filter.project} aria-label={t.fieldPlanner.plan.project} onChange={(e) => setFilter({ ...filter, project: e.target.value })}>
            <option value="">{x.filters.allProjects}</option>
            {projectsIn.map(([id, name]) => <option key={id} value={id}>{name}</option>)}
            {tasks.some((task) => !task.projectId) && <option value="-">{x.noProject}</option>}
          </select>
        )}
        {!personId && (
          <select className="planner-input" value={filter.person} aria-label={t.fieldPlanner.plan.person} onChange={(e) => setFilter({ ...filter, person: e.target.value })}>
            <option value="">{x.filters.allPeople}</option>
            {peopleIn.map(([id, name]) => <option key={id} value={id}>{name}</option>)}
          </select>
        )}
        <select className="planner-input" value={filter.state} aria-label={x.filters.state} onChange={(e) => setFilter({ ...filter, state: e.target.value })}>
          <option value="open">{x.stateOpen}</option>
          <option value="late">{x.stateLate}</option>
          <option value="done">{x.stateDone}</option>
          <option value="all">{x.filters.allStates}</option>
        </select>
        <select className="planner-input" value={filter.due} aria-label={x.dueDay} onChange={(e) => setFilter({ ...filter, due: e.target.value })}>
          <option value="">{x.filters.anyTime}</option>
          <option value="7">{x.filters.dueWithin(7)}</option>
          <option value="30">{x.filters.dueWithin(30)}</option>
        </select>
      </div>}
      {tasks.length === 0 ? <p className="muted">{x.noneDepartment}</p> : shown.length === 0 ? <p className="muted">{x.filters.none}</p>
        : bare || (projectId && personId) ? <TaskList tasks={shown} withPerson={!personId} withProject={!projectId} plain={bare} canTick={canEdit} onDone={done} onOpen={(task) => setOpened(task.id)} />
          : <TaskGroups tasks={shown} by={personId ? 'project' : projectId ? 'person' : groupBy} folded={shown.length > 12} canTick={canEdit} onDone={done} onOpen={(task) => setOpened(task.id)} />}
      {!bare && <p className="hint">{x.clickHint}</p>}
    </>
  );
  return (
    <>
      {!bare && (
        <div className="planner-stats">
          {/* A click on a number sets the filter to it (Franz, 2026-12-03). */}
          <button type="button" aria-pressed={filter.state === 'open'} className={filter.state === 'open' ? 'is-on' : undefined} onClick={() => setFilter({ ...filter, state: 'open' })}>
            <b>{tasks.filter((task) => !task.done).length}</b><span>{x.statOpen}</span>
          </button>
          <button type="button" aria-pressed={filter.state === 'late'} className={`${tasks.some(late) ? 'is-bad' : ''}${filter.state === 'late' ? ' is-on' : ''}`} onClick={() => setFilter({ ...filter, state: 'late' })}>
            <b>{tasks.filter(late).length}</b><span>{x.statLate}</span>
          </button>
          <button type="button" aria-pressed={filter.state === 'done'} className={filter.state === 'done' ? 'is-on' : undefined} onClick={() => setFilter({ ...filter, state: 'done' })}>
            <b>{tasks.filter((task) => task.done).length}</b><span>{projectId || personId ? x.statDone : x.statDoneLately}</span>
          </button>
        </div>
      )}
      {bare ? <div className="stack">{body}</div> : <section className="card stack">{body}</section>}
      {opened && <TaskDrawer key={opened} taskId={opened} onClose={() => setOpened(null)} onChanged={load} />}
      {assigning && team && standard && (
        <AssignTasks departmentId={departmentId} team={team} standard={standard} personId={personId} projectId={projectId} onClose={() => setAssigning(false)}
          onDone={() => { setAssigning(false); load(); }} />
      )}
    </>
  );
}
