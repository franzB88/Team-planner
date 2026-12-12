/**
 * The plan of one department with everything around the timeline (docs/field-planner.md,
 * "Planning by dragging"): the tools, the list of choices after dragging across an empty spot,
 * and the panel of a position. The schedule page shows the whole team with it, the page of a
 * project only that project, the page of a team member only that person.
 */
import { useCallback, useEffect, useMemo, useState, type FormEvent } from 'react';
import {
  ApiError, FIELD_PLANNER_PROJECTS_PATH, FIELD_PLANNER_TEAM_PATH, fieldPlanner, projectCodeParts, type AssignmentInput, type PersonalView, type PlannedAssignment, type PlannerCodes,
  type PlannerProject, type PlannerProjectList, type Schedule, type ScheduleView,
} from '../../lib/api';
import { navigate } from '../../lib/router';
import { errorText, useT } from '../../i18n';
import { addDays, mondayOf, today } from './schedule';
import { AssignmentDrawer, inputOf } from './AssignmentDrawer';
import { OPEN_POSITION_KEY, OPEN_PROJECT_KEY } from './personalView';
import { MilestoneProposals, UpdatesBanner } from './Notices';
import { DAY_WIDTH, Timeline, clampDayWidth, useDay, type BoardView, type CreateRequest, type FreshLine, type Target } from './Timeline';

const code = (e: unknown) => (e instanceof ApiError ? e.code : 'unknown');

/** What the board shows: the whole plan of the department, one project of it, or one person. */
export type Scope = { kind: 'all' } | { kind: 'project'; projectId: string } | { kind: 'person'; personId: string };

type Choice = { kind: 'Work'; target: Target } | { kind: 'Vacation' | 'Training' | 'Office' };

/** The choices after days were dragged on the line of a person: a project, a new project, a cost center, vacation or training. */
function CreateChoices({ request, schedule, projects, canEnter, onPick, onNewProject, onClose }: {
  request: CreateRequest;
  schedule: Schedule;
  projects: PlannerProject[];
  canEnter: boolean;
  onPick: (choice: Choice) => void;
  onNewProject: (input: { code: string; name: string; customer: string }) => Promise<void>;
  onClose: () => void;
}) {
  const t = useT();
  const p = t.fieldPlanner.plan;
  const day = useDay();
  const [fresh, setFresh] = useState<null | { company: string; number: string; name: string; customer: string }>(null);
  const [busy, setBusy] = useState(false);
  useEffect(() => {
    const key = (e: KeyboardEvent) => { if (e.key === 'Escape') onClose(); };
    window.addEventListener('keydown', key);
    return () => window.removeEventListener('keydown', key);
  }, [onClose]);
  const left = Math.max(8, Math.min(request.x, window.innerWidth - 300));
  const top = Math.max(8, Math.min(request.y, window.innerHeight - 380));
  const open = projects.filter((x) => x.status !== 'Closed');

  async function submit(e: FormEvent) {
    e.preventDefault();
    if (!fresh) return;
    setBusy(true);
    await onNewProject({ code: fresh.company + fresh.number, name: fresh.name, customer: fresh.customer });
    setBusy(false);
  }

  return (
    <>
      <div className="planner-pop-shade" onClick={onClose} />
      <div className="planner-pop" style={{ left, top }} role="dialog" aria-label={p.planHere}>
        <p className="planner-pop-title">{p.planHere} · {day(request.firstDay, { day: '2-digit', month: '2-digit' })} – {day(request.lastDay, { day: '2-digit', month: '2-digit' })}</p>
        {fresh ? (
          <form className="stack" onSubmit={(e) => void submit(e)}>
            <div className="planner-number">
              <input maxLength={3} value={fresh.company} aria-label={t.fieldPlanner.projects.company}
                onChange={(e) => setFresh({ ...fresh, company: e.target.value.replace(/[^A-Za-z]/g, '').toUpperCase() })} />
              <input required autoFocus maxLength={17} value={fresh.number} placeholder="01-2966117" aria-label={t.projects.code} onChange={(e) => setFresh({ ...fresh, number: e.target.value.toUpperCase() })} />
            </div>
            <input required maxLength={200} value={fresh.name} placeholder={t.projects.name} aria-label={t.projects.name} onChange={(e) => setFresh({ ...fresh, name: e.target.value })} />
            <input maxLength={200} value={fresh.customer} placeholder={t.projects.customer} aria-label={t.projects.customer} onChange={(e) => setFresh({ ...fresh, customer: e.target.value })} />
            <div className="row">
              <button type="submit" className="btn btn-primary" disabled={busy}>{p.createAndPlan}</button>
              <button type="button" className="btn btn-ghost" onClick={() => setFresh(null)}>{t.fieldPlanner.team.back}</button>
            </div>
          </form>
        ) : (
          <ul className="plain-list planner-pop-list">
            {open.map((x) => (
              <li key={x.id}><button type="button" onClick={() => onPick({ kind: 'Work', target: { projectId: x.id } })}><strong>{x.shortCode}</strong> {x.name}</button></li>
            ))}
            {canEnter && <li><button type="button" className="planner-pop-new" onClick={() => setFresh({ ...projectCodeParts(''), name: '', customer: '' })}>{p.newProject}</button></li>}
            {schedule.costCenters.length > 0 && <li className="planner-pop-sep" />}
            {schedule.costCenters.map((c) => (
              <li key={c.id}><button type="button" onClick={() => onPick({ kind: 'Work', target: { costCenterId: c.id } })}><strong>{c.shortCode || c.number}</strong> {c.name}</button></li>
            ))}
            {request.personId && (
              <>
                <li className="planner-pop-sep" />
                <li><button type="button" onClick={() => onPick({ kind: 'Vacation' })}>{p.kinds.Vacation}</button></li>
                <li><button type="button" onClick={() => onPick({ kind: 'Training' })}>{p.kinds.Training}</button></li>
                <li><button type="button" onClick={() => onPick({ kind: 'Office' })}>{p.kinds.Office}</button></li>
              </>
            )}
          </ul>
        )}
      </div>
    </>
  );
}

/** The plan reaches a quarter back and about two years ahead (the server gives 800 days at most). */
const WEEKS_BACK = 13;
const WEEKS_AHEAD = 100;
const DAY_WIDTH_KEY = 'ppm.fieldplanner.dayWidth';
function storedDayWidth(): number {
  try {
    const kept = Number(localStorage.getItem(DAY_WIDTH_KEY));
    return kept > 0 ? clampDayWidth(kept) : DAY_WIDTH.start;
  } catch {
    return DAY_WIDTH.start;
  }
}

export function PlanBoard({ departmentId, scope, personal, remember, onPlanChanged }: {
  departmentId: string;
  scope: Scope;
  /** How the person left the schedule the last time. */
  personal: PersonalView;
  remember: (change: Partial<PersonalView>) => void;
  /** Something of the plan was changed here; lists next to the board load again. */
  onPlanChanged?: () => void;
}) {
  const t = useT();
  const p = t.fieldPlanner.plan;
  const day = useDay();
  // The plan zooms without steps (Franz, 2026-12-03); the width of a day is kept on this device.
  const [dayWidth, setDayWidthState] = useState(storedDayWidth);
  const setDayWidth = (px: number) => {
    setDayWidthState(px);
    try { localStorage.setItem(DAY_WIDTH_KEY, String(Math.round(px * 100) / 100)); } catch { /* not kept, then */ }
  };
  // The plan opens with this week at the left edge, the red line of today in it (Franz, 2026-12-03);
  // scrolling sideways goes back a quarter and ahead about two years. No arrows, no "Today".
  const [thisWeek] = useState(() => mondayOf(today()));
  const start = addDays(thisWeek, -WEEKS_BACK * 7);
  const weeks = WEEKS_BACK + WEEKS_AHEAD;
  const [filter, setFilterState] = useState(() => {
    if (scope.kind !== 'all') return '';
    try {
      const id = sessionStorage.getItem(OPEN_PROJECT_KEY);
      sessionStorage.removeItem(OPEN_PROJECT_KEY);
      if (id) return id;
    } catch { /* no project asked for, then */ }
    return personal.filter ?? '';
  });
  const setFilter = (id: string) => { setFilterState(id); remember({ filter: id || null }); };
  const [schedule, setSchedule] = useState<Schedule | null>(null);
  const [codes, setCodes] = useState<PlannerCodes | null>(null);
  const [register, setRegister] = useState<PlannerProjectList | null>(null);
  // Coming from the dashboard the schedule opens the position the person clicked there, once.
  const [openId, setOpenId] = useState<string | null>(() => {
    try {
      const id = sessionStorage.getItem(OPEN_POSITION_KEY);
      sessionStorage.removeItem(OPEN_POSITION_KEY);
      return id;
    } catch { return null; }
  });
  const [choice, setChoice] = useState<CreateRequest | null>(null);
  const [fresh, setFresh] = useState<FreshLine[]>([]);
  const [added, setAdded] = useState<string[]>([]);
  const [error, setError] = useState<string | null>(null);

  const load = useCallback(() => {
    fieldPlanner.schedule(departmentId, start, addDays(start, weeks * 7 - 1)).then((s) => { setSchedule(s); setError(null); }, (e) => setError(code(e)));
  }, [departmentId, start, weeks]);
  useEffect(load, [load]);
  const changed = () => { load(); onPlanChanged?.(); };
  const canEdit = schedule?.canEdit ?? false;
  // A team member chooses between the own line, the team and the own projects; whoever plans or only reads, between people and projects.
  const member = !canEdit && (schedule?.people.some((x) => x.self) ?? false);
  const views: ScheduleView[] = !schedule || scope.kind !== 'all' ? [] : member ? (schedule.whole ? ['me', 'team', 'myProjects'] : ['me', 'myProjects']) : ['team', 'byProject'];
  const view: BoardView = scope.kind === 'project' ? 'project' : scope.kind === 'person' ? 'person'
    : personal.view && views.includes(personal.view) ? personal.view : views.includes('team') ? 'team' : 'me';
  // A filter kept from last time that names nothing of this plan is no filter.
  const known = !!schedule && (schedule.projects.some((x) => x.id === filter) || schedule.costCenters.some((c) => c.id === filter));
  const activeFilter = known ? filter : '';
  const loadRegister = useCallback(() => { fieldPlanner.projects().then(setRegister, () => undefined); }, []);
  useEffect(() => {
    if (!canEdit) return;
    fieldPlanner.codes().then(setCodes, () => undefined);
    loadRegister();
  }, [canEdit, loadRegister]);
  const projects = register?.items ?? [];
  const shownProjects = useMemo(() => {
    const ids = scope.kind === 'project' ? [scope.projectId, ...added] : added;
    return projects.filter((x) => ids.includes(x.id)).map((x) => ({ id: x.id, label: `${x.shortCode} · ${x.name}` }));
  }, [projects, added, scope]);

  // A bar that was dragged can be put back for a few seconds: a slip of the hand is no extra work (UX review 2026-12-07).
  const [undo, setUndo] = useState<{ a: PlannedAssignment; back: { firstDay: string; lastDay: string } } | null>(null);
  useEffect(() => {
    if (!undo) return undefined;
    const timer = window.setTimeout(() => setUndo(null), 7000);
    return () => window.clearTimeout(timer);
  }, [undo]);

  async function drop(a: PlannedAssignment, days: { firstDay: string; lastDay: string }, undoing = false) {
    let done = true;
    // Shown at once, then confirmed or taken back by what the server says.
    setSchedule((s) => s && { ...s, assignments: s.assignments.map((x) => (x.id === a.id ? { ...x, ...days } : x)) });
    try {
      if (schedule?.canEdit) await fieldPlanner.changeAssignment(departmentId, a.id, inputOf(a, days));
      else await fieldPlanner.moveOwn(departmentId, a.id, days.firstDay, days.lastDay);
    } catch (e) {
      done = false;
      setError(code(e));
    }
    setUndo(done && !undoing ? { a: { ...a, ...days }, back: { firstDay: a.firstDay, lastDay: a.lastDay } } : null);
    changed();
  }

  /** Plans the days that were dragged: at once, with what the line and the choice say. Everything else is changed in the panel afterwards. */
  async function create(request: CreateRequest, what: Choice) {
    if (!schedule) return;
    setChoice(null);
    const who = schedule.people.find((x) => x.personId === request.personId);
    const work = what.kind === 'Work';
    const body: AssignmentInput = {
      personId: request.personId, kind: what.kind, projectId: work ? what.target.projectId ?? null : null, wbsElementId: work ? request.wbsElementId ?? null : null, costCenterId: work ? what.target.costCenterId ?? null : null,
      // The function of the line, else the one of the person; the plants are chosen for each position (nothing pre-selected).
      function: work ? request.function ?? who?.function ?? '' : '', field: work ? (request.function !== undefined ? request.field ?? '' : who?.field ?? '') : '', trades: [],
      firstDay: request.firstDay, lastDay: request.lastDay, daysPerWeek: schedule.settings.workingDaysPerWeek, note: '',
    };
    try {
      await fieldPlanner.addAssignment(departmentId, body);
      if (request.freshId) setFresh((list) => list.filter((f) => f.id !== request.freshId));
      setError(null);
    } catch (e) {
      setError(code(e));
    }
    changed();
  }

  /** A team member drags across days of the own line: days in the office, entered at once (Franz, 2026-12-03). */
  async function office(request: CreateRequest) {
    try {
      await fieldPlanner.addOffice(departmentId, request.firstDay, request.lastDay);
      setError(null);
    } catch (e) {
      setError(code(e));
    }
    changed();
  }

  async function newProject(request: CreateRequest, input: { code: string; name: string; customer: string }) {
    try {
      const project = await fieldPlanner.enterProject({ ...input, site: '', customerInitials: '', milestones: [] });
      loadRegister();
      await create(request, { kind: 'Work', target: { projectId: project.id } });
    } catch (e) {
      setChoice(null);
      setError(code(e));
    }
  }

  const opened = openId ? schedule?.assignments.find((a) => a.id === openId) ?? null : null;
  if (!schedule) return error ? <p className="alert alert-bad" role="alert">{errorText(t, error)}</p> : <p className="muted">{t.common.loading}</p>;
  const addable = projects.filter((x) => x.status !== 'Closed' && !schedule.projects.some((s) => s.id === x.id) && !added.includes(x.id));
  return (
    <>
      {error && <p className="alert alert-bad" role="alert">{errorText(t, error)}</p>}
      {scope.kind === 'all' && member && <UpdatesBanner />}
      {scope.kind === 'all' && canEdit && <MilestoneProposals key={departmentId} departmentId={departmentId} onMoved={load} />}
      <div className="row plan-tools">
        <input type="range" className="plan-zoom" aria-label={p.zoom} title={p.zoomHint} min={0} max={1} step="any"
          value={Math.log(dayWidth / DAY_WIDTH.min) / Math.log(DAY_WIDTH.max / DAY_WIDTH.min)}
          onChange={(e) => setDayWidth(clampDayWidth(DAY_WIDTH.min * (DAY_WIDTH.max / DAY_WIDTH.min) ** Number(e.target.value)))} />
        {views.length > 1 && (
          <div className="tabs tabs-small" role="group" aria-label={p.view}>
            {views.map((v) => (
              <button key={v} type="button" className={`tab${v === view ? ' is-active' : ''}`} onClick={() => remember({ view: v })}>{p.views[v]}</button>
            ))}
          </div>
        )}
        {scope.kind === 'all' && (
          <select className="planner-input grow" value={activeFilter} aria-label={p.filter} onChange={(e) => setFilter(e.target.value)}>
            <option value="">{p.allProjects}</option>
            {schedule.projects.map((x) => <option key={x.id} value={x.id}>{x.shortCode} · {x.name}</option>)}
            {schedule.costCenters.filter((c) => schedule.assignments.some((a) => a.costCenterId === c.id)).map((c) => <option key={c.id} value={c.id}>{c.number} · {c.name}</option>)}
          </select>
        )}
        {scope.kind === 'all' && canEdit && <a className="btn btn-ghost" href={fieldPlanner.scheduleWorkbook(departmentId, thisWeek)} download>{p.excel}</a>}
      </div>
      {schedule.people.length === 0 && <p className="card muted">{canEdit ? p.noTeam : p.nothing}</p>}
      <Timeline schedule={schedule} start={start} weeks={weeks} dayWidth={dayWidth} onZoom={setDayWidth} openAt={WEEKS_BACK * 7} filter={activeFilter} view={view} order={personal.lines?.[departmentId] ?? []}
        scopeId={scope.kind === 'project' ? scope.projectId : scope.kind === 'person' ? scope.personId : undefined}
        shownProjects={shownProjects} fresh={fresh} codes={canEdit ? codes : null}
        onFresh={(line, remove) => setFresh((list) => (remove ? list.filter((f) => f.id !== line.id) : list.map((f) => (f.id === line.id ? line : f))))}
        onAddLine={(target) => setFresh((list) => [...list, { id: `${Date.now()}-${list.length}`, target, code: '', personId: null }])}
        onOrder={canEdit && view === 'team' ? (ids) => remember({ lines: { ...(personal.lines ?? {}), [departmentId]: ids } }) : null}
        onOpen={(a) => setOpenId(a.id)}
        onCreate={(request) => { if (!schedule.canEdit) void office(request); else if (request.target) void create(request, { kind: 'Work', target: request.target }); else setChoice(request); }}
        onDrop={(a, days) => void drop(a, days)}
        onOpenProject={register && scope.kind !== 'project' ? (id) => navigate(`${FIELD_PLANNER_PROJECTS_PATH}/${id}`) : undefined}
        onOpenPerson={canEdit && scope.kind !== 'person' ? (person) => navigate(`${FIELD_PLANNER_TEAM_PATH}/${person.memberId}`) : undefined} />
      {view === 'byProject' && canEdit && addable.length > 0 && (
        <div className="row">
          <select className="planner-input" value="" aria-label={p.addProject}
            onChange={(e) => { const id = e.target.value; if (id) { setAdded((list) => [...list, id]); setFresh((list) => [...list, { id: `${Date.now()}`, target: { projectId: id }, code: '', personId: null }]); } }}>
            <option value="">{p.addProject}</option>
            {addable.map((x) => <option key={x.id} value={x.id}>{x.shortCode} · {x.name}</option>)}
          </select>
        </div>
      )}
      {/* Legend and tips are folded away: they are read once, the plan every day. */}
      <details className="plan-help">
        <summary>{p.legendAndTips}</summary>
        <p className="hint plan-legend">
          <span className="plan-key plan-work" /> {p.kinds.Work}
          <span className="plan-key plan-work plan-open" /> {p.openPositions}
          <span className="plan-key plan-vacation" /> {p.kinds.Vacation}
          <span className="plan-key plan-training" /> {p.kinds.Training}
          <span className="plan-key plan-office" /> {p.kinds.Office}
          <span className="plan-key plan-work plan-foreign" /> {p.otherDepartment}
          <span className="plan-key plan-work plan-over" /> {p.overbooked}
          <span className="plan-key plan-work plan-changed" /> {p.movedByMember}
          <span className="plan-flag plan-flag-key">!</span> {p.travelMissing}
        </p>
        <p className="hint">{p.zoomHint}</p>
        {canEdit ? <p className="hint">{p.dragHint}{view === 'team' ? ` ${p.orderHint}` : ''}</p> : schedule.assignments.some((a) => a.mine) && <p className="hint">{p.ownHint}</p>}
      </details>
      {undo && (
        <div className="plan-undo" role="status">
          <span>{p.movedTo(day(undo.a.firstDay), day(undo.a.lastDay))}</span>
          <button type="button" className="btn btn-small" onClick={() => void drop(undo.a, undo.back, true)}>{p.undoMove}</button>
        </div>
      )}
      {choice && (
        <CreateChoices request={choice} schedule={schedule} projects={projects} canEnter={register?.canEnter ?? false}
          onPick={(what) => void create(choice, what)} onNewProject={(input) => newProject(choice, input)} onClose={() => setChoice(null)} />
      )}
      {opened && (
        <AssignmentDrawer key={opened.id} schedule={schedule} codes={canEdit ? codes : null} projects={projects} assignment={opened}
          onProjectSchedule={scope.kind === 'project' ? undefined : (id) => {
            if (register) navigate(`${FIELD_PLANNER_PROJECTS_PATH}/${id}`);
            else { setFilter(id); setOpenId(null); }
          }}
          onChanged={changed} onClose={() => setOpenId(null)} />
      )}
    </>
  );
}
