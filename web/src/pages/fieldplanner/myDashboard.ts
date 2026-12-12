/**
 * What the dashboard of a team member reads out of the schedule (docs/field-planner.md, "Start
 * page"): the own next assignment, the own trips, who is on site at the same time, the own year.
 * Nothing here is stored; it is the plan, counted for one person.
 */
import type { PlannedAssignment, Schedule, ScheduleProject } from '../../lib/api';
import type { NextMilestone } from './dashboard';
import { addDays, dayNumber } from './schedule';

export interface Mine { a: PlannedAssignment; schedule: Schedule }

/** The positions the signed-in person is planned on, each once, the earliest first. */
export function myPositions(schedules: Schedule[]): Mine[] {
  const seen = new Map<string, Mine>();
  for (const schedule of schedules) {
    for (const a of schedule.assignments) {
      // The department that planned the position knows the most about it.
      if (a.mine && (!seen.has(a.id) || a.own)) seen.set(a.id, { a, schedule });
    }
  }
  return [...seen.values()].sort((x, y) => x.a.firstDay.localeCompare(y.a.firstDay) || x.a.id.localeCompare(y.a.id));
}

export const projectOf = (m: Mine): ScheduleProject | undefined => m.schedule.projects.find((x) => x.id === m.a.projectId);

/** Customer, site and name of the project of a position; the short code where there is no project. */
export function placeOf(m: Mine): string {
  const project = projectOf(m);
  return project ? [project.customer, project.site, project.name].filter(Boolean).join(' · ') : m.a.label;
}

export interface NextAssignment extends Mine { running: boolean; days: number }

/**
 * The work the person is on, or the next one ahead. `days` are the days until it starts, or,
 * while it runs, the days until its last day.
 */
export function nextAssignment(mine: Mine[], day: string): NextAssignment | null {
  const next = mine.find((m) => m.a.kind === 'Work' && m.a.lastDay >= day);
  if (!next) return null;
  const running = next.a.firstDay <= day;
  return { ...next, running, days: dayNumber(running ? next.a.lastDay : next.a.firstDay) - dayNumber(day) };
}

export interface Trip { id: string; key: string; day: string; lastDay: string; label: string; place: string; travelMissing: boolean | null }

/** The own journeys to a site in the days from `from`: the first day of every stay, or of the position where no stays are entered. */
export function trips(mine: Mine[], from: string, days = 56): Trip[] {
  const until = addDays(from, days - 1);
  const list: Trip[] = [];
  for (const m of mine) {
    if (m.a.kind !== 'Work') continue;
    const spans = m.a.stays && m.a.stays.length > 0 ? m.a.stays : [m.a];
    for (const s of spans) {
      if (s.firstDay < from || s.firstDay > until) continue;
      const project = projectOf(m);
      list.push({ id: m.a.id, key: `${m.a.id}|${s.firstDay}`, day: s.firstDay, lastDay: s.lastDay, label: m.a.label, place: project?.site || project?.name || m.a.label, travelMissing: m.a.travelMissing });
    }
  }
  return list.sort((a, b) => a.day.localeCompare(b.day));
}

export interface Colleague { personId: string; name: string; code: string; company: string | null; firstDay: string; lastDay: string }

/** Who else is planned on the same project while the person is there, as far as the person can see the plan. */
export function colleagues(schedules: Schedule[], position: PlannedAssignment): Colleague[] {
  if (!position.projectId) return [];
  const found = new Map<string, Colleague>();
  for (const s of schedules) {
    const people = new Map(s.people.map((x) => [x.personId, x]));
    for (const a of s.assignments) {
      if (a.kind !== 'Work' || !a.personId || a.personId === position.personId || a.projectId !== position.projectId) continue;
      if (a.lastDay < position.firstDay || a.firstDay > position.lastDay) continue;
      const who = people.get(a.personId);
      const before = found.get(a.personId);
      if (!who || (before && before.firstDay <= a.firstDay)) continue;
      found.set(a.personId, { personId: a.personId, name: who.name, code: a.code, company: who.company, firstDay: a.firstDay, lastDay: a.lastDay });
    }
  }
  return [...found.values()].sort((a, b) => a.firstDay.localeCompare(b.firstDay) || a.name.localeCompare(b.name));
}

/** The dated milestones ahead of the projects the person is or will be planned on, the nearest first. */
export function myMilestones(mine: Mine[], from: string): NextMilestone[] {
  const projects = new Map<string, ScheduleProject>();
  for (const m of mine) {
    const project = m.a.lastDay >= from ? projectOf(m) : undefined;
    if (project) projects.set(project.id, project);
  }
  return [...projects.values()]
    .flatMap((x) => x.milestones.filter((ms) => ms.date && ms.date >= from).map((ms) => ({ projectId: x.id, project: `${x.shortCode} · ${x.name}`, name: ms.name, date: ms.date!, days: dayNumber(ms.date!) - dayNumber(from) })))
    .sort((a, b) => a.date.localeCompare(b.date) || a.project.localeCompare(b.project));
}

/** The days of a span that count with so many days a week (5 is Monday to Friday), between two days. */
export function countedDays(firstDay: string, lastDay: string, perWeek: number, from: string, to: string): number {
  const first = Math.max(dayNumber(firstDay), dayNumber(from));
  const last = Math.min(dayNumber(lastDay), dayNumber(to));
  let count = 0;
  // 1970-01-01 was a Thursday: 0 is Monday.
  for (let d = first; d <= last; d++) if ((((d + 3) % 7) + 7) % 7 < perWeek) count++;
  return count;
}

export interface MyYear { onSite: number; vacationTaken: number; vacationPlanned: number; training: number; office: number; projects: string[] }

/**
 * The year of the person as the plan has it: days on site (the stays where they are entered),
 * vacation before and from `day`, training, days in the office, and the projects. Only as far as the plan was loaded.
 */
export function myYear(mine: Mine[], year: number, day: string): MyYear {
  const from = `${year}-01-01`;
  const to = `${year}-12-31`;
  const yesterday = addDays(day, -1);
  const result: MyYear = { onSite: 0, vacationTaken: 0, vacationPlanned: 0, training: 0, office: 0, projects: [] };
  for (const { a } of mine) {
    if (a.lastDay < from || a.firstDay > to) continue;
    const count = (first: string, last: string, start = from, end = to) => countedDays(first, last, a.daysPerWeek || 5, start, end);
    if (a.kind === 'Work') {
      for (const s of a.stays && a.stays.length > 0 ? a.stays : [a]) result.onSite += count(s.firstDay, s.lastDay);
      if (a.label && !result.projects.includes(a.label)) result.projects.push(a.label);
    } else if (a.kind === 'Vacation') {
      if (yesterday >= from) result.vacationTaken += count(a.firstDay, a.lastDay, from, yesterday < to ? yesterday : to);
      if (day <= to) result.vacationPlanned += count(a.firstDay, a.lastDay, day > from ? day : from, to);
    } else if (a.kind === 'Training') result.training += count(a.firstDay, a.lastDay);
    else result.office += count(a.firstDay, a.lastDay);
  }
  return result;
}
