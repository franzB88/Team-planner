/**
 * Field Planner notices (docs/field-planner.md): the updates a person gets when a lead plans
 * them, changes or removes their assignment (in the app, no email), and for the lead the
 * proposal to move positions when a milestone of a project moved.
 */
import { useCallback, useEffect, useState } from 'react';
import { ApiError, fieldPlanner, type MilestoneProposal, type PlanUpdate, type PlanUpdates } from '../../lib/api';
import { errorText, useLanguage, useT } from '../../i18n';

function useDay() {
  const language = useLanguage();
  return useCallback((iso: string) => new Date(`${iso}T00:00:00Z`).toLocaleDateString(language, { timeZone: 'UTC', day: '2-digit', month: '2-digit', year: 'numeric' }), [language]);
}

export function useUpdates() {
  const [updates, setUpdates] = useState<PlanUpdates | null>(null);
  const load = useCallback(() => { fieldPlanner.updates().then(setUpdates, () => setUpdates({ unread: 0, items: [] })); }, []);
  useEffect(load, [load]);
  const read = useCallback(() => {
    setUpdates((u) => u && { unread: 0, items: u.items.map((x) => ({ ...x, read: true })) });
    fieldPlanner.readUpdates().catch(() => undefined);
  }, []);
  return { updates, read, reload: load };
}

/** The list of updates, the unread ones marked. */
export function UpdateList({ items, limit }: { items: PlanUpdate[]; limit?: number }) {
  const t = useT();
  const h = t.fieldPlanner.home;
  const day = useDay();
  const language = useLanguage();
  const shown = limit ? items.slice(0, limit) : items;
  return (
    <ul className="planner-updates">
      {shown.map((u) => {
        const what = `${u.kind === 'Work' ? u.label || t.fieldPlanner.plan.kinds.Work : t.fieldPlanner.plan.kinds[u.kind]}, ${day(u.firstDay)} – ${day(u.lastDay)}`;
        return (
          <li key={u.id} className={u.read ? undefined : 'is-new'}>
            <span>
              <strong>{h.update[u.what](u.by, what)}</strong>
              {u.firstDayBefore && u.lastDayBefore && <span className="muted"> {h.was(`${day(u.firstDayBefore)} – ${day(u.lastDayBefore)}`)}</span>}
            </span>
            <span className="muted">{new Date(u.at).toLocaleDateString(language, { day: '2-digit', month: '2-digit' })}{u.department ? ` · ${u.department}` : ''}</span>
          </li>
        );
      })}
    </ul>
  );
}

/** The notice at the top of a page while something is unread. */
export function UpdatesBanner() {
  const t = useT();
  const h = t.fieldPlanner.home;
  const { updates, read } = useUpdates();
  if (!updates || updates.unread === 0) return null;
  return (
    <section className="card stack planner-notice" aria-live="polite">
      <div className="row">
        <h2 className="grow">{h.updatesBanner(updates.unread)}</h2>
        <button type="button" className="btn" onClick={read}>{h.markRead}</button>
      </div>
      <UpdateList items={updates.items.filter((u) => !u.read)} />
    </section>
  );
}

/** For the lead: milestones that moved since the department planned with them, with the positions that would move. */
export function MilestoneProposals({ departmentId, onMoved }: { departmentId: string; onMoved: () => void }) {
  const t = useT();
  const m = t.fieldPlanner.milestones;
  const day = useDay();
  const [list, setList] = useState<MilestoneProposal[]>([]);
  const [left, setLeft] = useState<Set<string>>(new Set());
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const load = useCallback(() => { fieldPlanner.milestoneProposals(departmentId).then(setList, () => setList([])); }, [departmentId]);
  useEffect(load, [load]);

  async function answer(p: MilestoneProposal, move: boolean) {
    setBusy(true);
    setError(null);
    try {
      await fieldPlanner.applyMilestone(departmentId, p.projectId, p.milestone, move ? p.positions.filter((x) => !left.has(x.assignmentId)).map((x) => x.assignmentId) : []);
      if (move) onMoved();
    } catch (e) {
      setError(e instanceof ApiError ? e.code : 'unknown');
    }
    setBusy(false);
    load();
  }

  if (list.length === 0) return null;
  return (
    <>
      {list.map((p) => (
        <section key={`${p.projectId}/${p.milestone}`} className="card stack planner-notice">
          <h2>{m.title(p.project, p.milestone)}</h2>
          <p>{m.text(day(p.from), day(p.to), `${p.days > 0 ? '+' : ''}${p.days}`)}</p>
          <ul className="planner-tasks">
            {p.positions.map((x) => (
              <li key={x.assignmentId}>
                <label className="check">
                  <input type="checkbox" checked={!left.has(x.assignmentId)}
                    onChange={(e) => setLeft((s) => { const next = new Set(s); if (e.target.checked) next.delete(x.assignmentId); else next.add(x.assignmentId); return next; })} />
                  <span>
                    <strong>{x.person ?? m.openPosition}{x.code ? ` · ${x.code}` : ''}</strong>
                    <span className="muted">{m.fromTo(`${day(x.firstDay)} – ${day(x.lastDay)}`, `${day(x.newFirstDay)} – ${day(x.newLastDay)}`)}</span>
                  </span>
                </label>
              </li>
            ))}
          </ul>
          {error && <p className="alert alert-bad" role="alert">{errorText(t, error)}</p>}
          <div className="row">
            <button type="button" className="btn btn-primary" disabled={busy || p.positions.every((x) => left.has(x.assignmentId))} onClick={() => void answer(p, true)}>{m.move}</button>
            <button type="button" className="btn btn-ghost" disabled={busy} onClick={() => void answer(p, false)}>{m.leave}</button>
          </div>
        </section>
      ))}
    </>
  );
}
