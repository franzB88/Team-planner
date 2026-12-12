/**
 * Field Planner, the page of one project and the page of one team member (docs/field-planner.md,
 * "Project and team member pages"): a click on a project or a name opens everything about it in
 * one place, with the same plan as the schedule page, cut to that project or person, and the
 * planning tasks of that project or person.
 */
import { useCallback, useEffect, useState, type ReactNode } from 'react';
import {
  ApiError, FIELD_PLANNER_PROJECTS_PATH, FIELD_PLANNER_TEAM_PATH, fieldPlanner, type PlannedAssignment, type PlannerAccess, type PlannerCodes, type PlannerDepartmentRef,
  type PlannerProject, type PlannerProjectList, type Schedule, type Team, type TeamMember,
} from '../../lib/api';
import { navigate } from '../../lib/router';
import { ProjectLinks } from './AssignmentDrawer';
import { errorText, useLanguage, useT } from '../../i18n';
import { milestoneDate } from '../shared/MilestoneFields';
import { PlannerProjectForm } from './FieldPlannerPages';
import { PlanBoard } from './PlanBoard';
import { DepartmentTabs, usePlanDepartments } from './SchedulePage';
import { DepartmentTasks } from './Tasks';
import { EditMember } from './TeamPage';
import { useDay } from './Timeline';
import { usePersonalView } from './personalView';
import { addDays, today } from './schedule';

const code = (e: unknown) => (e instanceof ApiError ? e.code : 'unknown');

/** Everything planned around today, far enough both ways for a list of all positions of a project or person. */
function useWholePlan(departmentId: string, version: number): Schedule | null {
  const [plan, setPlan] = useState<Schedule | null>(null);
  useEffect(() => {
    let live = true;
    if (departmentId) fieldPlanner.schedule(departmentId, addDays(today(), -366), addDays(today(), 3 * 366)).then((s) => { if (live) setPlan(s); }, () => { if (live) setPlan(null); });
    return () => { live = false; };
  }, [departmentId, version]);
  return plan;
}

function Back({ to, label }: { to: string; label: string }) {
  return <button type="button" className="btn btn-ghost planner-back" onClick={() => navigate(to)}>‹ {label}</button>;
}

/** The positions of a project or a person as a table; a click on the other side of it opens that page. */
function Positions({ rows, schedule, of, canOpen }: { rows: PlannedAssignment[]; schedule: Schedule; of: 'project' | 'person'; canOpen: boolean }) {
  const t = useT();
  const p = t.fieldPlanner.plan;
  const day = useDay();
  if (rows.length === 0) return <p className="muted">{t.fieldPlanner.detail.nothingPlanned}</p>;
  const sorted = [...rows].sort((a, b) => a.firstDay.localeCompare(b.firstDay));
  const link = (label: ReactNode, to: string | null) => (to && canOpen ? <button type="button" className="plan-link" onClick={() => navigate(to)}>{label}</button> : label);
  return (
    <div className="table-wrap">
      <table className="table">
        <thead>
          <tr>
            <th>{of === 'project' ? p.person : p.bookedOn}</th>
            <th>{t.fieldPlanner.team.functionCode}</th>
            <th>{p.firstDay}</th>
            <th>{p.lastDay}</th>
          </tr>
        </thead>
        <tbody>
          {sorted.map((a) => {
            const person = schedule.people.find((x) => x.personId === a.personId);
            const project = schedule.projects.find((x) => x.id === a.projectId);
            const center = schedule.costCenters.find((c) => c.id === a.costCenterId);
            return (
              <tr key={a.id}>
                <td>
                  {of === 'project'
                    ? (person ? link(<strong>{person.name}</strong>, `${FIELD_PLANNER_TEAM_PATH}/${person.memberId}`) : <span className="muted">{p.nobodyYet}</span>)
                    : a.kind !== 'Work' ? p.kinds[a.kind]
                      : project ? link(<strong>{project.shortCode} · {project.name}</strong>, `${FIELD_PLANNER_PROJECTS_PATH}/${project.id}`)
                        : center ? `${center.number} · ${center.name}` : a.label}
                  {!a.own && a.department && <span className="muted"> · {a.department}</span>}
                </td>
                <td>{a.code}</td>
                <td>{day(a.firstDay)}</td>
                <td>{day(a.lastDay)}</td>
              </tr>
            );
          })}
        </tbody>
      </table>
    </div>
  );
}

/** One project: its schedule, the people planned there, its data. */
export function FieldPlannerProjectPage({ access, projectId }: { access: PlannerAccess; projectId: string }) {
  const t = useT();
  const d = t.fieldPlanner.detail;
  const language = useLanguage();
  const departments = usePlanDepartments(access);
  const { view, patch } = usePersonalView();
  const [list, setList] = useState<PlannerProjectList | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [departmentId, setDepartmentId] = useState('');
  const [tab, setTab] = useState<'schedule' | 'tasks' | 'people' | 'details'>('schedule');
  const [version, setVersion] = useState(0);
  const load = useCallback(() => { fieldPlanner.projects().then((l) => { setList(l); setError(null); }, (e) => setError(code(e))); }, []);
  useEffect(load, [load]);
  const department = departmentId || departments?.[0]?.id || '';
  const plan = useWholePlan(tab === 'people' ? department : '', version);

  if (error) return <div className="page stack"><p className="alert alert-bad" role="alert">{errorText(t, error)}</p></div>;
  if (!list || !departments || !view) return null;
  const project: PlannerProject | undefined = list.items.find((x) => x.id === projectId);
  if (!project) return <div className="page stack"><Back to={FIELD_PLANNER_PROJECTS_PATH} label={t.fieldPlanner.projects.title} /><p className="card muted">{t.fieldPlanner.projects.none}</p></div>;
  const dated = project.milestones.filter((m) => m.date);
  // The tasks of a department are for its leads; a master admin reads them.
  const readsTasks = access.activate || access.leadOf.some((x) => x.id === department);
  return (
    <div className="page page-wide stack">
      <Back to={FIELD_PLANNER_PROJECTS_PATH} label={t.fieldPlanner.projects.title} />
      <div className="page-head">
        <h1>{project.code} · {project.name}</h1>
      </div>
      <p className="muted planner-facts-line">
        <strong>{project.shortCode}</strong>
        {[project.customer, project.site].filter(Boolean).map((v) => <span key={v}> · {v}</span>)}
        {dated.length > 0 && <span> · {dated.map((m) => `${m.name} ${milestoneDate(m.date!, language)}`).join(' · ')}</span>}
        {!project.inUse && <span className="status status-invited">{t.fieldPlanner.projects.plannerOnly}</span>}
        {project.status === 'Closed' && <span className="status status-deactivated">{t.projects.statusLabel.Closed}</span>}
      </p>
      {project.inUse && <ProjectLinks projectId={project.id} />}
      <nav className="tabs" aria-label={project.name}>
        {(['schedule', 'tasks', 'people', 'details'] as const).filter((k) => k !== 'tasks' || readsTasks).map((k) => (
          <button key={k} type="button" className={`tab${k === tab ? ' is-active' : ''}`} onClick={() => { setTab(k); setVersion((v) => v + 1); }}>{d.tabs[k]}</button>
        ))}
      </nav>
      {tab !== 'details' && <DepartmentTabs departments={departments} departmentId={department} onChange={setDepartmentId} />}
      {tab !== 'details' && !department && <p className="card muted">{t.fieldPlanner.team.noDepartment}</p>}
      {tab === 'schedule' && department && (
        <PlanBoard key={department} departmentId={department} scope={{ kind: 'project', projectId }} personal={view} remember={patch} />
      )}
      {tab === 'tasks' && department && readsTasks && <DepartmentTasks key={department} departmentId={department} projectId={projectId} title={d.tasksOfProject} />}
      {tab === 'people' && department && (
        <section className="card stack">
          <h2>{d.people}</h2>
          {!plan ? <p className="muted">{t.common.loading}</p>
            : <Positions rows={plan.assignments.filter((a) => a.projectId === projectId)} schedule={plan} of="project" canOpen={plan.canEdit} />}
        </section>
      )}
      {tab === 'details' && (list.canEnter && !project.inUse
        ? <PlannerProjectForm key={project.id} project={project} standardMilestones={list.standardMilestones} onCancel={() => setTab('schedule')} onSaved={load} />
        : (
          <section className="card stack">
            <h2>{d.tabs.details}</h2>
            <dl className="planner-facts">
              <dt>{t.projects.code}</dt><dd>{project.code}</dd>
              <dt>{t.fieldPlanner.projects.shortCode}</dt><dd>{project.shortCode}</dd>
              <dt>{t.projects.name}</dt><dd>{project.name}</dd>
              {project.customer && <><dt>{t.projects.customer}</dt><dd>{project.customer}</dd></>}
              {project.site && <><dt>{t.projects.site}</dt><dd>{project.site}</dd></>}
              {dated.map((m) => <span key={m.name} style={{ display: 'contents' }}><dt>{m.name}</dt><dd>{milestoneDate(m.date!, language)}</dd></span>)}
            </dl>
            {project.inUse && <p className="hint">{t.fieldPlanner.projects.inUseHint}</p>}
          </section>
        ))}
    </div>
  );
}

/** One member of a team: the own schedule, every position, function and plants. */
export function FieldPlannerMemberPage({ access, memberId }: { access: PlannerAccess; memberId: string }) {
  const t = useT();
  const d = t.fieldPlanner.detail;
  const { view, patch } = usePersonalView();
  const [departments, setDepartments] = useState<PlannerDepartmentRef[] | null>(access.activate ? null : access.leadOf);
  const [found, setFound] = useState<{ team: Team; member: TeamMember } | null | undefined>(undefined);
  const [codes, setCodes] = useState<PlannerCodes | null>(null);
  const [version, setVersion] = useState(0);
  const [planVersion, setPlanVersion] = useState(0);
  useEffect(() => {
    if (!access.activate) { setDepartments(access.leadOf); return; }
    fieldPlanner.departments().then((l) => setDepartments(l.filter((x) => x.active).map((x) => ({ id: x.id, name: x.name }))), () => setDepartments(access.leadOf));
  }, [access]);
  // The member belongs to one of the teams the person may open; the first one that has them is it.
  useEffect(() => {
    if (!departments) return;
    let live = true;
    void (async () => {
      for (const department of departments) {
        const team = await fieldPlanner.team(department.id).catch(() => null);
        const member = team?.members.find((m) => m.id === memberId);
        if (team && member) { if (live) setFound({ team, member }); return; }
      }
      if (live) setFound(null);
    })();
    return () => { live = false; };
  }, [departments, memberId, version]);
  useEffect(() => { fieldPlanner.codes().then(setCodes, () => undefined); }, []);
  const plan = useWholePlan(found?.team.departmentId ?? '', planVersion);

  if (found === undefined || !view) return null;
  if (found === null) return <div className="page stack"><Back to={FIELD_PLANNER_TEAM_PATH} label={t.fieldPlanner.team.title} /><p className="card muted">{t.fieldPlanner.team.nobodyFound}</p></div>;
  const { team, member } = found;
  return (
    <div className="page page-wide stack">
      <Back to={FIELD_PLANNER_TEAM_PATH} label={t.fieldPlanner.team.title} />
      <div className="page-head"><h1>{member.name}</h1></div>
      <p className="muted planner-facts-line">
        {[team.departmentName, member.company, member.code, member.roleLabel].filter(Boolean).join(' · ')}
        {member.access === 'None' && <span className="status status-deactivated">{t.fieldPlanner.team.access.None}</span>}
        {member.access === 'Invited' && <span className="status status-invited">{t.fieldPlanner.team.access.Invited}</span>}
      </p>
      <h2>{t.fieldPlanner.plan.title}</h2>
      <PlanBoard key={team.departmentId} departmentId={team.departmentId} scope={{ kind: 'person', personId: member.personId }} personal={view} remember={patch}
        onPlanChanged={() => setPlanVersion((v) => v + 1)} />
      <section className="card stack">
        <h2>{d.positions}</h2>
        {!plan ? <p className="muted">{t.common.loading}</p>
          : <Positions rows={plan.assignments.filter((a) => a.personId === member.personId)} schedule={plan} of="person" canOpen={access.projects} />}
      </section>
      <DepartmentTasks departmentId={team.departmentId} personId={member.personId} title={t.fieldPlanner.tasks.pageTitle} />
      {team.canEdit && codes && (
        <EditMember key={`${member.id}-${version}`} departmentId={team.departmentId} member={member} codes={codes} onDone={() => setVersion((v) => v + 1)} />
      )}
    </div>
  );
}
