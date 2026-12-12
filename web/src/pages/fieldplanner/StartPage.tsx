/**
 * Field Planner, start page (docs/field-planner.md, "Everybody arranges the own start page"):
 * tiles the person puts in order by drag and drop and hides when they do not need them; on a
 * phone they stand one below the other in that order. Which tiles a person has follows from the
 * server's answer (`PlannerAccess`); the arrangement never changes what somebody may see.
 */
import { useCallback, useEffect, useMemo, useRef, useState, type ReactNode } from 'react';
import {
  FIELD_PLANNER_PROJECTS_PATH, FIELD_PLANNER_SCHEDULE_PATH, FIELD_PLANNER_SETUP_PATH, FIELD_PLANNER_TASKS_PATH, FIELD_PLANNER_TRAININGS_PATH, fieldPlanner, trainings, trainingIsTask,
  type MyPlannerTasks, type PlannedAssignment, type PlannerAccess, type PlannerCodes, type PlannerDepartmentRef, type PlannerProject, type PlannerTask, type Schedule,
} from '../../lib/api';
import { navigate } from '../../lib/router';
import { useT } from '../../i18n';
import { CalendarCard } from './AssignmentExtras';
import { MilestoneProposals, UpdateList, useUpdates } from './Notices';
import { OPEN_POSITION_KEY, OPEN_PROJECT_KEY, moved, orderedTiles, usePersonalView, type Tile } from './personalView';
import { addDays, mondayOf, today } from './schedule';
import { dayNumbers, dayPeople, endingSoon, movements, nextMilestones, toClear } from './dashboard';
import { colleagues, myMilestones, myPositions, myYear, nextAssignment, placeOf, projectOf, trips } from './myDashboard';
import { AssignmentDrawer, ProjectLinks } from './AssignmentDrawer';
import { Timeline, useDay } from './Timeline';
import { TrainingTaskList, useMyTrainings } from './TrainingsPage';

/** How far ahead the tiles look. */
const WEEKS = 26;
/** The schedule on the start page of a lead: this week and the three after it (Franz, 2026-12-03). */
const PLAN_WEEKS = 4;
const SHOWN = 5;
const DAY_MONTH: Intl.DateTimeFormatOptions = { day: '2-digit', month: '2-digit' };

function openInSchedule(id: string) {
  try { sessionStorage.setItem(OPEN_POSITION_KEY, id); } catch { /* the schedule simply opens without it */ }
  navigate(FIELD_PLANNER_SCHEDULE_PATH);
}

/**
 * The schedule of a department, only to read: the four weeks fill the width of the tile. For the
 * lead every line; for a team member (`own`) only the own one.
 */
function SmallPlan({ schedule, order, own = false, register, onChanged }: { schedule: Schedule; order: string[]; own?: boolean; register: boolean; onChanged: () => void }) {
  const box = useRef<HTMLDivElement>(null);
  // A click on a bar opens the job right here, not the schedule first (Franz, 2026-12-07).
  const [openId, setOpenId] = useState<string | null>(null);
  const [codes, setCodes] = useState<PlannerCodes | null>(null);
  const [projects, setProjects] = useState<PlannerProject[]>([]);
  useEffect(() => {
    if (!openId) return;
    if (schedule.canEdit && !codes) fieldPlanner.codes().then(setCodes, () => undefined);
    if (register && projects.length === 0) fieldPlanner.projects().then((r) => setProjects(r.items), () => undefined);
  }, [openId]); // eslint-disable-line react-hooks/exhaustive-deps
  const opened = openId ? schedule.assignments.find((a) => a.id === openId) ?? null : null;
  const [px, setPx] = useState(26);
  useEffect(() => {
    const el = box.current;
    if (!el) return undefined;
    const fit = () => {
      const names = el.clientWidth < 660 ? 120 : 230;
      setPx(Math.max(own ? 8 : 26, Math.floor((el.clientWidth - names - 2) / (PLAN_WEEKS * 7))));
    };
    fit();
    const watch = new ResizeObserver(fit);
    watch.observe(el);
    return () => watch.disconnect();
  }, [own]);
  const from = mondayOf(today());
  const to = addDays(from, PLAN_WEEKS * 7 - 1);
  // Nothing is dragged here; a click on a bar opens the job.
  const people = own ? schedule.people.filter((x) => x.self) : schedule.people;
  // The own line needs no headings for own staff and externals.
  const plan = { ...schedule, canEdit: false, whole: own ? false : schedule.whole, people, assignments: schedule.assignments.filter((a) => a.lastDay >= from && a.firstDay <= to && (!own || a.mine)).map((a) => ({ ...a, mine: false })) };
  return (
    <div ref={box}>
      <Timeline schedule={plan} start={from} weeks={PLAN_WEEKS} dayWidth={px} compact filter="" view="team" order={order} onOrder={null}
        shownProjects={[]} fresh={[]} codes={null} onFresh={() => undefined} onAddLine={() => undefined} onCreate={() => undefined} onDrop={() => undefined}
        onOpen={(a) => setOpenId(a.id)} />
      {opened && (!schedule.canEdit || codes) && (
        <AssignmentDrawer key={opened.id} schedule={schedule} codes={schedule.canEdit ? codes : null} projects={projects} assignment={opened}
          onProjectSchedule={(id) => {
            if (register) { navigate(`${FIELD_PLANNER_PROJECTS_PATH}/${id}`); return; }
            try { sessionStorage.setItem(OPEN_PROJECT_KEY, id); } catch { /* the schedule simply opens without the filter */ }
            navigate(FIELD_PLANNER_SCHEDULE_PATH);
          }}
          onChanged={onChanged} onClose={() => setOpenId(null)} />
      )}
    </div>
  );
}

export function FieldPlannerStart({ access }: { access: PlannerAccess }) {
  const t = useT();
  const h = t.fieldPlanner.home;
  const p = t.fieldPlanner.plan;
  const day = useDay();
  const { view, patch, reset } = usePersonalView();
  const { updates, read } = useUpdates();
  const [arranging, setArranging] = useState(false);
  // A tile is dragged with the pointer, mouse or finger, anywhere on it and in every direction (Franz, 2026-12-03).
  const [dragging, setDragging] = useState<{ key: Tile; x: number; y: number; dx: number; dy: number; over: Tile | null } | null>(null);
  const [schedules, setSchedules] = useState<Schedule[]>([]);
  const [tasks, setTasks] = useState<MyPlannerTasks | null>(null);
  const [urgent, setUrgent] = useState<PlannerTask[]>([]);
  // Trainings of the led teams that have expired or have no date yet: a line under "To clear up" (UX review 2026-12-07).
  const [trainingGaps, setTrainingGaps] = useState(0);
  // The tile whose names are unfolded below the numbers.
  const [unfolded, setUnfolded] = useState<'onSite' | 'absent' | null>(null);
  // Mandatory trainings: from two months before the expiry (and while the validity is missing) they are tasks (Franz, 2026-12-07).
  const { list: myTrainings } = useMyTrainings();
  const trainingTasks = (myTrainings ?? []).filter(trainingIsTask);

  const lead = access.leadOf.length > 0;
  const member = access.memberOf.length > 0;
  const departments = useMemo<PlannerDepartmentRef[]>(
    () => [...access.leadOf, ...access.memberOf.filter((m) => !access.leadOf.some((l) => l.id === m.id))], [access]);

  const load = useCallback(() => {
    const monday = mondayOf(today());
    const ahead = addDays(monday, WEEKS * 7 - 1);
    // A team member also reads the own year out of the plan: from the first of January to the end of December.
    const year = today().slice(0, 4);
    const from = lead ? monday : `${year}-01-01`;
    const to = lead || ahead > `${year}-12-31` ? ahead : `${year}-12-31`;
    Promise.all(departments.map((d) => fieldPlanner.schedule(d.id, from, to).catch(() => null)))
      .then((list) => setSchedules(list.filter((s): s is Schedule => s !== null)));
    if (member) fieldPlanner.myTasks().then(setTasks, () => setTasks({ tasks: [], openItems: [] }));
    Promise.all(access.leadOf.map((d) => fieldPlanner.tasks(d.id).catch(() => [] as PlannerTask[]))).then((lists) => setUrgent(lists.flat()));
    Promise.all(access.leadOf.map((d) => trainings.team(d.id).catch(() => null)))
      .then((teams) => setTrainingGaps(teams.reduce((n, team) => n + (team?.people ?? []).reduce((m, person) => m + person.trainings.filter((tr) => tr.state === 'Expired' || tr.state === 'Missing').length, 0), 0)));
  }, [departments, member, lead, access.leadOf]);
  useEffect(load, [load]);

  const bars = (keep: (a: PlannedAssignment) => boolean) => schedules
    .flatMap((s) => s.assignments.filter((a) => a.own && keep(a)).map((a) => ({ a, schedule: s })))
    .sort((x, y) => x.a.firstDay.localeCompare(y.a.firstDay));
  const what = (a: PlannedAssignment) => (a.kind === 'Work' ? a.label || a.code || p.kinds.Work : p.kinds[a.kind]);
  const row = (a: PlannedAssignment, schedule: Schedule, withPerson: boolean) => (
    <li key={a.id}>
      <span>
        <strong>{withPerson ? `${schedule.people.find((x) => x.personId === a.personId)?.name ?? ''} · ` : ''}{what(a)}</strong>
        {a.code && a.kind === 'Work' && a.label ? <span className="muted"> {a.code}</span> : null}
      </span>
      <span className="muted">{day(a.firstDay)} – {day(a.lastDay)}</span>
    </li>
  );
  const more = (count: number) => (count > SHOWN ? <p className="muted">{h.more(count - SHOWN)}</p> : null);
  const open = (label: string, to: string) => <div className="row"><button type="button" className="btn" onClick={() => navigate(to)}>{label}</button></div>;

  // What a lead reads out of the plan of the own departments.
  const led = schedules.filter((s) => s.canEdit);
  const now = today();
  // Somebody who is planned and plans nobody.
  const own = member && !lead;
  if (view === null) return null;
  const available: Tile[] = [
    // The dashboard of a lead (Franz, 2026-12-03): the numbers of today, the plan, and what the plan says about the next weeks.
    ...(lead ? ['numbers' as const, 'plan' as const] : []),
    // The dashboard of a team member (Franz, 2026-12-03): the own numbers, the next assignment, the own four weeks.
    ...(own ? ['myNumbers' as const, 'next' as const, 'weeks' as const] : []),
    ...(member ? ['updates' as const] : []),
    ...(lead && member ? ['schedule' as const] : []),
    // A lead sees the most urgent tasks of the department, the own ones among them.
    ...(lead ? ['urgent' as const, 'moves' as const, 'milestones' as const, 'ending' as const, 'clear' as const] : []),
    ...(own ? ['tasks' as const, 'trips' as const, 'together' as const] : []),
    ...(lead && member ? ['travel' as const] : []),
    ...(member ? ['calendar' as const] : []),
    ...(own ? ['myMilestones' as const, 'year' as const] : []),
    ...((myTrainings?.length ?? 0) > 0 ? ['trainings' as const] : []),
  ];
  const mine = own ? myPositions(schedules) : [];
  const next = nextAssignment(mine, now);
  const openTasks = (tasks?.tasks ?? []).filter((x) => !x.done);
  const order = orderedTiles(available, view);
  const hidden = (view.hidden ?? []).filter((k): k is Tile => available.includes(k as Tile));
  const visible = order.filter((k) => !hidden.includes(k));
  const place = (from: Tile, to: Tile) => patch({ tiles: moved(order, from, to) });
  // Every tile is as wide as the person wants (Franz, 2026-12-03): one column, two, or the whole width. The plan starts full.
  const widthOf = (key: Tile) => view.widths?.[key] ?? (key === 'plan' || key === 'numbers' || key === 'myNumbers' || key === 'next' ? 3 : key === 'weeks' ? 2 : 1);
  const wider = (key: Tile) => patch({ widths: { ...(view.widths ?? {}), [key]: (widthOf(key) % 3) + 1 } });
  const step = (key: Tile, by: number) => { const to = visible[visible.indexOf(key) + by]; if (to) place(key, to); };

  const content: Record<Tile, () => ReactNode> = {
    updates: () => (!updates || updates.items.length === 0 ? <p className="muted">{h.noUpdates}</p> : (
      <>
        <UpdateList items={updates.items} limit={SHOWN} />
        {updates.unread > 0 && <div className="row"><button type="button" className="btn" onClick={read}>{h.markRead}</button></div>}
      </>
    )),
    plan: () => {
      return (
        <>
          {led.map((s) => (
            <div key={s.departmentId} className="stack">
              {led.length > 1 && <strong>{s.departmentName}</strong>}
              {s.people.length === 0 ? <p className="muted">{p.noTeam}</p> : <SmallPlan schedule={s} order={view?.lines?.[s.departmentId] ?? []} register={access.projects} onChanged={load} />}
            </div>
          ))}
          {open(h.openSchedule, FIELD_PLANNER_SCHEDULE_PATH)}
        </>
      );
    },
    urgent: () => {
      // The earliest due day first, what is late at the top; a task without a day comes last.
      const list = urgent.filter((x) => !x.done).sort((a, b) => (a.dueDay ?? '9').localeCompare(b.dueDay ?? '9') || a.title.localeCompare(b.title));
      return (
        <>
          {list.length === 0 ? <p className="muted">{h.noTasks}</p> : (
            <ul className="planner-updates">
              {list.slice(0, SHOWN).map((x) => (
                <li key={x.id}>
                  <span><strong>{x.title}</strong><span className="muted"> {[x.person, x.project].filter(Boolean).join(' · ')}</span></span>
                  <span className={x.dueDay && x.dueDay < today() ? 'planner-late' : 'muted'}>{x.dueDay ? t.fieldPlanner.tasks.due(day(x.dueDay)) : ''}</span>
                </li>
              ))}
            </ul>
          )}
          {more(list.length)}
          {open(h.openTasks, FIELD_PLANNER_TASKS_PATH)}
        </>
      );
    },
    schedule: () => {
      const mine = bars((a) => a.mine && a.lastDay >= today());
      return (
        <>
          {mine.length === 0 ? <p className="muted">{h.noAssignments}</p> : <ul className="planner-updates">{mine.slice(0, SHOWN).map((x) => row(x.a, x.schedule, false))}</ul>}
          {more(mine.length)}
          {open(h.openSchedule, FIELD_PLANNER_SCHEDULE_PATH)}
        </>
      );
    },
    tasks: () => {
      const mine = (tasks?.tasks ?? []).filter((x) => !x.done).sort((a, b) => (a.dueDay ?? '9').localeCompare(b.dueDay ?? '9'));
      return (
        <>
          {/* The trainings stand in their own tile "My trainings", not here a second time (UX review 2026-12-07). */}
          {mine.length === 0 ? <p className="muted">{h.noTasks}</p> : (
            <ul className="planner-updates">
              {mine.slice(0, SHOWN).map((x) => (
                <li key={x.id}>
                  <span><strong>{x.title}</strong>{x.project ? <span className="muted"> {x.project}</span> : null}</span>
                  <span className={x.dueDay && x.dueDay < today() ? 'planner-late' : 'muted'}>{x.dueDay ? t.fieldPlanner.tasks.due(day(x.dueDay)) : ''}</span>
                </li>
              ))}
            </ul>
          )}
          {more(mine.length)}
          {(tasks?.openItems.length ?? 0) > 0 && <p className="muted">{h.openItems(tasks!.openItems.length)}</p>}
          {open(h.openTasks, FIELD_PLANNER_TASKS_PATH)}
        </>
      );
    },
    travel: () => {
      const missing = bars((a) => a.mine && a.travelMissing === true && a.lastDay >= today());
      return missing.length === 0 ? <p className="muted">{h.noTravel}</p> : (
        <>
          <ul className="planner-updates">{missing.slice(0, SHOWN).map((x) => row(x.a, x.schedule, false))}</ul>
          {more(missing.length)}
          <p className="hint">{h.travelHint}</p>
          {open(h.openSchedule, FIELD_PLANNER_SCHEDULE_PATH)}
        </>
      );
    },
    changed: () => {
      const list = bars((a) => a.changed);
      return list.length === 0 ? <p className="muted">{h.noChanged}</p> : (
        <>
          <ul className="planner-updates">{list.slice(0, SHOWN).map((x) => row(x.a, x.schedule, true))}</ul>
          {more(list.length)}
          {open(h.openSchedule, FIELD_PLANNER_SCHEDULE_PATH)}
        </>
      );
    },
    calendar: () => <CalendarCard bare />,
    trainings: () => (
      <>
        {trainingTasks.length === 0 ? <p className="muted">{t.fieldPlanner.trainings.allValid}</p> : <TrainingTaskList list={trainingTasks} />}
        {open(t.fieldPlanner.trainings.openPage, FIELD_PLANNER_TRAININGS_PATH)}
      </>
    ),
    myNumbers: () => {
      const late = openTasks.filter((x) => x.dueDay && x.dueDay < now);
      const missing = mine.filter((m) => m.a.travelMissing === true && m.a.lastDay >= now);
      const tile = (count: number | string, label: string, hint: string, go: () => void, bad = false) => (
        <button type="button" className={bad ? 'is-bad' : undefined} onClick={go}>
          <b>{count}</b><span>{label}</span><i>{hint} ›</i>
        </button>
      );
      const tasksPage = () => navigate(FIELD_PLANNER_TASKS_PATH);
      return (
        <div className="planner-stats planner-stats-four">
          {next
            ? tile(next.days, next.running ? h.daysLeft : h.daysUntil, next.running ? h.until(day(next.a.lastDay, DAY_MONTH)) : `${next.a.label} ${h.from(day(next.a.firstDay, DAY_MONTH))}`, () => openInSchedule(next.a.id))
            : tile('–', h.daysUntil, h.nothingPlanned, () => navigate(FIELD_PLANNER_SCHEDULE_PATH))}
          {tile(openTasks.length + trainingTasks.length, h.openTasksStat, h.openList, tasksPage)}
          {tile(late.length, t.fieldPlanner.tasks.statLate, late[0]?.title ?? h.nothingLate, tasksPage, late.length > 0)}
          {tile(missing.length, h.withoutTravel, missing.length > 0 ? h.enterIt : h.allEntered, () => (missing[0] ? openInSchedule(missing[0].a.id) : navigate(FIELD_PLANNER_SCHEDULE_PATH)))}
        </div>
      );
    },
    next: () => {
      if (!next) return <p className="muted">{h.noAssignments}</p>;
      const { a, schedule } = next;
      const project = projectOf(next);
      const wbs = schedule.wbsElements.find((w) => w.id === a.wbsElementId);
      const there = colleagues(schedules, a);
      const milestone = myMilestones([next], now)[0];
      const tasksThere = openTasks.filter((x) => x.projectId && x.projectId === a.projectId).length;
      return (
        <div className="planner-next">
          <div className="stack">
            <p className="planner-next-when">{next.running ? h.runsUntil(day(a.lastDay, DAY_MONTH)) : h.startsIn(h.inDays(next.days))}</p>
            <h3>{placeOf(next)}</h3>
            <p className="muted">{[`${day(a.firstDay)} – ${day(a.lastDay)}`, a.code].filter(Boolean).join(' · ')}</p>
            {project?.inUse && <ProjectLinks projectId={project.id} />}
            <div className="row">
              <button type="button" className="btn" onClick={() => navigate(FIELD_PLANNER_TASKS_PATH)}>{h.tasksThere(tasksThere)}</button>
              <button type="button" className={a.travelMissing ? 'btn btn-primary' : 'btn'} onClick={() => openInSchedule(a.id)}>{a.travelMissing ? h.enterTravel : h.openAssignment}</button>
            </div>
          </div>
          <dl className="planner-facts">
            {a.department && <><dt>{p.plannedBy}</dt><dd>{a.department}</dd></>}
            {wbs && <><dt>{p.wbs}</dt><dd>{wbs.code}</dd></>}
            <dt>{h.withYou}</dt><dd>{there.length === 0 ? h.nobodyElse : there.slice(0, 3).map((x) => x.name).join(', ') + (there.length > 3 ? `, +${there.length - 3}` : '')}</dd>
            {milestone && <><dt>{h.nextMilestone}</dt><dd><span className="planner-milestone">{milestone.name}</span> {day(milestone.date, DAY_MONTH)} · {h.inDays(milestone.days)}</dd></>}
            {a.travelMissing !== null && <><dt>{h.travel}</dt><dd><span className={`status ${a.travelMissing ? 'status-invited' : 'status-active'}`}>{a.travelMissing ? p.travelMissing : h.travelComplete}</span></dd></>}
          </dl>
        </div>
      );
    },
    weeks: () => {
      const s = schedules.find((x) => x.people.some((who) => who.self));
      return (
        <>
          {s ? <SmallPlan schedule={s} order={[]} own register={access.projects} onChanged={load} /> : <p className="muted">{h.noAssignments}</p>}
          {open(h.openSchedule, FIELD_PLANNER_SCHEDULE_PATH)}
        </>
      );
    },
    trips: () => {
      const list = trips(mine, now);
      return list.length === 0 ? <p className="muted">{h.noTrips}</p> : (
        <>
          <ul className="planner-updates">
            {list.slice(0, SHOWN).map((x) => (
              <li key={x.key}>
                <button type="button" className="planner-line" onClick={() => openInSchedule(x.id)}>
                  <strong>{day(x.day, { weekday: 'short', day: '2-digit', month: '2-digit' })}</strong> · {h.toPlace(x.place)}<br />
                  <span className="muted">{x.label} · {h.until(day(x.lastDay, DAY_MONTH))}</span>
                </button>
                {x.travelMissing !== null && <span className={`status ${x.travelMissing ? 'status-invited' : 'status-active'}`}>{x.travelMissing ? p.travelMissing : h.travelComplete}</span>}
              </li>
            ))}
          </ul>
          {more(list.length)}
          <p className="hint">{h.tripsHint}</p>
        </>
      );
    },
    together: () => {
      const list = next ? colleagues(schedules, next.a) : [];
      return !next || list.length === 0 ? <p className="muted">{h.nobodyElse}</p> : (
        <>
          <p className="muted">{next.a.label} · {h.from(day(next.a.firstDay, DAY_MONTH))}</p>
          <ul className="planner-updates">
            {list.slice(0, SHOWN).map((x) => (
              <li key={x.personId}>
                <span><strong>{x.name}</strong><br /><span className="muted">{[x.code, `${day(x.firstDay, DAY_MONTH)} – ${day(x.lastDay, DAY_MONTH)}`].filter(Boolean).join(' · ')}</span></span>
                {x.company && <span className="status status-deactivated">{x.company}</span>}
              </li>
            ))}
          </ul>
          {more(list.length)}
        </>
      );
    },
    myMilestones: () => {
      const list = myMilestones(mine, now);
      return list.length === 0 ? <p className="muted">{h.noMilestones}</p> : (
        <>
          <ul className="planner-updates">
            {list.slice(0, SHOWN).map((m) => (
              <li key={`${m.projectId}${m.name}`}>
                <span><span className="planner-milestone">{m.name}</span> {m.project}</span>
                <span className="muted">{day(m.date)} · {h.inDays(m.days)}</span>
              </li>
            ))}
          </ul>
          {more(list.length)}
        </>
      );
    },
    year: () => {
      const y = myYear(mine, Number(now.slice(0, 4)), now);
      return (
        <>
          <dl className="planner-facts">
            <dt>{h.yearOnSite}</dt><dd><strong>{y.onSite}</strong></dd>
            <dt>{h.yearVacation}</dt><dd><strong>{y.vacationTaken}</strong> / {y.vacationPlanned}</dd>
            <dt>{h.yearTraining}</dt><dd><strong>{y.training}</strong></dd>
            <dt>{h.yearOffice}</dt><dd><strong>{y.office}</strong></dd>
            <dt>{h.yearProjects}</dt><dd>{y.projects.join(', ') || '–'}</dd>
          </dl>
          <p className="hint">{h.yearHint(now.slice(0, 4))}</p>
        </>
      );
    },
    numbers: () => {
      const n = dayNumbers(led, now);
      const late = urgent.filter((x) => !x.done && x.dueDay && x.dueDay < now).length;
      const absent = [n.vacation > 0 ? h.vacation(n.vacation) : '', n.training > 0 ? h.training(n.training) : ''].filter(Boolean).join(', ');
      const who = dayPeople(led, now);
      const tile = (count: number, label: string, hint: string, onClick: () => void, bad = false, pressed?: boolean) => (
        <button type="button" className={`${bad && count > 0 ? 'is-bad' : ''}${pressed ? ' is-on' : ''}` || undefined} aria-expanded={pressed} onClick={onClick}>
          <b>{count}</b><span>{label}</span><i>{hint} ›</i>
        </button>
      );
      const unfold = (key: 'onSite' | 'absent') => () => setUnfolded(unfolded === key ? null : key);
      return (
        <>
          <div className="planner-stats planner-stats-four">
            {/* A tile leads to what it counts (UX review 2026-12-07): the names unfold below, the open positions open the first one. */}
            {tile(n.onSite, h.onSite, h.inProjects(n.projects), unfold('onSite'), false, unfolded === 'onSite')}
            {tile(n.vacation + n.training, h.absent, absent || h.nobody, unfold('absent'), false, unfolded === 'absent')}
            {tile(n.openPositions, p.openPositions, h.nobodyPlanned, () => (who.firstOpen ? openInSchedule(who.firstOpen) : navigate(FIELD_PLANNER_SCHEDULE_PATH)))}
            {tile(late, t.fieldPlanner.tasks.statLate, h.openTasks, () => navigate(FIELD_PLANNER_TASKS_PATH), true)}
          </div>
          {unfolded === 'onSite' && (who.onSite.length === 0 ? <p className="muted">{h.nobody}</p> : (
            <ul className="planner-updates planner-unfolded">{who.onSite.map((x) => <li key={x.name}><span><strong>{x.name}</strong></span><span className="muted">{x.where}</span></li>)}</ul>
          ))}
          {unfolded === 'absent' && (who.absent.length === 0 ? <p className="muted">{h.nobody}</p> : (
            <ul className="planner-updates planner-unfolded">{who.absent.map((x) => <li key={x.name}><span><strong>{x.name}</strong></span><span className="muted">{p.kinds[x.kind]}</span></li>)}</ul>
          ))}
        </>
      );
    },
    moves: () => {
      const list = movements(led, now);
      return list.length === 0 ? <p className="muted">{h.noMoves}</p> : (
        <>
          <ul className="planner-updates">
            {list.slice(0, SHOWN).map((m) => (
              <li key={`${m.day}${m.arrives}${m.project}`}>
                <span><strong>{day(m.day, { weekday: 'short', day: '2-digit', month: '2-digit' })}</strong> · {m.names.join(', ')}<br /><span className="muted">{m.arrives ? h.travelTo(m.project) : h.backFrom(m.project)}</span></span>
                <span className={`status ${m.travelMissing ? 'status-invited' : m.arrives ? 'status-active' : 'status-deactivated'}`}>{m.travelMissing ? p.travelMissing : m.arrives ? h.arrive(m.names.length) : h.back(m.names.length)}</span>
              </li>
            ))}
          </ul>
          {more(list.length)}
        </>
      );
    },
    milestones: () => {
      const list = nextMilestones(led, now);
      return list.length === 0 ? <p className="muted">{h.noMilestones}</p> : (
        <>
          <ul className="planner-updates">
            {list.slice(0, SHOWN).map((m) => (
              <li key={`${m.projectId}${m.name}`}>
                <span><span className="planner-milestone">{m.name}</span> {m.project}</span>
                <span className="muted">{day(m.date)} · {h.inDays(m.days)}</span>
              </li>
            ))}
          </ul>
          {more(list.length)}
        </>
      );
    },
    ending: () => {
      const list = endingSoon(led, now);
      return list.length === 0 ? <p className="muted">{h.noEnding}</p> : (
        <>
          <ul className="planner-updates">
            {list.slice(0, SHOWN).map((x) => (
              <li key={x.id}>
                <span><strong>{x.name}</strong><br /><span className="muted">{x.what}</span></span>
                <span className="muted">{h.ends(day(x.lastDay, DAY_MONTH))}</span>
              </li>
            ))}
          </ul>
          {more(list.length)}
        </>
      );
    },
    clear: () => {
      const c = toClear(led, now);
      const line = (label: string, count: number, text: string, kind: string) => (
        <li><span>{label}</span><span className={`status ${count > 0 ? kind : 'status-deactivated'}`}>{text}</span></li>
      );
      return (
        <>
          <ul className="planner-updates">
            {line(h.twice, c.twice, h.people(c.twice), 'status-error')}
            {line(p.travelMissing, c.travelMissing, h.positions(c.travelMissing), 'status-invited')}
            {line(p.movedByMember, c.moved, h.positions(c.moved), 'status-active')}
            {line(t.fieldPlanner.trainings.expiredOrMissing, trainingGaps, t.fieldPlanner.trainings.count(trainingGaps), 'status-error')}
          </ul>
          {open(h.openSchedule, FIELD_PLANNER_SCHEDULE_PATH)}
        </>
      );
    },
  };

  return (
    <div className="page page-wide stack">
      <div className="page-head">
        <h1>{t.fieldPlanner.title}</h1>
        {available.length > 1 && (
          <div className="row">
            {arranging && <button type="button" className="btn btn-ghost" onClick={reset}>{h.reset}</button>}
            <button type="button" className={arranging ? 'btn btn-primary' : 'btn'} onClick={() => setArranging(!arranging)}>{arranging ? h.done : h.arrange}</button>
          </div>
        )}
      </div>
      <p className="muted">
        {[lead ? `${t.fieldPlanner.leadOf}: ${access.leadOf.map((d) => d.name).join(', ')}` : '', member ? `${t.fieldPlanner.memberOf}: ${access.memberOf.map((d) => d.name).join(', ')}` : '']
          .filter(Boolean).join(' · ') || t.fieldPlanner.intro}
      </p>
      {arranging && <p className="hint">{h.arrangeHint}</p>}
      {access.leadOf.map((d) => <MilestoneProposals key={d.id} departmentId={d.id} onMoved={load} />)}
      {available.length === 0 && !access.activate && <p className="muted">{t.fieldPlanner.nothing}</p>}
      <div className="planner-tiles">
        {visible.map((key, i) => (
          <section key={key} className={`card stack planner-tile${widthOf(key) === 3 ? ' planner-tile-wide' : widthOf(key) === 2 ? ' planner-tile-double' : ''}${arranging ? ' is-arranging' : ''}${dragging?.key === key ? ' is-dragged' : ''}${dragging?.over === key ? ' is-target' : ''}${key === 'updates' && (updates?.unread ?? 0) > 0 ? ' planner-notice' : ''}`}
            data-tile={key}
            style={dragging?.key === key ? { transform: `translate(${dragging.dx}px, ${dragging.dy}px)` } : undefined}
            onPointerDown={(e) => {
              if (!arranging || e.button !== 0 || (e.target as HTMLElement).closest('button, a, input, select')) return;
              // A finger drags by the title, so that the rest of the tile still scrolls the page.
              if (e.pointerType === 'touch' && !(e.target as HTMLElement).closest('.planner-tile-head')) return;
              e.currentTarget.setPointerCapture(e.pointerId);
              setDragging({ key, x: e.clientX, y: e.clientY, dx: 0, dy: 0, over: null });
            }}
            onPointerMove={(e) => {
              if (dragging?.key !== key) return;
              const under = document.elementsFromPoint(e.clientX, e.clientY).map((el) => (el as HTMLElement).closest<HTMLElement>('[data-tile]')?.dataset.tile).find((k) => k && k !== key);
              setDragging({ ...dragging, dx: e.clientX - dragging.x, dy: e.clientY - dragging.y, over: (under as Tile | undefined) ?? null });
            }}
            onPointerUp={() => { if (dragging?.key === key) { if (dragging.over) place(key, dragging.over); setDragging(null); } }}
            onPointerCancel={() => setDragging(null)}>
            <div className="row planner-tile-head">
              <h2 className="grow">{h.tiles[key]}{key === 'updates' && (updates?.unread ?? 0) > 0 ? ` (${h.unread(updates!.unread)})` : ''}</h2>
              {arranging && (
                <>
                  <button type="button" className="btn btn-ghost btn-small" disabled={i === 0} aria-label={h.up} title={h.up} onClick={() => step(key, -1)}>↑</button>
                  <button type="button" className="btn btn-ghost btn-small" disabled={i === visible.length - 1} aria-label={h.down} title={h.down} onClick={() => step(key, 1)}>↓</button>
                  <button type="button" className="btn btn-ghost btn-small planner-tile-width" onClick={() => wider(key)}>{widthOf(key) === 3 ? h.narrower : h.wider}</button>
                  <button type="button" className="btn btn-ghost btn-small" onClick={() => patch({ hidden: [...hidden, key] })}>{h.hide}</button>
                </>
              )}
            </div>
            {content[key]()}
          </section>
        ))}
      </div>
      {arranging && hidden.length > 0 && (
        <section className="card stack">
          <h2>{h.hiddenTiles}</h2>
          <ul className="planner-updates">
            {hidden.map((key) => (
              <li key={key}><span>{h.tiles[key]}</span><button type="button" className="btn btn-small" onClick={() => patch({ hidden: hidden.filter((k) => k !== key) })}>{h.show}</button></li>
            ))}
          </ul>
        </section>
      )}
      {access.activate && (
        <section className="card stack">
          <h2>{t.fieldPlanner.setup.title}</h2>
          <p className="muted">{t.fieldPlanner.setup.hint}</p>
          {open(t.fieldPlanner.setup.open, FIELD_PLANNER_SETUP_PATH)}
        </section>
      )}
    </div>
  );
}
