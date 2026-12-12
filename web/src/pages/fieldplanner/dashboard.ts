/**
 * What the dashboard of a lead reads out of the schedules of the own departments
 * (docs/field-planner.md, "Start page"): who is on site, who travels, what ends.
 * Nothing here is stored; it is the plan, counted.
 */
import type { PlannedAssignment, Schedule } from '../../lib/api';
import { addDays, dayNumber, travelDue } from './schedule';

interface Span { firstDay: string; lastDay: string }
const covers = (s: Span, day: string) => s.firstDay <= day && s.lastDay >= day;
/** Where stays on site are entered they say when the person is there; otherwise the whole position does. */
const spans = (a: PlannedAssignment): Span[] => (a.stays && a.stays.length > 0 ? a.stays : [a]);

/** The positions the departments planned themselves, each once. */
export function ownPositions(schedules: Schedule[]): PlannedAssignment[] {
  const seen = new Map<string, PlannedAssignment>();
  for (const s of schedules) for (const a of s.assignments) if (a.own && !seen.has(a.id)) seen.set(a.id, a);
  return [...seen.values()];
}

const nameOf = (schedules: Schedule[]) => {
  const names = new Map<string, { name: string; memberId: string }>();
  for (const s of schedules) for (const x of s.people) if (!names.has(x.personId)) names.set(x.personId, { name: x.name, memberId: x.memberId });
  return names;
};
const projectOf = (schedules: Schedule[]) => new Map(schedules.flatMap((s) => s.projects).map((x) => [x.id, x]));

export interface DayNumbers { onSite: number; projects: number; vacation: number; training: number; openPositions: number }

/** The numbers of one day. Open positions count from that day on. */
export function dayNumbers(schedules: Schedule[], day: string): DayNumbers {
  const own = ownPositions(schedules);
  const there = own.filter((a) => a.kind === 'Work' && a.personId && spans(a).some((s) => covers(s, day)));
  const absent = (kind: string) => new Set(own.filter((a) => a.kind === kind && a.personId && covers(a, day)).map((a) => a.personId)).size;
  return {
    onSite: new Set(there.map((a) => a.personId)).size,
    projects: new Set(there.map((a) => a.projectId ?? a.costCenterId)).size,
    vacation: absent('Vacation'),
    training: absent('Training'),
    openPositions: own.filter((a) => a.kind === 'Work' && !a.personId && a.lastDay >= day).length,
  };
}

export interface DayPeople {
  onSite: { name: string; where: string }[];
  absent: { name: string; kind: 'Vacation' | 'Training' }[];
  /** The first position nobody is on yet, counted from that day; null when there is none. */
  firstOpen: string | null;
}

/** Who is behind the numbers of one day: the names the tiles of the dashboard unfold (UX review 2026-12-07). */
export function dayPeople(schedules: Schedule[], day: string): DayPeople {
  const own = ownPositions(schedules);
  const names = nameOf(schedules);
  const projects = projectOf(schedules);
  const byName = <T extends { name: string }>(list: T[]) => list.sort((a, b) => a.name.localeCompare(b.name));
  const onSite = new Map<string, { name: string; where: string }>();
  for (const a of own) {
    if (a.kind !== 'Work' || !a.personId || !spans(a).some((s) => covers(s, day)) || onSite.has(a.personId)) continue;
    const project = a.projectId ? projects.get(a.projectId) : undefined;
    onSite.set(a.personId, { name: names.get(a.personId)?.name ?? '', where: project ? project.name : a.label });
  }
  const absent = new Map<string, { name: string; kind: 'Vacation' | 'Training' }>();
  for (const a of own) {
    if ((a.kind !== 'Vacation' && a.kind !== 'Training') || !a.personId || !covers(a, day) || absent.has(a.personId)) continue;
    absent.set(a.personId, { name: names.get(a.personId)?.name ?? '', kind: a.kind });
  }
  const open = own.filter((a) => a.kind === 'Work' && !a.personId && a.lastDay >= day).sort((a, b) => a.firstDay.localeCompare(b.firstDay));
  return { onSite: byName([...onSite.values()]), absent: byName([...absent.values()]), firstOpen: open[0]?.id ?? null };
}

export interface Movement { day: string; arrives: boolean; project: string; names: string[]; travelMissing: boolean }

/** Who travels to a site and who comes back in the days from `from`: the first and the last day of every stay. */
export function movements(schedules: Schedule[], from: string, days = 14): Movement[] {
  const until = addDays(from, days - 1);
  const names = nameOf(schedules);
  const projects = projectOf(schedules);
  const groups = new Map<string, Movement>();
  for (const a of ownPositions(schedules)) {
    if (a.kind !== 'Work' || !a.personId) continue;
    for (const s of spans(a)) {
      for (const [day, arrives] of [[s.firstDay, true], [s.lastDay, false]] as const) {
        if (day < from || day > until) continue;
        const key = `${day}|${arrives}|${a.projectId ?? a.costCenterId}`;
        const project = a.projectId ? projects.get(a.projectId) : undefined;
        const entry = groups.get(key) ?? { day, arrives, project: project ? `${project.shortCode} · ${project.name}` : a.label, names: [], travelMissing: false };
        const name = names.get(a.personId)?.name ?? '';
        if (name && !entry.names.includes(name)) entry.names.push(name);
        entry.travelMissing = entry.travelMissing || (arrives && a.travelMissing === true);
        groups.set(key, entry);
      }
    }
  }
  return [...groups.values()].sort((a, b) => a.day.localeCompare(b.day) || Number(b.arrives) - Number(a.arrives) || a.project.localeCompare(b.project));
}

export interface NextMilestone { projectId: string; project: string; name: string; date: string; days: number }

/** The dated milestones of the projects of the plan that are still ahead, the nearest first. */
export function nextMilestones(schedules: Schedule[], from: string): NextMilestone[] {
  return [...projectOf(schedules).values()]
    .flatMap((x) => x.milestones.filter((m) => m.date && m.date >= from).map((m) => ({ projectId: x.id, project: `${x.shortCode} · ${x.name}`, name: m.name, date: m.date!, days: dayNumber(m.date!) - dayNumber(from) })))
    .sort((a, b) => a.date.localeCompare(b.date) || a.project.localeCompare(b.project));
}

export interface Ending { id: string; name: string; memberId: string; what: string; lastDay: string }

/** Work that ends in the days from `from` and is not carried on by another position of the person in the same project. */
export function endingSoon(schedules: Schedule[], from: string, days = 14): Ending[] {
  const until = addDays(from, days - 1);
  const names = nameOf(schedules);
  const own = ownPositions(schedules).filter((a) => a.kind === 'Work' && a.personId);
  return own.filter((a) => a.lastDay >= from && a.lastDay <= until
    && !own.some((b) => b.id !== a.id && b.personId === a.personId && (b.projectId ?? b.costCenterId) === (a.projectId ?? a.costCenterId) && b.lastDay > a.lastDay && b.firstDay <= addDays(a.lastDay, 3)))
    .map((a) => ({ id: a.id, name: names.get(a.personId!)?.name ?? '', memberId: names.get(a.personId!)?.memberId ?? '', what: [a.label, a.code].filter(Boolean).join(' · '), lastDay: a.lastDay }))
    .sort((a, b) => a.lastDay.localeCompare(b.lastDay) || a.name.localeCompare(b.name));
}

/** What a lead has to clear up: people planned twice, positions without travel data, positions moved by the team. */
export function toClear(schedules: Schedule[], from: string): { twice: number; travelMissing: number; moved: number } {
  const own = ownPositions(schedules).filter((a) => a.lastDay >= from);
  return {
    twice: new Set(own.filter((a) => a.overbooked && a.personId).map((a) => a.personId)).size,
    travelMissing: own.filter((a) => travelDue(a, from)).length,
    moved: own.filter((a) => a.changed).length,
  };
}
