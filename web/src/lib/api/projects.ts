/** The few OpTasks types Team Planner shows: projects of the register, their milestones, companies. */

export type ProjectStatus = 'Active' | 'Closed';

export interface Milestone {
  name: string;
  date: string | null;
}

/** Longest name of a milestone, as the server allows. */
export const MILESTONE_MAX = 40;

/** True if the two names are the same milestone (ignoring case and spaces around). */
export const sameMilestone = (a: string, b: string) => a.trim().toLowerCase() === b.trim().toLowerCase();

/** The list with a typed milestone added at the end, unless it is empty or already there. */
export function withMilestone(list: Milestone[], typed: string, date: string | null = null): Milestone[] {
  const name = typed.trim();
  return name && !list.some((m) => sameMilestone(m.name, name)) ? [...list, { name, date }] : list;
}

export interface CompanyRow {
  id: string;
  name: string;
  /** DurrWorld: another company of the Dürr group. */
  kind: 'Internal' | 'External' | 'Supplier' | 'DurrWorld';
}
