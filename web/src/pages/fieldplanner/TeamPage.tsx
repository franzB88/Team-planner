/**
 * Field Planner, "Team" (docs/field-planner.md, build step 3): the lead of a department keeps its
 * team (accounts, externals, people without access), their function codes, the cost centers and
 * the settings. Adding somebody to the team is the invitation into Field Planner. What the person
 * may do here is the server's answer (`Team.canEdit`), never a role checked in the page.
 */
import { useEffect, useState, type FormEvent } from 'react';
import {
  ApiError, FIELD_PLANNER_TEAM_PATH, fieldPlanner, type CodeEntry, type CostCenter, type PersonCandidate, type PlannerAccess, type PlannerCodes, type PlannerDepartmentRef,
  type Team, type TeamMember, type TeamMemberInput,
} from '../../lib/api';
import { navigate } from '../../lib/router';
import { errorText, useT } from '../../i18n';
import { PlantPicker } from './PlantPicker';

const code = (e: unknown) => (e instanceof ApiError ? e.code : 'unknown');

/** The fields of a function code: function, field and the plants, each plant a standard trade. */
function CodeFields({ codes, value, onChange }: { codes: PlannerCodes; value: TeamMemberInput; onChange: (patch: Partial<TeamMemberInput>) => void }) {
  const t = useT();
  const option = (e: CodeEntry) => <option key={e.code} value={e.code}>{e.name ? `${e.code} · ${e.name}` : e.code}</option>;
  // A code that left the list stays choosable on the member who has it.
  const kept = (list: CodeEntry[], current: string) => (current && !list.some((e) => e.code === current) ? [...list, { code: current, name: '' }] : list);
  return (
    <>
      <div className="form-grid">
        <label className="field">
          <span>{t.fieldPlanner.team.function}</span>
          <select value={value.function} onChange={(e) => onChange(e.target.value ? { function: e.target.value } : { function: '', field: '' })}>
            <option value="">{t.fieldPlanner.team.noCode}</option>
            {kept(codes.functions, value.function).map(option)}
          </select>
        </label>
        <label className="field">
          <span>{t.fieldPlanner.team.field}</span>
          <select value={value.field} disabled={!value.function} onChange={(e) => onChange({ field: e.target.value })}>
            <option value="">{t.fieldPlanner.team.noCode}</option>
            {kept(codes.fields, value.field).map(option)}
          </select>
        </label>
        <label className="field">
          <span>{t.fieldPlanner.team.roleLabel}</span>
          <input maxLength={100} value={value.roleLabel} placeholder={t.fieldPlanner.team.roleLabelHint} onChange={(e) => onChange({ roleLabel: e.target.value })} />
        </label>
      </div>
      <fieldset className="stack choice-set">
        <legend>{t.fieldPlanner.team.plants}</legend>
        <p className="hint">{t.fieldPlanner.team.plantsHint}</p>
        <PlantPicker offered={codes.trades} value={value.trades} onChange={(trades) => onChange({ trades })} />
      </fieldset>
    </>
  );
}

const emptyInput = (): TeamMemberInput => ({ function: '', field: '', trades: [], roleLabel: '', name: '', company: '', internal: false });

/** Adding somebody: found in the list of planned people and the accounts, or entered as a person without access. */
function AddMember({ departmentId, codes, onDone, onCancel }: { departmentId: string; codes: PlannerCodes; onDone: () => void; onCancel: () => void }) {
  const t = useT();
  const [q, setQ] = useState('');
  const [found, setFound] = useState<PersonCandidate[] | null>(null);
  /** The person chosen from the search, or 'new' for a person without access. */
  const [chosen, setChosen] = useState<PersonCandidate | 'new' | null>(null);
  const [input, setInput] = useState<TeamMemberInput>(emptyInput);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  useEffect(() => {
    // Short delay so typing does not send a request per key.
    const timer = setTimeout(() => { fieldPlanner.people(q).then(setFound, (e) => setError(code(e))); }, q ? 250 : 0);
    return () => clearTimeout(timer);
  }, [q]);

  async function submit(e: FormEvent) {
    e.preventDefault();
    if (!chosen) return;
    setBusy(true);
    setError(null);
    try {
      await fieldPlanner.addMember(departmentId, chosen === 'new'
        ? input
        : { function: input.function, field: input.field, trades: input.trades, roleLabel: input.roleLabel, personId: chosen.personId, userId: chosen.personId ? null : chosen.userId });
      onDone();
    } catch (err) {
      setError(code(err));
    } finally {
      setBusy(false);
    }
  }

  return (
    <form className="card stack" onSubmit={submit}>
      <h2>{t.fieldPlanner.team.add}</h2>
      {error && <p className="alert alert-bad" role="alert">{errorText(t, error)}</p>}
      {!chosen && (
        <>
          <p className="hint">{t.fieldPlanner.team.addHint}</p>
          <input className="input" type="search" autoFocus value={q} placeholder={t.fieldPlanner.team.search} aria-label={t.fieldPlanner.team.search}
            onChange={(e) => setQ(e.target.value)} />
          {found && found.length > 0 && (
            <ul className="plain-list planner-candidates">
              {found.map((p) => (
                <li key={p.personId ?? p.userId} className="row">
                  <span className="grow">
                    <strong>{p.name}</strong>
                    {p.company && <span className="muted"> · {p.company}</span>}
                    {p.access === 'None' && <span className="status status-deactivated">{t.fieldPlanner.team.access.None}</span>}
                    {p.access === 'Invited' && <span className="status status-invited">{t.fieldPlanner.team.access.Invited}</span>}
                    {p.teams.length > 0 && <span className="muted"> · {t.fieldPlanner.team.inTeams(p.teams.join(', '))}</span>}
                  </span>
                  <button type="button" className="btn btn-ghost" onClick={() => setChosen(p)}>{t.fieldPlanner.team.choose}</button>
                </li>
              ))}
            </ul>
          )}
          {found && found.length === 0 && <p className="muted">{t.fieldPlanner.team.nobodyFound}</p>}
          <div className="row">
            <button type="button" className="btn btn-ghost" onClick={() => { setChosen('new'); setInput({ ...emptyInput(), name: q.trim() }); }}>{t.fieldPlanner.team.newWithout}</button>
            <button type="button" className="btn btn-ghost" onClick={onCancel}>{t.common.cancel}</button>
          </div>
        </>
      )}
      {chosen && (
        <>
          {chosen === 'new' ? (
            <>
              <p className="hint">{t.fieldPlanner.team.withoutHint}</p>
              <div className="form-grid">
                <label className="field">
                  <span>{t.fieldPlanner.team.name}</span>
                  <input required maxLength={200} value={input.name} onChange={(e) => setInput({ ...input, name: e.target.value })} />
                </label>
                <label className="field">
                  <span>{t.fieldPlanner.team.company}</span>
                  <input maxLength={200} value={input.company} onChange={(e) => setInput({ ...input, company: e.target.value })} />
                </label>
              </div>
              <label className="check">
                <input type="checkbox" checked={input.internal} onChange={(e) => setInput({ ...input, internal: e.target.checked })} /> {t.fieldPlanner.team.countsInternal}
              </label>
            </>
          ) : (
            <p><strong>{chosen.name}</strong>{chosen.company && <span className="muted"> · {chosen.company}</span>}</p>
          )}
          <CodeFields codes={codes} value={input} onChange={(patch) => setInput({ ...input, ...patch })} />
          <div className="row">
            <button className="btn btn-primary" disabled={busy}>{t.fieldPlanner.team.addSubmit}</button>
            <button type="button" className="btn btn-ghost" onClick={() => setChosen(null)}>{t.fieldPlanner.team.back}</button>
            <button type="button" className="btn btn-ghost" onClick={onCancel}>{t.common.cancel}</button>
          </div>
        </>
      )}
    </form>
  );
}

/** Changing a member: the function code and role label; name and company of a person without access. */
export function EditMember({ departmentId, member, codes, onDone, onCancel }: { departmentId: string; member: TeamMember; codes: PlannerCodes; onDone: () => void; onCancel?: () => void }) {
  const t = useT();
  const [input, setInput] = useState<TeamMemberInput>({ function: member.function, field: member.field, trades: member.trades, roleLabel: member.roleLabel,
    name: member.name, company: member.company ?? '', internal: member.internal, admin: member.admin });
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const without = member.userId === null;

  async function submit(e: FormEvent) {
    e.preventDefault();
    setBusy(true);
    setError(null);
    try {
      await fieldPlanner.changeMember(departmentId, member.id, without ? { ...input, admin: false } : { function: input.function, field: input.field, trades: input.trades, roleLabel: input.roleLabel, admin: !!input.admin });
      onDone();
    } catch (err) {
      setError(code(err));
    } finally {
      setBusy(false);
    }
  }

  return (
    <form className="card stack" onSubmit={submit}>
      <h2>{onCancel ? member.name : t.fieldPlanner.detail.code}</h2>
      {error && <p className="alert alert-bad" role="alert">{errorText(t, error)}</p>}
      {without && (
        <>
          <div className="form-grid">
            <label className="field">
              <span>{t.fieldPlanner.team.name}</span>
              <input required maxLength={200} value={input.name} onChange={(e) => setInput({ ...input, name: e.target.value })} />
            </label>
            <label className="field">
              <span>{t.fieldPlanner.team.company}</span>
              <input maxLength={200} value={input.company} onChange={(e) => setInput({ ...input, company: e.target.value })} />
            </label>
          </div>
          <label className="check">
            <input type="checkbox" checked={!!input.internal} onChange={(e) => setInput({ ...input, internal: e.target.checked })} /> {t.fieldPlanner.team.countsInternal}
          </label>
        </>
      )}
      <CodeFields codes={codes} value={input} onChange={(patch) => setInput({ ...input, ...patch })} />
      {!without && (
        <>
          <label className="check">
            <input type="checkbox" checked={!!input.admin} onChange={(e) => setInput({ ...input, admin: e.target.checked })} /> {t.fieldPlanner.team.adminAccess}
          </label>
          <p className="hint">{t.fieldPlanner.team.adminAccessHint}</p>
        </>
      )}
      <div className="row">
        <button className="btn btn-primary" disabled={busy}>{t.fieldPlanner.team.save}</button>
        {onCancel && <button type="button" className="btn btn-ghost" onClick={onCancel}>{t.common.cancel}</button>}
      </div>
    </form>
  );
}

/**
 * Giving a person without access their OpTasks account: accounts are kept in OpTasks, Team Planner
 * links the entry to the account with this email; the entry keeps everything planned.
 */
function InviteMember({ departmentId, member, onDone, onCancel }: { departmentId: string; member: TeamMember; onDone: () => void; onCancel: () => void }) {
  const t = useT();
  const [email, setEmail] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  async function submit(e: FormEvent) {
    e.preventDefault();
    setBusy(true);
    setError(null);
    try {
      await fieldPlanner.inviteMember(departmentId, member.id, { email });
      onDone();
    } catch (err) {
      setError(code(err));
    } finally {
      setBusy(false);
    }
  }

  return (
    <form className="card stack" onSubmit={submit}>
      <h2>{t.fieldPlanner.team.inviteTitle(member.name)}</h2>
      <p className="hint">{t.fieldPlanner.team.inviteHint}</p>
      {error && <p className="alert alert-bad" role="alert">{errorText(t, error)}</p>}
      <div className="form-grid">
        <label className="field"><span>{t.fieldPlanner.team.email}</span>
          <input required type="email" maxLength={254} value={email} onChange={(e) => setEmail(e.target.value)} /></label>
      </div>
      <div className="row">
        <button className="btn btn-primary" disabled={busy}>{t.fieldPlanner.team.inviteSubmit}</button>
        <button type="button" className="btn btn-ghost" onClick={onCancel}>{t.common.cancel}</button>
      </div>
    </form>
  );
}

/** The cost centers of the department: a short list edited in place. */
export function CostCenters({ team, onChanged }: { team: Team; onChanged: () => void }) {
  const t = useT();
  const empty = { number: '', name: '', shortCode: '' };
  const [fresh, setFresh] = useState(empty);
  const [edited, setEdited] = useState<Record<string, Omit<CostCenter, 'id'>>>({});
  const [error, setError] = useState<string | null>(null);

  async function run(action: () => Promise<unknown>) {
    setError(null);
    try {
      await action();
      onChanged();
    } catch (err) {
      setError(code(err));
    }
  }

  const fields = (value: Omit<CostCenter, 'id'>, set: (v: Omit<CostCenter, 'id'>) => void, label: string) => (
    <>
      <input className="planner-input" maxLength={20} value={value.number} placeholder={t.fieldPlanner.team.costNumber} aria-label={`${t.fieldPlanner.team.costNumber}: ${label}`}
        disabled={!team.canEdit} onChange={(e) => set({ ...value, number: e.target.value })} />
      <input className="planner-input grow" maxLength={100} value={value.name} placeholder={t.fieldPlanner.team.costName} aria-label={`${t.fieldPlanner.team.costName}: ${label}`}
        disabled={!team.canEdit} onChange={(e) => set({ ...value, name: e.target.value })} />
      <input className="planner-input" maxLength={20} value={value.shortCode} placeholder={t.fieldPlanner.team.costShort} aria-label={`${t.fieldPlanner.team.costShort}: ${label}`}
        disabled={!team.canEdit} onChange={(e) => set({ ...value, shortCode: e.target.value.toUpperCase() })} />
    </>
  );

  return (
    <section className="card stack">
      <h2>{t.fieldPlanner.team.costCenters}</h2>
      <p className="hint">{t.fieldPlanner.team.costCentersHint}</p>
      {error && <p className="alert alert-bad" role="alert">{errorText(t, error)}</p>}
      {team.costCenters.length === 0 && !team.canEdit && <p className="muted">{t.fieldPlanner.team.noCostCenters}</p>}
      <ul className="plain-list stack">
        {team.costCenters.map((c) => {
          const value = edited[c.id] ?? { number: c.number, name: c.name, shortCode: c.shortCode };
          const changed = value.number !== c.number || value.name !== c.name || value.shortCode !== c.shortCode;
          return (
            <li key={c.id} className="row">
              {fields(value, (v) => setEdited({ ...edited, [c.id]: v }), c.number)}
              {team.canEdit && changed && (
                <button type="button" className="btn btn-ghost" disabled={!value.number.trim() || !value.name.trim()}
                  onClick={() => void run(async () => { await fieldPlanner.changeCostCenter(team.departmentId, c.id, value); setEdited(({ [c.id]: _, ...rest }) => rest); })}>{t.fieldPlanner.team.save}</button>
              )}
              {team.canEdit && (
                <button type="button" className="btn btn-ghost" onClick={() => { if (window.confirm(t.fieldPlanner.team.confirmRemoveCost(c.number))) void run(() => fieldPlanner.removeCostCenter(team.departmentId, c.id)); }}>{t.fieldPlanner.team.remove}</button>
              )}
            </li>
          );
        })}
        {team.canEdit && (
          <li className="row">
            {fields(fresh, setFresh, t.fieldPlanner.team.costAdd)}
            <button type="button" className="btn btn-ghost" disabled={!fresh.number.trim() || !fresh.name.trim()}
              onClick={() => void run(async () => { await fieldPlanner.addCostCenter(team.departmentId, fresh); setFresh(empty); })}>{t.fieldPlanner.team.costAdd}</button>
          </li>
        )}
      </ul>
    </section>
  );
}

/** Working days per week a new assignment starts with. */
export function Settings({ team, onChanged }: { team: Team; onChanged: () => void }) {
  const t = useT();
  const [days, setDays] = useState(team.settings.workingDaysPerWeek);
  const [error, setError] = useState<string | null>(null);
  const [saved, setSaved] = useState(false);

  async function submit(e: FormEvent) {
    e.preventDefault();
    setError(null);
    setSaved(false);
    try {
      await fieldPlanner.setSettings(team.departmentId, { workingDaysPerWeek: days });
      setSaved(true);
      onChanged();
    } catch (err) {
      setError(code(err));
    }
  }

  return (
    <form className="card stack" onSubmit={submit}>
      <h2>{t.fieldPlanner.team.settings}</h2>
      {error && <p className="alert alert-bad" role="alert">{errorText(t, error)}</p>}
      {saved && <p className="alert alert-good">{t.fieldPlanner.team.saved}</p>}
      <fieldset className="form-grid plain" disabled={!team.canEdit}>
        <label className="field">
          <span>{t.fieldPlanner.team.workingDays}</span>
          <select value={days} onChange={(e) => setDays(Number(e.target.value))}>
            {[5, 6, 7].map((d) => <option key={d} value={d}>{d}</option>)}
          </select>
        </label>
      </fieldset>
      <p className="hint">{t.fieldPlanner.team.settingsHint}</p>
      {team.canEdit && <div className="row"><button className="btn btn-primary">{t.fieldPlanner.team.save}</button></div>}
    </form>
  );
}

/** One block of the team: the internal people or the externals. */
function MemberTable({ title, members, canEdit, onOpen, onEdit, onInvite, onRemove }: {
  title: string;
  members: TeamMember[];
  canEdit: boolean;
  onOpen: (m: TeamMember) => void;
  onEdit: (m: TeamMember) => void;
  onInvite: (m: TeamMember) => void;
  onRemove: (m: TeamMember) => void;
}) {
  const t = useT();
  return (
    <section className="stack">
      <h3>{title} <span className="muted">({members.length})</span></h3>
      {members.length === 0 ? <p className="muted">{t.fieldPlanner.team.nobody}</p> : (
        <div className="table-wrap planner-team-table">
          <table className="table">
            <thead>
              <tr>
                <th>{t.fieldPlanner.team.name}</th>
                <th className="hide-phone">{t.fieldPlanner.team.company}</th>
                <th>{t.fieldPlanner.team.functionCode}</th>
                <th className="hide-phone">{t.fieldPlanner.team.roleLabel}</th>
                <th />
              </tr>
            </thead>
            <tbody>
              {members.map((m) => (
                <tr key={m.id}>
                  <td>
                    <button type="button" className="plan-link" onClick={() => onOpen(m)}><strong>{m.name}</strong></button>
                    {m.access === 'None' && <span className="status status-deactivated">{t.fieldPlanner.team.access.None}</span>}
                    {m.access === 'Invited' && <span className="status status-invited">{t.fieldPlanner.team.access.Invited}</span>}
                    {m.admin && <span className="status status-active">{t.fieldPlanner.setup.title}</span>}
                    {m.email && <div className="muted">{m.email}</div>}
                  </td>
                  <td className="hide-phone">{m.company}</td>
                  <td>{m.code || <span className="muted">{t.fieldPlanner.team.noCode}</span>}</td>
                  <td className="hide-phone">{m.roleLabel}</td>
                  <td className="num">
                    {canEdit && (
                      <span className="row row-end">
                        {m.userId === null && <button type="button" className="btn btn-ghost" onClick={() => onInvite(m)}>{t.fieldPlanner.team.invite}</button>}
                        <button type="button" className="btn btn-ghost" onClick={() => onEdit(m)}>{t.fieldPlanner.team.edit}</button>
                        <button type="button" className="btn btn-ghost" onClick={() => onRemove(m)}>{t.fieldPlanner.team.remove}</button>
                      </span>
                    )}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </section>
  );
}

/** The team page for one of the departments the person plans (or, for a master admin, reads). */
export function FieldPlannerTeam({ departments, myUserId }: { departments: PlannerDepartmentRef[]; myUserId: string }) {
  const t = useT();
  const [departmentId, setDepartmentId] = useState(departments[0]?.id ?? '');
  const [team, setTeam] = useState<Team | null>(null);
  const [codes, setCodes] = useState<PlannerCodes | null>(null);
  const [error, setError] = useState<string | null>(null);
  /** The open form: adding, changing a member or inviting one. */
  const [form, setForm] = useState<null | 'add' | { edit: TeamMember } | { invite: TeamMember }>(null);

  const load = () => { if (departmentId) fieldPlanner.team(departmentId).then((x) => { setTeam(x); setError(null); }, (e) => setError(code(e))); };
  useEffect(() => { setTeam(null); setForm(null); load(); }, [departmentId]); // eslint-disable-line react-hooks/exhaustive-deps
  useEffect(() => { fieldPlanner.codes().then(setCodes, (e) => setError(code(e))); }, []);

  async function remove(member: TeamMember) {
    if (!window.confirm(t.fieldPlanner.team.confirmRemove(member.name))) return;
    try {
      await fieldPlanner.removeMember(departmentId, member.id);
    } catch (err) {
      setError(code(err));
    }
    load();
  }

  const done = () => { setForm(null); load(); };
  // The lead is not in the own team by itself; without an entry there is no own inventory, training or office day (UX review 2026-12-07).
  const outside = !!team?.canEditTeam && !team.members.some((m) => m.userId === myUserId);
  async function addMyself() {
    try {
      await fieldPlanner.addMember(departmentId, { userId: myUserId, function: '', field: '', trades: [], roleLabel: '' });
    } catch (err) {
      setError(code(err));
    }
    load();
  }
  const open = (m: TeamMember) => navigate(`${FIELD_PLANNER_TEAM_PATH}/${m.id}`);
  if (departments.length === 0) return <div className="page stack"><h1>{t.fieldPlanner.team.title}</h1><p className="card muted">{t.fieldPlanner.team.noDepartment}</p></div>;

  return (
    <div className="page page-wide stack">
      <div className="page-head">
        <h1>{t.fieldPlanner.team.title}</h1>
        {team?.canEditTeam && !form && (
          <div className="row">
            {outside && <button type="button" className="btn" onClick={() => void addMyself()}>{t.fieldPlanner.team.addMyself}</button>}
            <button className="btn btn-primary" onClick={() => setForm('add')}>{t.fieldPlanner.team.add}</button>
          </div>
        )}
      </div>
      {departments.length > 1 && (
        <nav className="tabs" aria-label={t.fieldPlanner.setup.departments}>
          {departments.map((d) => (
            <button key={d.id} type="button" className={`tab${d.id === departmentId ? ' is-active' : ''}`} onClick={() => setDepartmentId(d.id)}>{d.name}</button>
          ))}
        </nav>
      )}
      {error && <p className="alert alert-bad" role="alert">{errorText(t, error)}</p>}
      {!team || !codes ? !error && <p className="muted">{t.common.loading}</p>
        : form === 'add' ? <AddMember departmentId={departmentId} codes={codes} onDone={done} onCancel={() => setForm(null)} />
          : form && 'edit' in form ? <EditMember key={form.edit.id} departmentId={departmentId} member={form.edit} codes={codes} onDone={done} onCancel={() => setForm(null)} />
            : form && 'invite' in form ? <InviteMember key={form.invite.id} departmentId={departmentId} member={form.invite} onDone={done} onCancel={() => setForm(null)} />
              : (
                <>
                  <section className="card stack">
                    <h2>{team.departmentName}</h2>
                    <p className="hint">{t.fieldPlanner.team.hint}{outside ? ` ${t.fieldPlanner.team.addMyselfHint}` : ''}</p>
                    {/* Internal people and externals are two blocks, each with its heading (Franz, 2026-12-02). */}
                    <MemberTable title={t.fieldPlanner.team.internal} members={team.members.filter((m) => m.internal)} canEdit={team.canEditTeam} onOpen={open}
                      onEdit={(m) => setForm({ edit: m })} onInvite={(m) => setForm({ invite: m })} onRemove={(m) => void remove(m)} />
                    <MemberTable title={t.fieldPlanner.team.external} members={team.members.filter((m) => !m.internal)} canEdit={team.canEditTeam} onOpen={open}
                      onEdit={(m) => setForm({ edit: m })} onInvite={(m) => setForm({ invite: m })} onRemove={(m) => void remove(m)} />
                  </section>
                </>
              )}
    </div>
  );
}

/** The code lists of the installation, kept by the master admin: functions, fields and WBS accounts; a tab of the set-up shows some of them. */
export function CodeLists({ only = ['functions', 'fields', 'wbsAccounts'] }: { only?: ('functions' | 'fields' | 'wbsAccounts')[] } = {}) {
  const t = useT();
  const [codes, setCodes] = useState<PlannerCodes | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [saved, setSaved] = useState(false);
  useEffect(() => { fieldPlanner.codes().then(setCodes, (e) => setError(code(e))); }, []);
  if (!codes) return error ? <p className="alert alert-bad" role="alert">{errorText(t, error)}</p> : null;

  type Key = 'functions' | 'fields' | 'wbsAccounts';
  const put = (key: Key, list: CodeEntry[]) => { setCodes({ ...codes, [key]: list }); setSaved(false); };

  async function save() {
    setError(null);
    try {
      setCodes(await fieldPlanner.setCodes({ functions: codes!.functions, fields: codes!.fields, wbsAccounts: codes!.wbsAccounts }));
      setSaved(true);
    } catch (err) {
      setError(code(err));
    }
  }

  const list = (key: Key, maxCode: number) => (
    <fieldset className="stack choice-set" disabled={!codes.canEdit}>
      <legend>{t.fieldPlanner.codes.lists[key]}</legend>
      <ul className="plain-list stack">
        {codes[key].map((entry, i) => (
          <li key={i} className="row">
            <input className="planner-input" maxLength={maxCode} value={entry.code} aria-label={`${t.fieldPlanner.codes.code} ${i + 1}`} placeholder={t.fieldPlanner.codes.code}
              onChange={(e) => put(key, codes[key].map((x, n) => (n === i ? { ...x, code: e.target.value.toUpperCase() } : x)))} />
            <input className="planner-input grow" maxLength={100} value={entry.name} aria-label={`${t.fieldPlanner.codes.meaning} ${i + 1}`} placeholder={t.fieldPlanner.codes.meaning}
              onChange={(e) => put(key, codes[key].map((x, n) => (n === i ? { ...x, name: e.target.value } : x)))} />
            {codes.canEdit && <button type="button" className="btn btn-ghost" onClick={() => put(key, codes[key].filter((_, n) => n !== i))}>{t.fieldPlanner.team.remove}</button>}
          </li>
        ))}
      </ul>
      {codes.canEdit && <div className="row"><button type="button" className="btn btn-ghost" onClick={() => put(key, [...codes[key], { code: '', name: '' }])}>{t.fieldPlanner.codes.add}</button></div>}
    </fieldset>
  );

  return (
    <section className="card stack">
      <h2>{only.length === 1 ? t.fieldPlanner.codes.lists[only[0]] : t.fieldPlanner.codes.title}</h2>
      <p className="hint">{t.fieldPlanner.codes.hint}</p>
      {error && <p className="alert alert-bad" role="alert">{errorText(t, error)}</p>}
      {saved && <p className="alert alert-good">{t.fieldPlanner.team.saved}</p>}
      {only.includes('functions') && list('functions', 10)}
      {only.includes('fields') && list('fields', 10)}
      {only.includes('wbsAccounts') && list('wbsAccounts', 20)}
      {only.length === 1 && only[0] === 'wbsAccounts' && (
        <fieldset className="stack choice-set">
          <legend>{t.fieldPlanner.setup.plantSuffixes}</legend>
          <div className="choice-list">{codes.plantSuffixes.map((e) => <span key={e.code}><strong>{e.code}</strong> {e.name}</span>)}</div>
        </fieldset>
      )}
      {codes.canEdit && <div className="row"><button type="button" className="btn btn-primary" onClick={() => void save()}>{t.fieldPlanner.team.save}</button></div>}
    </section>
  );
}

/**
 * The departments whose team the person opens: the ones they lead; a master admin, who reads
 * every plan, gets all the departments Field Planner is switched on for.
 */
export function FieldPlannerTeamRoute({ access, myUserId }: { access: PlannerAccess; myUserId: string }) {
  const [all, setAll] = useState<PlannerDepartmentRef[] | null>(access.activate ? null : access.leadOf);
  useEffect(() => {
    if (!access.activate) { setAll(access.leadOf); return; }
    fieldPlanner.departments().then((list) => setAll(list.filter((d) => d.active).map((d) => ({ id: d.id, name: d.name }))), () => setAll(access.leadOf));
  }, [access]);
  return all === null ? null : <FieldPlannerTeam key={all.map((d) => d.id).join()} departments={all} myUserId={myUserId} />;
}
