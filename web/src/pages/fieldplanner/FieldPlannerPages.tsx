/**
 * Field Planner (docs/field-planner.md): the project register, and the list of departments the
 * master admin switches it on for (a tab of `SetupPage.tsx`). The start page is `StartPage.tsx`.
 */
import { useEffect, useState, type FormEvent } from 'react';
import {
  ApiError, FIELD_PLANNER_PROJECTS_PATH, fieldPlanner, projectCodeParts, projectNumberFits, projectShortCode, type PlannerDepartment, type PlannerProject,
  type PlannerProjectInput, type PlannerProjectList,
} from '../../lib/api';
import { navigate } from '../../lib/router';
import { errorText, useLanguage, useT } from '../../i18n';
import { MilestoneFields, milestoneDate } from '../shared/MilestoneFields';

/** Admin, "Departments": every department with the switch that makes its heads leads in Field Planner (master admins). */
export function DepartmentSwitches({ onChanged }: { onChanged: () => void }) {
  const t = useT();
  const [departments, setDepartments] = useState<PlannerDepartment[] | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState<string | null>(null);

  const fail = (e: unknown) => setError(e instanceof ApiError ? e.code : 'unknown');
  const load = () => fieldPlanner.departments().then(setDepartments, fail);
  useEffect(() => { void load(); }, []);

  async function change(department: PlannerDepartment, active: boolean) {
    setBusy(department.id);
    setError(null);
    try {
      await fieldPlanner.setActive(department.id, active);
      onChanged();
    } catch (e) {
      fail(e);
    } finally {
      await load();
      setBusy(null);
    }
  }

  return (
      <section className="card stack">
        <h2>{t.fieldPlanner.setup.tabs.departments}</h2>
        <p className="hint">{t.fieldPlanner.setup.hint}</p>
        <p className="hint">{t.fieldPlanner.setup.offHint}</p>
        {error && <p className="alert alert-bad" role="alert">{errorText(t, error)}</p>}
        {departments === null ? !error && <p className="muted">{t.common.loading}</p>
          : departments.length === 0 ? <p className="muted">{t.fieldPlanner.setup.noDepartments}</p> : (
            <ul className="standard-list department-list">
              {departments.map((d) => (
                <li key={d.id} className={d.depth > 0 ? 'department-sub' : undefined} style={{ marginLeft: `${d.depth * 1.5}rem` }}>
                  <label className="check">
                    <input type="checkbox" checked={d.active} disabled={busy !== null} onChange={(e) => void change(d, e.target.checked)} />
                    {' '}
                    <span>
                      <strong>{d.name}</strong><br />
                      <span className="muted">{d.heads.length > 0 ? t.fieldPlanner.setup.heads(d.heads.join(', ')) : t.fieldPlanner.setup.noHeads}</span>
                    </span>
                  </label>
                </li>
              ))}
            </ul>
          )}
      </section>
  );
}

const EMPTY_PROJECT: PlannerProjectInput = { code: '', name: '', customer: '', site: '', customerInitials: '', milestones: [] };

/** Form for a project of the register: a new one, or one that only Field Planner has so far. */
export function PlannerProjectForm({ project, standardMilestones, onSaved, onCancel }: {
  project: PlannerProject | null;
  standardMilestones: string[];
  onSaved: () => void;
  onCancel: () => void;
}) {
  const t = useT();
  const [input, setInput] = useState<PlannerProjectInput>(() => (project
    ? { code: Object.values(projectCodeParts(project.code)).join(''), name: project.name, customer: project.customer ?? '', site: project.site ?? '',
      customerInitials: project.customerInitials ?? '', milestones: project.milestones }
    : EMPTY_PROJECT));
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const set = (patch: Partial<PlannerProjectInput>) => setInput((i) => ({ ...i, ...patch }));
  // The number is typed in two parts and kept as one (Franz, 2026-12-02): "BR" and "01-2966117" are BR01-2966117.
  const [parts, setParts] = useState(() => projectCodeParts(project?.code ?? ''));
  const setPart = (patch: Partial<typeof parts>) => { const next = { ...parts, ...patch }; setParts(next); set({ code: next.company + next.number }); };

  async function submit(e: FormEvent) {
    e.preventDefault();
    setBusy(true);
    setError(null);
    try {
      if (project) await fieldPlanner.changeProject(project.id, input);
      else await fieldPlanner.enterProject(input);
      onSaved();
    } catch (err) {
      setError(err instanceof ApiError ? err.code : 'unknown');
    } finally {
      setBusy(false);
    }
  }

  return (
    <form className="card stack" onSubmit={submit}>
      <h2>{project ? t.fieldPlanner.projects.editTitle : t.fieldPlanner.projects.createTitle}</h2>
      {error && <p className="alert alert-bad" role="alert">{errorText(t, error)}</p>}
      <div className="form-grid">
        <div className="field">
          <span id="planner-project-number">{t.projects.code}</span>
          <div className="planner-number">
            <input maxLength={3} value={parts.company} aria-label={t.fieldPlanner.projects.company} title={t.fieldPlanner.projects.company}
              onChange={(e) => setPart({ company: e.target.value.replace(/[^A-Za-z]/g, '').toUpperCase() })} />
            <input required maxLength={17} value={parts.number} placeholder="01-2966117" aria-labelledby="planner-project-number"
              onChange={(e) => setPart({ number: e.target.value.toUpperCase() })} />
          </div>
        </div>
        <label className="field">
          <span>{t.projects.name}</span>
          <input required maxLength={200} value={input.name} onChange={(e) => set({ name: e.target.value })} />
        </label>
        <label className="field">
          <span>{t.projects.customer}</span>
          <input maxLength={200} value={input.customer} onChange={(e) => set({ customer: e.target.value })} />
        </label>
        <label className="field">
          <span>{t.projects.site}</span>
          <input maxLength={200} value={input.site} onChange={(e) => set({ site: e.target.value })} />
        </label>
        <label className="field">
          <span>{t.projects.customerInitials}</span>
          <input maxLength={10} value={input.customerInitials} placeholder={projectShortCode('', '', input.customer)} onChange={(e) => set({ customerInitials: e.target.value.toUpperCase() })} />
        </label>
      </div>
      {input.code.trim() && !projectNumberFits(input.code) && <p className="alert alert-warn">{t.fieldPlanner.projects.numberHint}</p>}
      {input.code.trim() && (
        <p className="hint"><strong>{input.code} · {t.fieldPlanner.projects.shortCode}: {projectShortCode(input.code, input.customerInitials, input.customer)}</strong> · {t.fieldPlanner.projects.shortCodeHint}</p>
      )}
      <fieldset className="stack choice-set">
        <legend>{t.milestones.title}</legend>
        <p className="hint">{t.fieldPlanner.projects.milestonesHint}</p>
        <MilestoneFields offered={standardMilestones} value={input.milestones} onChange={(milestones) => set({ milestones })} />
      </fieldset>
      <div className="row">
        <button className="btn btn-primary" disabled={busy}>{project ? t.fieldPlanner.projects.save : t.fieldPlanner.projects.create}</button>
        <button type="button" className="btn btn-ghost" onClick={onCancel}>{t.common.cancel}</button>
      </div>
    </form>
  );
}

/** The project register: every project of the installation, and entering one for the planning (leads). */
export function FieldPlannerProjects() {
  const t = useT();
  const language = useLanguage();
  const [list, setList] = useState<PlannerProjectList | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [q, setQ] = useState('');
  const [status, setStatus] = useState<'Active' | 'Closed' | 'All'>('Active');
  const [onlyNew, setOnlyNew] = useState(false);
  /** The form: closed, a new project, or the project being changed. */
  const [form, setForm] = useState<null | 'new' | PlannerProject>(null);

  const load = () => fieldPlanner.projects().then((l) => { setList(l); setError(null); }, (e) => setError(e instanceof ApiError ? e.code : 'unknown'));
  useEffect(() => { void load(); }, []);

  const text = q.trim().toLowerCase();
  const shown = (list?.items ?? []).filter((p) =>
    (status === 'All' || p.status === status)
    && (!onlyNew || !p.inUse)
    && (!text || [p.code, p.name, p.customer, p.site, p.shortCode].some((v) => v?.toLowerCase().includes(text))));

  return (
    <div className="page page-wide stack">
      <div className="page-head">
        <h1>{t.fieldPlanner.projects.title}</h1>
        {list?.canEnter && !form && <button className="btn btn-primary" onClick={() => setForm('new')}>{t.fieldPlanner.projects.create}</button>}
      </div>
      <p className="muted">{t.fieldPlanner.projects.intro}</p>
      {error && <p className="alert alert-bad" role="alert">{errorText(t, error)}</p>}
      {form && list && (
        <PlannerProjectForm key={form === 'new' ? 'new' : form.id} project={form === 'new' ? null : form} standardMilestones={list.standardMilestones}
          onCancel={() => setForm(null)} onSaved={() => { setForm(null); void load(); }} />
      )}
      {/* While a project is being entered the list is not shown below the form, as under Admin > Projects. */}
      {form ? null : !list ? !error && <p className="muted">{t.common.loading}</p> : (
        <>
          <div className="filter-bar">
            <input className="search" type="search" placeholder={t.fieldPlanner.projects.search} aria-label={t.fieldPlanner.projects.search}
              value={q} onChange={(e) => setQ(e.target.value)} />
            <select aria-label={t.projects.status} value={status} onChange={(e) => setStatus(e.target.value as typeof status)}>
              {(['Active', 'Closed', 'All'] as const).map((s) => <option key={s} value={s}>{t.projects.statusLabel[s]}</option>)}
            </select>
            <label className="check"><input type="checkbox" checked={onlyNew} onChange={(e) => setOnlyNew(e.target.checked)} /> {t.fieldPlanner.projects.onlyNew}</label>
          </div>
          {shown.length === 0 ? <p className="card muted">{t.fieldPlanner.projects.none}</p> : (
            <div className="table-wrap">
              <table className="table">
                <thead>
                  <tr>
                    <th>{t.projects.code}</th>
                    <th>{t.fieldPlanner.projects.shortCode}</th>
                    <th>{t.projects.name}</th>
                    <th className="hide-phone">{t.projects.customer}</th>
                    <th className="hide-phone">{t.projects.site}</th>
                    <th className="hide-phone">{t.milestones.title}</th>
                  </tr>
                </thead>
                <tbody>
                  {shown.map((p) => (
                    <tr key={p.id} className="row-link" onClick={() => navigate(`${FIELD_PLANNER_PROJECTS_PATH}/${p.id}`)}>
                      <td>
                        <button type="button" className="plan-link"><strong>{p.code}</strong></button>
                        {!p.numberFits && <div className="muted" title={t.fieldPlanner.projects.numberHint}>{t.fieldPlanner.projects.numberOdd}</div>}
                      </td>
                      <td>{p.shortCode}</td>
                      <td>
                        {p.name}
                        {!p.inUse && <span className="status status-invited">{t.fieldPlanner.projects.plannerOnly}</span>}
                        {p.status === 'Closed' && <span className="status status-deactivated">{t.projects.statusLabel.Closed}</span>}
                        <div className="muted show-phone">{[p.customer, p.site].filter(Boolean).join(' · ')}</div>
                      </td>
                      <td className="hide-phone">{p.customer}</td>
                      <td className="hide-phone">{p.site}</td>
                      <td className="hide-phone">
                        {p.milestones.filter((m) => m.date).map((m) => `${m.name} ${milestoneDate(m.date!, language)}`).join(' · ')}
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </>
      )}
    </div>
  );
}
