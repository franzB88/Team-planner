/**
 * The milestones of a project with their dates (Franz, 2026-12-02: "SOC, SOI, SOPP, SOP, FAC,
 * configurable in the standards, selectable when the project is created, and more can be added").
 * Every milestone the installation offers is a line to tick, with its date next to it; a milestone
 * for this project only is typed in below. Used when a project is created and in its details.
 */
import { useState } from 'react';
import { MILESTONE_MAX, sameMilestone, withMilestone, type Milestone } from '../../lib/api';
import { useLanguage, useT } from '../../i18n';

/**
 * The names shown as lines: the ones the installation offers in their order, then the project's
 * own ones in the order they were added. Each once (ignoring case), in the spelling met first.
 */
export function milestoneLines(offered: string[], chosen: Milestone[]): string[] {
  const lines: string[] = [];
  for (const name of [...offered, ...chosen.map((m) => m.name)])
    if (name.trim() && !lines.some((l) => sameMilestone(l, name))) lines.push(name.trim());
  return lines;
}

/** The chosen milestones in the order of the lines, so the list stays in the order of the standards. */
export function inLineOrder(lines: string[], chosen: Milestone[]): Milestone[] {
  return lines.flatMap((name) => chosen.filter((m) => sameMilestone(m.name, name)).slice(0, 1));
}

/** A date of a milestone ("2027-03-01") in the reader's language, without converting time zones. */
export function milestoneDate(date: string, language: string): string {
  const [y, m, d] = date.split('-').map(Number);
  return new Date(y!, (m ?? 1) - 1, d ?? 1).toLocaleDateString(language, { day: '2-digit', month: '2-digit', year: 'numeric' });
}

/** Lines to tick, each with a date, and a field for a milestone of this project only. */
export function MilestoneFields({ offered, value, onChange, disabled = false }: {
  offered: string[];
  value: Milestone[];
  onChange: (next: Milestone[]) => void;
  disabled?: boolean;
}) {
  const t = useT();
  const [typed, setTyped] = useState('');
  // A milestone typed in stays a line when it is unticked again, until the page is left.
  const [own, setOwn] = useState<string[]>([]);
  const lines = milestoneLines([...offered, ...own], value);
  const chosen = (name: string) => value.find((m) => sameMilestone(m.name, name));
  const put = (next: Milestone[]) => onChange(inLineOrder(milestoneLines([...offered, ...own], next), next));

  function add() {
    const name = typed.trim();
    if (!name) return;
    const known = lines.find((l) => sameMilestone(l, name));
    if (!known) setOwn((list) => [...list, name]);
    onChange(inLineOrder(milestoneLines([...offered, ...own, name], value), withMilestone(value, known ?? name)));
    setTyped('');
  }

  return (
    <div className="stack">
      {lines.length > 0 && (
        <ul className="plain-list milestone-list">
          {lines.map((name) => {
            const m = chosen(name);
            return (
              <li key={name} className="row">
                <label className="check grow">
                  <input type="checkbox" checked={!!m} disabled={disabled}
                    onChange={(e) => put(e.target.checked ? withMilestone(value, name) : value.filter((x) => !sameMilestone(x.name, name)))} />
                  {' '}{name}
                </label>
                {/* A date typed into a line that is not ticked yet ticks it (UX review 2026-12-07). */}
                <input type="date" value={m?.date ?? ''} disabled={disabled} aria-label={`${t.milestones.date}: ${name}`}
                  onChange={(e) => put(m ? value.map((x) => (sameMilestone(x.name, name) ? { ...x, date: e.target.value || null } : x)) : withMilestone(value, name, e.target.value || null))} />
              </li>
            );
          })}
        </ul>
      )}
      {!disabled && (
        <div className="row">
          <input className="choice-new" maxLength={MILESTONE_MAX} value={typed} placeholder={t.milestones.newOwn} aria-label={t.milestones.newOwn}
            onChange={(e) => setTyped(e.target.value)} onKeyDown={(e) => { if (e.key === 'Enter') { e.preventDefault(); add(); } }} />
          <button type="button" className="btn btn-ghost" disabled={!typed.trim()} onClick={add}>{t.milestones.add}</button>
        </div>
      )}
    </div>
  );
}

/** The milestones of a project for reading: name and date, "no date yet" while it has none. */
export function MilestoneList({ milestones }: { milestones: Milestone[] }) {
  const t = useT();
  const language = useLanguage();
  if (milestones.length === 0) return <p className="muted">{t.milestones.none}</p>;
  return (
    <ul className="plain-list milestone-list">
      {milestones.map((m) => (
        <li key={m.name} className="row">
          <strong className="grow">{m.name}</strong>
          <span className={m.date ? undefined : 'muted'}>{m.date ? milestoneDate(m.date, language) : t.milestones.noDate}</span>
        </li>
      ))}
    </ul>
  );
}
