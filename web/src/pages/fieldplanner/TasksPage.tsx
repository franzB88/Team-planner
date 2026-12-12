/**
 * Field Planner, "Tasks" (docs/field-planner.md, "Planning tasks"): the own planning tasks with
 * the open tasks of the rest of the app next to them, and for a lead the overview of the
 * department by project and by person. Planning tasks are Field Planner's own; the items of the
 * app are only shown and opened where they belong. The standard tasks are kept under Admin.
 */
import { useCallback, useEffect, useState } from 'react';
import { ApiError, fieldPlanner, safeLink, trainingIsTask, type MyPlannerTasks, type PlannerAccess, type PlannerDepartmentRef, type PlannerTask } from '../../lib/api';
import { errorText, useLanguage, useT } from '../../i18n';
import { DepartmentTasks, TaskDrawer, TaskGroups } from './Tasks';
import { TrainingTaskList, useMyTrainings } from './TrainingsPage';

const code = (e: unknown) => (e instanceof ApiError ? e.code : 'unknown');

/** The own tasks: planning tasks by project, to tick and to open, and the open items of the app. */
function MyTasks() {
  const t = useT();
  const x = t.fieldPlanner.tasks;
  const language = useLanguage();
  const day = (iso: string) => new Date(`${iso}T00:00:00Z`).toLocaleDateString(language, { timeZone: 'UTC', day: '2-digit', month: '2-digit', year: 'numeric' });
  const [mine, setMine] = useState<MyPlannerTasks | null>(null);
  const [opened, setOpened] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const load = useCallback(() => { fieldPlanner.myTasks().then(setMine, (e) => setError(code(e))); }, []);
  useEffect(load, [load]);
  const done = (task: PlannerTask, value: boolean) => { fieldPlanner.setTaskDone(task.id, value).then(load, (e) => setError(code(e))); };
  const trainingTasks = (useMyTrainings().list ?? []).filter(trainingIsTask);
  if (!mine) return error ? <p className="alert alert-bad" role="alert">{errorText(t, error)}</p> : <p className="muted">{t.common.loading}</p>;
  return (
    <>
      {trainingTasks.length > 0 && (
        <section className="card stack">
          <h2>{t.fieldPlanner.trainings.toRenew}</h2>
          <TrainingTaskList list={trainingTasks} />
        </section>
      )}
      <section className="card stack">
        <h2>{x.mine}</h2>
        {error && <p className="alert alert-bad" role="alert">{errorText(t, error)}</p>}
        {mine.tasks.length === 0 ? <p className="muted">{x.noneMine}</p>
          : <TaskGroups tasks={mine.tasks} by="project" showPerson={false} canTick onDone={done} onOpen={(task) => setOpened(task.id)} />}
      </section>
      <section className="card stack">
        <h2>{x.openItems}</h2>
        <p className="hint">{x.openItemsHint}</p>
        {mine.openItems.length === 0 ? <p className="muted">{x.noOpenItems}</p> : (
          <ul className="plain-list planner-tasks">
            {mine.openItems.map((item) => (
              <li key={item.id}>
                <a className="btn btn-ghost planner-item" href={safeLink(item.link)} target="_blank" rel="noopener noreferrer">
                  <strong>{item.label}</strong> {item.subject}{item.projectNumber ? ` · ${item.projectNumber}` : ''}
                </a>
                {item.deadline && <span className={`status ${item.overdue ? 'status-error' : 'status-deactivated'}`}>{x.due(day(item.deadline))}</span>}
              </li>
            ))}
          </ul>
        )}
      </section>
      {opened && <TaskDrawer key={opened} taskId={opened} onClose={() => setOpened(null)} onChanged={load} />}
    </>
  );
}

/** "Tasks": the own ones for everybody; a lead (and a master admin, reading) also gets a tab per department. */
export function FieldPlannerTasks({ access }: { access: PlannerAccess }) {
  const t = useT();
  const x = t.fieldPlanner.tasks;
  const [departments, setDepartments] = useState<PlannerDepartmentRef[]>(access.leadOf);
  const [tab, setTab] = useState(access.leadOf[0]?.id ?? 'mine');
  useEffect(() => {
    if (!access.activate) { setDepartments(access.leadOf); return; }
    fieldPlanner.departments().then((list) => setDepartments(list.filter((d) => d.active).map((d) => ({ id: d.id, name: d.name }))), () => setDepartments(access.leadOf));
  }, [access]);
  return (
    <div className="page stack">
      <h1>{x.pageTitle}</h1>
      {departments.length > 0 && (
        <nav className="tabs" aria-label={x.pageTitle}>
          {departments.map((d) => <button key={d.id} type="button" className={`tab${tab === d.id ? ' is-active' : ''}`} onClick={() => setTab(d.id)}>{x.teamOf(d.name)}</button>)}
          <button type="button" className={`tab${tab === 'mine' ? ' is-active' : ''}`} onClick={() => setTab('mine')}>{x.mine}</button>
        </nav>
      )}
      {tab === 'mine' ? <MyTasks /> : <DepartmentTasks key={tab} departmentId={tab} />}
    </div>
  );
}
