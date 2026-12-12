/**
 * Team Planner, "Admin" (docs/field-planner.md, "Admin"): everything that is kept once and used
 * everywhere, split like the Admin area of the rest of the app (Franz, 2026-12-03): two areas in
 * the left menu and every list a page of its own below its area. "Department" holds what belongs
 * to one department (standard tasks, cost centers, settings): for its lead and for the team
 * members the lead gave it to. "Master admin" holds what is the same for all departments
 * (departments with Team Planner, functions and fields, WBS accounts, plants): for master admins
 * only. Which area a person gets comes from the access the server tells (`PlannerAccess`), what
 * they may change from each list itself.
 */
import { useEffect, useMemo, useState } from 'react';
import { fieldPlanner, type PlannerAccess, type PlannerAdminArea, type PlannerAdminPart, type PlannerCodes, type PlannerDepartmentRef, type Team } from '../../lib/api';
import { useT } from '../../i18n';
import { DepartmentSwitches } from './FieldPlannerPages';
import { DepartmentTabs } from './SchedulePage';
import { StandardTasksSetup } from './TaskStandards';
import { CodeLists, CostCenters, Settings } from './TeamPage';
import { TrainingTypesSetup } from './TrainingsPage';

const DEPARTMENT_KEY = 'ppm.fieldplanner.adminDepartment';

/** The plants a function code can name: the standard trades, kept in one place only (Admin > Standards > Trades). */
function Plants() {
  const t = useT();
  const [codes, setCodes] = useState<PlannerCodes | null>(null);
  useEffect(() => { fieldPlanner.codes().then(setCodes, () => undefined); }, []);
  return (
    <section className="card stack">
      <h2>{t.fieldPlanner.setup.tabs.plants}</h2>
      <p className="hint">{t.fieldPlanner.setup.plantsHint}</p>
      {codes && <div className="choice-list">{codes.trades.map((trade) => <span key={trade.name} className="chip planner-plant">{trade.name}</span>)}</div>}
    </section>
  );
}

export function FieldPlannerSetup({ access, area, part, onChanged }: { access: PlannerAccess; area: PlannerAdminArea; part: PlannerAdminPart; onChanged: () => void }) {
  const t = useT();
  const s = t.fieldPlanner.setup;
  // The departments whose lists the person opens: the ones they lead or were given; a master admin, who reads, all with Team Planner.
  const own = useMemo(() => [...access.leadOf, ...access.adminOf.filter((d) => !access.leadOf.some((l) => l.id === d.id))], [access]);
  const [departments, setDepartments] = useState<PlannerDepartmentRef[]>(own);
  useEffect(() => {
    if (!access.activate) { setDepartments(own); return; }
    fieldPlanner.departments().then((list) => setDepartments(list.filter((d) => d.active).map((d) => ({ id: d.id, name: d.name }))), () => setDepartments(own));
  }, [access, own]);
  const [picked, setDepartmentId] = useState(() => { try { return sessionStorage.getItem(DEPARTMENT_KEY) ?? ''; } catch { return ''; } });
  const departmentId = departments.some((d) => d.id === picked) ? picked : departments[0]?.id ?? '';
  // The department stays chosen from one list of the area to the next.
  const choose = (id: string) => { setDepartmentId(id); try { sessionStorage.setItem(DEPARTMENT_KEY, id); } catch { /* the choice then lasts for this page */ } };

  const [team, setTeam] = useState<Team | null>(null);
  const [teamVersion, setTeamVersion] = useState(0);
  const needsTeam = part === 'costCenters' || part === 'department';
  useEffect(() => {
    setTeam(null);
    if (needsTeam && departmentId) fieldPlanner.team(departmentId).then(setTeam, () => undefined);
  }, [needsTeam, departmentId, teamVersion]);

  if (area === 'master') {
    return (
      <div className="page stack">
        <div className="page-head"><h1>{s.title} · {s.master}</h1></div>
        <p className="hint">{s.masterHint}</p>
        {part === 'departments' && <DepartmentSwitches onChanged={onChanged} />}
        {part === 'codes' && <CodeLists only={['functions', 'fields']} />}
        {part === 'wbs' && <CodeLists only={['wbsAccounts']} />}
        {part === 'plants' && <Plants />}
        {part === 'trainings' && <TrainingTypesSetup />}
      </div>
    );
  }
  return (
    <div className="page stack">
      <div className="page-head"><h1>{s.title} · {s.ofDepartment}{departments.length === 1 ? ` · ${departments[0].name}` : ''}</h1></div>
      <p className="hint">{s.ofDepartmentHint}{own.length === 0 ? ` ${s.readOnly}` : ''}{access.activate ? '' : ` ${s.masterElse}`}</p>
      <DepartmentTabs departments={departments} departmentId={departmentId} onChange={choose} />
      {part === 'tasks' && departmentId && <StandardTasksSetup key={departmentId} departmentId={departmentId} withProjects={access.projects} />}
      {part === 'costCenters' && departmentId && (team ? <CostCenters team={team} onChanged={() => setTeamVersion((v) => v + 1)} /> : <p className="muted">{t.common.loading}</p>)}
      {part === 'department' && departmentId && (team
        ? <Settings key={`${team.departmentId}-${team.settings.workingDaysPerWeek}`} team={team} onChanged={() => setTeamVersion((v) => v + 1)} />
        : <p className="muted">{t.common.loading}</p>)}
    </div>
  );
}
