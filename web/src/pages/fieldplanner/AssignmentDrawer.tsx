/**
 * A position of the schedule, opened at the side of the plan (docs/field-planner.md, "Planning by
 * dragging"). Whoever plans changes it right there: every field is saved as it is changed, there
 * is no form to send. Everybody else reads it; the person planned enters their own days and
 * travel data below (`AssignmentExtras`).
 */
import { useEffect, useState, type ReactNode } from 'react';
import { ApiError, fieldPlanner, type AssignmentInput, type CodeEntry, type PlannedAssignment, type PlannerCodes, type PlannerProject, type Schedule } from '../../lib/api';
import { errorText, useT } from '../../i18n';
import { AssignmentExtras } from './AssignmentExtras';
import { navigate } from '../../lib/router';
import { PlantPicker } from './PlantPicker';
import { DepartmentTasks, OwnProjectTasks } from './Tasks';
import { useDay } from './Timeline';

const code = (e: unknown) => (e instanceof ApiError ? e.code : 'unknown');

export const inputOf = (a: PlannedAssignment, patch: Partial<AssignmentInput> = {}): AssignmentInput => ({
  personId: a.personId, kind: a.kind, projectId: a.projectId, wbsElementId: a.wbsElementId, costCenterId: a.costCenterId, function: a.function, field: a.field,
  trades: a.trades, firstDay: a.firstDay, lastDay: a.lastDay, daysPerWeek: a.daysPerWeek, note: a.note, ...patch,
});

/** The panel at the side: a heading, a way to close it, and what it is about. */
/**
 * From an assignment or a task straight to the drawings and the project information of its
 * project (Franz, 2026-12-03). They stay where they are, in the project itself (one place per
 * information); here are only the two ways there. What the person may see is decided there.
 */
export function ProjectLinks({ projectId, inUse = true, onSchedule }: {
  projectId: string;
  /** The rest of the app uses the project: only then it has drawings and project information to open. */
  inUse?: boolean;
  /** From an opened job also to the schedule of its project (Franz, 2026-12-07). */
  onSchedule?: () => void;
}) {
  const t = useT();
  const p = t.fieldPlanner.plan;
  if (!inUse && !onSchedule) return null;
  return (
    <div className="row planner-project-links">
      <span className="muted">{p.inProject}</span>
      {inUse && <button type="button" className="btn btn-small" onClick={() => navigate(`/projects/${projectId}/drawings`)}>{p.openDrawings}</button>}
      {inUse && <button type="button" className="btn btn-small" onClick={() => navigate(`/projects/${projectId}/overview`)}>{p.openProjectInfo}</button>}
      {onSchedule && <button type="button" className="btn btn-small" onClick={onSchedule}>{p.openProjectSchedule}</button>}
    </div>
  );
}

export function Drawer({ title, subtitle, onClose, children }: { title: ReactNode; subtitle?: ReactNode; onClose: () => void; children: ReactNode }) {
  const t = useT();
  useEffect(() => {
    const key = (e: KeyboardEvent) => { if (e.key === 'Escape') onClose(); };
    window.addEventListener('keydown', key);
    return () => window.removeEventListener('keydown', key);
  }, [onClose]);
  return (
    <>
      <div className="planner-drawer-shade" onClick={onClose} />
      <aside className="planner-drawer stack" role="dialog" aria-label={typeof title === 'string' ? title : undefined}>
        <div className="row planner-drawer-head">
          <div className="grow">
            <h2>{title}</h2>
            {subtitle && <p className="muted">{subtitle}</p>}
          </div>
          <button type="button" className="btn btn-ghost" onClick={onClose} aria-label={t.fieldPlanner.plan.close}>×</button>
        </div>
        {children}
      </aside>
    </>
  );
}

/** The options of a code list, under their headings where the list has some. */
export function codeOptions(list: CodeEntry[]): ReactNode {
  const option = (e: CodeEntry) => <option key={e.code} value={e.code}>{e.name ? `${e.code} · ${e.name}` : e.code}</option>;
  const groups = [...new Set(list.map((e) => e.group ?? ''))];
  return groups.map((g) => (g ? <optgroup key={g} label={g}>{list.filter((e) => e.group === g).map(option)}</optgroup> : list.filter((e) => !e.group).map(option)));
}

export function AssignmentDrawer({ schedule, codes, projects, assignment, onProjectSchedule, onChanged, onClose }: {
  schedule: Schedule;
  /** Null for whoever only reads. */
  codes: PlannerCodes | null;
  /** The register, for the name of a project the schedule does not carry. */
  projects: PlannerProject[];
  assignment: PlannedAssignment;
  /** Opens the schedule of the project of the job; missing where the job is opened in that schedule already. */
  onProjectSchedule?: (projectId: string) => void;
  onChanged: () => void;
  onClose: () => void;
}) {
  const t = useT();
  const p = t.fieldPlanner.plan;
  const day = useDay();
  const lead = schedule.canEdit && assignment.own && codes !== null;
  const [input, setInput] = useState<AssignmentInput>(() => inputOf(assignment));
  const [note, setNote] = useState(assignment.note);
  const [error, setError] = useState<string | null>(null);
  // Dragged in the plan while the panel is open: the days follow.
  useEffect(() => { setInput((v) => ({ ...v, firstDay: assignment.firstDay, lastDay: assignment.lastDay })); }, [assignment.firstDay, assignment.lastDay]);

  const project = schedule.projects.find((x) => x.id === input.projectId) ?? projects.find((x) => x.id === input.projectId);
  const center = schedule.costCenters.find((c) => c.id === input.costCenterId);
  const wbs = schedule.wbsElements.find((w) => w.id === input.wbsElementId);
  const person = schedule.people.find((x) => x.personId === input.personId);
  const work = input.kind === 'Work';
  const title = work ? (project ? `${project.name} · ${project.code}` : center ? `${center.number} · ${center.name}` : assignment.label) : p.kinds[input.kind];
  const subtitle = `${person?.name ?? p.nobodyYet} · ${day(input.firstDay)} – ${day(input.lastDay)}`;

  async function save(patch: Partial<AssignmentInput>) {
    const next = { ...input, ...patch };
    setInput(next);
    setError(null);
    try {
      await fieldPlanner.changeAssignment(schedule.departmentId, assignment.id, next);
    } catch (e) {
      setError(code(e));
    }
    onChanged();
  }

  /** The WBS element is an account and a plant suffix of the project; choosing them finds or adds it. */
  async function setWbs(account: string, suffix: string) {
    if (!input.projectId) return;
    if (!account) { void save({ wbsElementId: null }); return; }
    setError(null);
    try {
      const element = await fieldPlanner.addWbs(input.projectId, account, suffix);
      await save({ wbsElementId: element.id });
    } catch (e) {
      setError(code(e));
    }
  }

  async function remove() {
    try {
      await fieldPlanner.removeAssignment(schedule.departmentId, assignment.id);
      onClose();
      onChanged();
    } catch (e) {
      setError(code(e));
    }
  }

  // The tasks come first (Franz, 2026-12-03): whoever clicks a position wants to see what is to do.
  // One list only (Franz, 2026-12-07): no job type and no standard list per job any more; more tasks come with "Assign tasks".
  const tasks = assignment.kind === 'Work' && assignment.projectId && assignment.personId && (lead || assignment.mine) && (
    <fieldset className="stack choice-set">
      <legend>{p.tasksHere}</legend>
      {lead && <DepartmentTasks bare departmentId={schedule.departmentId} projectId={assignment.projectId} personId={assignment.personId} />}
      {!lead && <OwnProjectTasks projectId={assignment.projectId} />}
    </fieldset>
  );
  const links = assignment.kind === 'Work' && assignment.projectId && (
    <ProjectLinks projectId={assignment.projectId} inUse={schedule.projects.some((x) => x.id === assignment.projectId && x.inUse)}
      onSchedule={onProjectSchedule && (() => onProjectSchedule(assignment.projectId!))} />
  );
  if (!lead) {
    return (
      <Drawer title={title} subtitle={subtitle} onClose={onClose}>
        {links}
        {tasks}
        <dl className="planner-facts">
          {assignment.code && <><dt>{t.fieldPlanner.team.functionCode}</dt><dd>{assignment.code}</dd></>}
          {wbs && <><dt>{p.wbs}</dt><dd>{wbs.code}</dd></>}
          {assignment.department && <><dt>{p.plannedBy}</dt><dd>{assignment.department}</dd></>}
          {assignment.note && <><dt>{p.note}</dt><dd>{assignment.note}</dd></>}
        </dl>
        {assignment.overbooked && <p className="alert alert-bad">{p.overbookedHint}</p>}
        {assignment.own && <AssignmentExtras departmentId={schedule.departmentId} assignment={assignment} onChanged={onChanged} />}
        {assignment.own && assignment.mine && assignment.kind === 'Office' && (
          <div className="row">
            <button type="button" className="btn btn-danger" onClick={() => { fieldPlanner.removeOffice(schedule.departmentId, assignment.id).then(() => { onClose(); onChanged(); }, (e) => setError(code(e))); }}>{p.removeOffice}</button>
          </div>
        )}
        {error && <p className="alert alert-bad" role="alert">{errorText(t, error)}</p>}
      </Drawer>
    );
  }

  const kept = (list: CodeEntry[], current: string) => (current && !list.some((e) => e.code === current) ? [...list, { code: current, name: '' }] : list);
  return (
    <Drawer title={title} subtitle={subtitle} onClose={onClose}>
      {error && <p className="alert alert-bad" role="alert">{errorText(t, error)}</p>}
      {links}
      {assignment.overbooked && <p className="alert alert-bad">{p.overbookedHint}</p>}
      <div className="form-grid planner-drawer-grid">
        <label className="field planner-drawer-wide">
          <span>{p.person}</span>
          <select value={input.personId ?? ''} onChange={(e) => { if (e.target.value || work) void save({ personId: e.target.value || null }); }}>
            {work && <option value="">{p.nobodyYet}</option>}
            {schedule.people.map((x) => <option key={x.personId} value={x.personId}>{x.name}</option>)}
          </select>
        </label>
        <label className="field">
          <span>{p.firstDay}</span>
          <input type="date" required value={input.firstDay}
            onChange={(e) => { if (e.target.value) void save({ firstDay: e.target.value, lastDay: input.lastDay < e.target.value ? e.target.value : input.lastDay }); }} />
        </label>
        <label className="field">
          <span>{p.lastDay}</span>
          <input type="date" required min={input.firstDay} value={input.lastDay} onChange={(e) => { if (e.target.value && e.target.value >= input.firstDay) void save({ lastDay: e.target.value }); }} />
        </label>
      </div>
      {tasks}
      {work && (
        <div className="form-grid planner-drawer-grid">
          <label className="field">
            <span>{t.fieldPlanner.team.function}</span>
            <select value={input.function} onChange={(e) => void save(e.target.value ? { function: e.target.value } : { function: '', field: '' })}>
              <option value="">{t.fieldPlanner.team.noCode}</option>
              {codeOptions(kept(codes.functions, input.function))}
            </select>
          </label>
          <label className="field">
            <span>{t.fieldPlanner.team.field}</span>
            <select value={input.field} disabled={!input.function} onChange={(e) => void save({ field: e.target.value })}>
              <option value="">{t.fieldPlanner.team.noCode}</option>
              {codeOptions(kept(codes.fields, input.field))}
            </select>
          </label>
        </div>
      )}
      {work && (
        <div className="field">
          <span>{t.fieldPlanner.team.plants}</span>
          <PlantPicker offered={codes.trades} value={input.trades} onChange={(trades) => void save({ trades })} />
        </div>
      )}
      <label className="field">
        <span>{p.note}</span>
        <input maxLength={500} value={note} onChange={(e) => setNote(e.target.value)} onBlur={() => { if (note !== input.note) void save({ note }); }} />
      </label>
      {work && input.projectId && (
        <div className="form-grid planner-drawer-grid">
          <label className="field">
            <span>{p.wbsAccount}</span>
            <select value={wbs?.account ?? ''} onChange={(e) => void setWbs(e.target.value, wbs?.plantSuffix ?? '')}>
              <option value="">{p.noWbs}</option>
              {codeOptions(kept(codes.wbsAccounts, wbs?.account ?? ''))}
            </select>
          </label>
          <label className="field">
            <span>{p.wbsSuffix}</span>
            <select value={wbs?.plantSuffix ?? ''} disabled={!wbs} onChange={(e) => void setWbs(wbs?.account ?? '', e.target.value)}>
              <option value="">{p.noWbs}</option>
              {codeOptions(kept(codes.plantSuffixes, wbs?.plantSuffix ?? ''))}
            </select>
          </label>
          {wbs && <p className="hint planner-drawer-wide">{p.wbs}: <strong>{wbs.code}</strong></p>}
        </div>
      )}
      <AssignmentExtras departmentId={schedule.departmentId} assignment={assignment} lead onChanged={onChanged} />
      <div className="row"><button type="button" className="btn btn-ghost btn-danger" onClick={() => void remove()}>{p.remove}</button></div>
    </Drawer>
  );
}
