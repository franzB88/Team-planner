/**
 * Field Planner, "Schedule" (docs/field-planner.md): the plan of one of the departments the person
 * plans or is planned in. The plan itself, with planning by dragging, is `PlanBoard`.
 */
import { useEffect, useMemo, useState } from 'react';
import { fieldPlanner, type PersonalView, type PlannerAccess, type PlannerDepartmentRef } from '../../lib/api';
import { useT } from '../../i18n';
import { PlanBoard } from './PlanBoard';
import { usePersonalView } from './personalView';

/** The schedule of one of the departments the person plans or is planned in. */
export function FieldPlannerSchedule({ departments, ownIds, personal, remember }: {
  departments: PlannerDepartmentRef[];
  /** The departments the person leads or is in; any other one a master admin only reads. */
  ownIds?: string[];
  /** How the person left the schedule the last time. */
  personal: PersonalView;
  remember: (change: Partial<PersonalView>) => void;
}) {
  const t = useT();
  const p = t.fieldPlanner.plan;
  const [departmentId, setDepartmentIdState] = useState(() => departments.find((d) => d.id === personal.department)?.id ?? departments[0]?.id ?? '');
  const setDepartmentId = (id: string) => { setDepartmentIdState(id); remember({ department: id, filter: null }); };

  const shown = departments.find((d) => d.id === departmentId);
  // A master admin reads every plan; another department's plan must not look like the own team (Joris, 2026-12-04).
  const foreign = ownIds !== undefined && shown !== undefined && !ownIds.includes(shown.id);

  if (departments.length === 0) return <div className="page stack"><h1>{p.title}</h1><p className="card muted">{t.fieldPlanner.team.noDepartment}</p></div>;
  return (
    <div className="page page-wide stack">
      <div className="page-head"><h1>{p.title}</h1></div>
      <DepartmentTabs departments={departments} departmentId={departmentId} onChange={setDepartmentId} />
      {foreign && <p className="card muted" role="note">{p.foreignDepartment(shown.name)}</p>}
      <PlanBoard key={departmentId} departmentId={departmentId} scope={{ kind: 'all' }} personal={personal} remember={remember} />
    </div>
  );
}

/** One tab per department, where the person has more than one. */
export function DepartmentTabs({ departments, departmentId, onChange }: { departments: PlannerDepartmentRef[]; departmentId: string; onChange: (id: string) => void }) {
  const t = useT();
  if (departments.length < 2) return null;
  return (
    <nav className="tabs" aria-label={t.fieldPlanner.setup.departments}>
      {departments.map((d) => (
        <button key={d.id} type="button" className={`tab${d.id === departmentId ? ' is-active' : ''}`} onClick={() => onChange(d.id)}>{d.name}</button>
      ))}
    </nav>
  );
}

/**
 * The departments whose plan the person opens: the ones they lead and the teams they are in;
 * a master admin, who reads every plan, gets all the departments Field Planner is switched on for.
 */
export function usePlanDepartments(access: PlannerAccess): PlannerDepartmentRef[] | null {
  const own = useMemo(() => [...access.leadOf, ...access.memberOf.filter((m) => !access.leadOf.some((l) => l.id === m.id))], [access]);
  const [all, setAll] = useState<PlannerDepartmentRef[] | null>(access.activate ? null : own);
  useEffect(() => {
    if (!access.activate) { setAll(own); return; }
    fieldPlanner.departments().then((list) => {
      const active = list.filter((d) => d.active).map((d) => ({ id: d.id, name: d.name }));
      setAll([...own, ...active.filter((d) => !own.some((o) => o.id === d.id))]);
    }, () => setAll(own));
  }, [access, own]);
  return all;
}

export function FieldPlannerScheduleRoute({ access }: { access: PlannerAccess }) {
  const all = usePlanDepartments(access);
  const { view, patch } = usePersonalView();
  const ownIds = useMemo(() => [...access.leadOf, ...access.memberOf].map((d) => d.id), [access]);
  return all === null || view === null ? null : <FieldPlannerSchedule key={all.map((d) => d.id).join()} departments={all} ownIds={ownIds} personal={view} remember={patch} />;
}
