/**
 * Field Planner, the staff planning of the departments (docs/field-planner.md). Its calls stand
 * apart from the rest of the client, as the module stands apart on the server.
 */
import { request, upload } from './http';
import type { Milestone, ProjectStatus } from './projects';

export interface PlannerDepartmentRef {
  id: string;
  name: string;
}

/** What the signed-in person is in Field Planner; the entry and the pages are shown from it. */
export interface PlannerAccess {
  /** The installation has Field Planner (setting `FieldPlanner__Enabled`). */
  enabled: boolean;
  /** The person may open it. */
  open: boolean;
  /** The person switches it on for departments (master admins). */
  activate: boolean;
  /** Departments the person plans. */
  leadOf: PlannerDepartmentRef[];
  /** Departments whose team the person is in. */
  memberOf: PlannerDepartmentRef[];
  /** The person reads the utilisation plans. */
  utilisation: boolean;
  /** The person reads the project register. */
  projects: boolean;
  /** The person enters projects into the register. */
  enterProjects: boolean;
  /** Departments whose "Admin" page a lead gave the person, a team member; not the ones they lead. */
  adminOf: PlannerDepartmentRef[];
}

/** A project of the register as Field Planner lists it. */
export interface PlannerProject {
  id: string;
  /** The project number with the letters of the company in front, e.g. "BR01-2966117". */
  code: string;
  name: string;
  customer: string | null;
  site: string | null;
  customerInitials: string | null;
  /** What the bars of the schedule show: the customer's initials and the last two digits of the project number. */
  shortCode: string;
  status: ProjectStatus;
  /** The rest of the app uses the project; its data is edited there. */
  inUse: boolean;
  milestones: Milestone[];
  /** The project number has the form the WBS elements need. */
  numberFits: boolean;
}

export interface PlannerProjectList {
  items: PlannerProject[];
  /** The milestones the installation offers (Admin > Standards). */
  standardMilestones: string[];
  canEnter: boolean;
}

export interface PlannerProjectInput {
  code: string;
  name: string;
  customer: string;
  site: string;
  customerInitials: string;
  milestones: Milestone[];
}

/** A project that stands in the register only, offered for take-over under Admin > Projects > New project. */
export interface RegisterProject {
  id: string;
  code: string;
  name: string;
  customer: string | null;
  site: string | null;
  customerInitials: string | null;
  milestones: Milestone[];
}

/** Whether a planned person can sign in: an account, an invitation not accepted yet, or no account at all. */
export type PersonAccess = 'None' | 'Invited' | 'Account';

/** A member of the team of a department as its lead sees them. */
export interface TeamMember {
  id: string;
  personId: string;
  userId: string | null;
  name: string;
  company: string | null;
  email: string | null;
  /** Counts as a head of the department; externals are listed apart. */
  internal: boolean;
  access: PersonAccess;
  /** Function of the function code, e.g. "COM"; empty until the lead sets it. */
  function: string;
  /** Field of the function code, e.g. "ME". */
  field: string;
  /** The plants of the function code: names of standard trades. */
  trades: string[];
  /** The whole function code as people read it: "COM:ME:Oven EC, Oven TC". */
  code: string;
  roleLabel: string;
  /** The lead gave this member the "Admin" page of the department. */
  admin: boolean;
}

export interface CostCenter {
  id: string;
  number: string;
  name: string;
  shortCode: string;
}

export interface PlannerSettings {
  /** 5, 6 or 7. */
  workingDaysPerWeek: number;
}

export interface Team {
  departmentId: string;
  departmentName: string;
  /** Internal people first, then the externals, each by name. */
  members: TeamMember[];
  costCenters: CostCenter[];
  settings: PlannerSettings;
  /** The person keeps the cost centers and settings of this department; otherwise read only. */
  canEdit: boolean;
  /** The person plans this department: adds, changes and removes team members. */
  canEditTeam: boolean;
}

/** Somebody a lead can add to the team. */
export interface PersonCandidate {
  /** The entry of the list of planned people; null for an account that is not planned yet. */
  personId: string | null;
  userId: string | null;
  name: string;
  company: string | null;
  internal: boolean;
  access: PersonAccess;
  /** Names of the departments whose teams the person is in already. */
  teams: string[];
}

export interface TeamMemberInput {
  personId?: string | null;
  userId?: string | null;
  /** Only for a person without access. */
  name?: string;
  company?: string;
  internal?: boolean;
  function: string;
  field: string;
  trades: string[];
  roleLabel: string;
  /** Gives or takes the "Admin" page of the department; left out, it stays as it is. Only for somebody who can sign in. */
  admin?: boolean;
}

export interface CodeEntry {
  code: string;
  name: string;
  /** Heading the entry is listed under where a list is long (WBS accounts). */
  group?: string | null;
}

export interface PlannerCodes {
  functions: CodeEntry[];
  fields: CodeEntry[];
  wbsAccounts: CodeEntry[];
  /** The standard trades a function code names as plants. */
  trades: { name: string; category: string }[];
  canEdit: boolean;
  /** The plant suffixes a WBS element can end with; a fixed list. */
  plantSuffixes: CodeEntry[];
}

/**
 * A project number as the staff planning writes it: the letters of the company, then type,
 * division, hyphen and SAP number ("BR01-2966117"). The letters may be missing.
 */
export function projectNumberFits(code: string): boolean {
  return /^(?:[A-Z]{2,3})?[0-9A-Z][0-9]-[0-9]{5,10}$/.test(code.trim().toUpperCase());
}

/** The two parts a project number is typed in: the letters of the company and the number (`ProjectCodes.Prefix` on the server). */
export function splitProjectCode(code: string): { company: string; number: string } {
  const hyphen = code.indexOf('-');
  const company = (hyphen === 4 || hyphen === 5) && /^[A-Za-z]+[0-9A-Za-z][0-9]$/.test(code.slice(0, hyphen)) ? code.slice(0, hyphen - 2) : '';
  return { company, number: code.slice(company.length) };
}

/** The company letters a project number starts with unless somebody types others (Franz, 2026-12-07). */
export const DEFAULT_PROJECT_COMPANY = 'BR';

/**
 * The two parts as the forms open them: a number without letters gets the default letters as a
 * real value, not as a grey hint that looks filled in (Franz, 2026-12-07). They can be changed or cleared.
 */
export function projectCodeParts(code: string): { company: string; number: string } {
  const parts = splitProjectCode(code);
  return parts.company ? parts : { ...parts, company: DEFAULT_PROJECT_COMPANY };
}

/** The short name the schedule shows, as the server builds it (`ProjectCodes.Short`). */
export function projectShortCode(code: string, initials: string, customer: string): string {
  const letters = initials.trim() || (customer.match(/\p{L}/gu) ?? []).slice(0, 2).join('').toUpperCase();
  if (!letters) return code.trim();
  return letters + splitProjectCode(code.trim()).number.replace(/[^0-9]/g, '').slice(-2);
}

/** A department as the master admin sees it in the set-up, in tree order. */
export interface PlannerDepartment {
  id: string;
  name: string;
  path: string | null;
  depth: number;
  /** Names of its heads; they plan the department once it is switched on. */
  heads: string[];
  active: boolean;
}

/** Work, the two absences, and days in the office, which the person may enter for themselves. */
export type AssignmentKind = 'Work' | 'Vacation' | 'Training' | 'Office';

/** A line of the schedule: a member of the team. */
export interface SchedulePerson {
  personId: string;
  memberId: string;
  name: string;
  company: string | null;
  internal: boolean;
  function: string;
  field: string;
  trades: string[];
  code: string;
  roleLabel: string;
  /** The line of the signed-in person. */
  self: boolean;
}

/** A bar of the schedule. Days are ISO dates (2027-03-01). */
export interface PlannedAssignment {
  id: string;
  /** Null on a position nobody is on yet. */
  personId: string | null;
  kind: AssignmentKind;
  projectId: string | null;
  wbsElementId: string | null;
  costCenterId: string | null;
  /** Short code of the project or cost center; empty for vacation and training. */
  label: string;
  function: string;
  field: string;
  trades: string[];
  code: string;
  firstDay: string;
  lastDay: string;
  daysPerWeek: number;
  note: string;
  /** Belongs to the plan of the department shown; otherwise another department planned the person. */
  own: boolean;
  department: string | null;
  overbooked: boolean;
  /** The signed-in person is planned here: they may move it and enter the travel data. */
  mine: boolean;
  /** The team member moved it and the lead has not opened it since (leads only). */
  changed: boolean;
  /** Travel data is expected and not complete; null where none is needed or the person may not read it. */
  travelMissing: boolean | null;
  /** The stays on site that have both days: the bar is drawn split into them. Null as `travelMissing`. */
  stays: { firstDay: string; lastDay: string }[] | null;
}

export type TravelMeans = 'Car' | 'Flight' | 'PublicTransport';

/** One stay on site within an assignment: arrival, departure and where the person stays in between. */
export interface Stay {
  accommodationName: string;
  accommodationPlace: string;
  arrivalDay: string | null;
  arrivalMeans: TravelMeans | null;
  departureDay: string | null;
  departureMeans: TravelMeans | null;
  hoursOut: number | null;
  hoursBack: number | null;
}

export interface AssignmentChange {
  by: string;
  at: string;
  firstDayBefore: string;
  lastDayBefore: string;
  firstDayAfter: string;
  lastDayAfter: string;
  seen: boolean;
}

/** What belongs to one assignment besides the bar; what the person may do is decided by the server. */
export interface AssignmentDetail {
  id: string;
  /** The travel data, one entry per stay on site in the order of the days. */
  stays: (Stay & { complete: boolean })[];
  travelNeeded: boolean;
  readsTravel: boolean;
  canEditTravel: boolean;
  canMove: boolean;
  changes: AssignmentChange[];
}

export interface CalendarFeed {
  active: boolean;
  createdAt: string | null;
  /** Only right after it was created: the address without the host. */
  path: string | null;
}

export interface ScheduleProject {
  id: string;
  code: string;
  shortCode: string;
  name: string;
  customer: string | null;
  site: string | null;
  milestones: { name: string; date: string | null }[];
  /** Which of the eight colours of the schedule the bars of the project have (0 to 7). */
  colour: number;
  /** The rest of the app uses the project: its drawings and project information can be opened there. */
  inUse: boolean;
}

export interface WbsElement {
  id: string;
  projectId: string;
  account: string;
  plantSuffix: string;
  code: string;
  /** The name of the trade the plant suffix stands for (820: Oven); empty without one. */
  plantName: string;
}

export interface Schedule {
  departmentId: string;
  departmentName: string;
  from: string;
  to: string;
  people: SchedulePerson[];
  assignments: PlannedAssignment[];
  projects: ScheduleProject[];
  wbsElements: WbsElement[];
  costCenters: CostCenter[];
  settings: PlannerSettings;
  canEdit: boolean;
  /** The whole team; false for an external, who gets the own line only. */
  whole: boolean;
}

export interface AssignmentInput {
  personId: string | null;
  kind: AssignmentKind;
  projectId: string | null;
  wbsElementId: string | null;
  costCenterId: string | null;
  function: string;
  field: string;
  trades: string[];
  firstDay: string;
  lastDay: string;
  daysPerWeek: number | null;
  note: string;
}

/** One week of a utilisation plan, in days. */
export interface UtilisationWeek {
  /** The Monday. */
  week: string;
  internal: number;
  external: number;
  open: number;
  /** Demand against the internal heads times five days; null without internal people. */
  percent: number | null;
}

export interface DepartmentUtilisation {
  departmentId: string;
  name: string;
  internalHeads: number;
  externalHeads: number;
  weeks: UtilisationWeek[];
  own: boolean;
}

export interface Utilisation {
  from: string;
  weeks: number;
  departments: DepartmentUtilisation[];
}

export type TaskAnchor = 'FirstDay' | 'LastDay';

export interface StandardTask {
  id: string;
  title: string;
  phase: string;
  anchor: TaskAnchor;
  /** Days from the anchor to the due day; negative is before. */
  offsetDays: number;
  preselected: boolean;
  /** Given once for the whole project instead of to every person planned into it. */
  forProject: boolean;
}

export type StandardTaskInput = Omit<StandardTask, 'id'>;

export interface StandardTasks {
  tasks: StandardTask[];
  canEdit: boolean;
}

export interface TaskSelection {
  projectId: string;
  standardTaskIds: string[];
  /** The lead chose for this project; otherwise these are the pre-selected tasks. */
  chosen: boolean;
}

export interface PlannerTask {
  id: string;
  departmentId: string;
  personId: string;
  person: string;
  projectId: string | null;
  project: string | null;
  title: string;
  phase: string;
  dueDay: string | null;
  done: boolean;
  standard: boolean;
  /** How many documents and pictures are attached. */
  files: number;
  /** A task of the whole project that can be handed over; otherwise the person's own. */
  forProject: boolean;
  /** The rest of the app uses the project: its drawings and project information can be opened there. */
  projectInUse: boolean;
  /** Function, field and plants of the position the task belongs to; empty without one. */
  role: string;
}

/** A document or picture of a planning task. `url` is short-lived; open the task again for a fresh one. */
export interface TaskFile {
  id: string;
  fileName: string | null;
  contentType: string;
  sizeBytes: number;
  isImage: boolean;
  uploadedBy: string;
  uploadedAt: string;
  url: string;
  canRemove: boolean;
}

/** One planning task opened; what the person may do is decided by the server. */
export interface PlannerTaskDetail {
  task: PlannerTask;
  note: string;
  createdBy: string;
  createdAt: string;
  doneAt: string | null;
  files: TaskFile[];
  /** A lead of the department: title, due day, note, removing. */
  canEdit: boolean;
  /** The person whose task it is, or a lead: ticking and attaching. */
  canTick: boolean;
  /** For a task of the whole project, to whoever may hand it over: the others of the team who can sign in. */
  handOverTo: { id: string; name: string }[] | null;
}

/** An open OpTasks task of the person, shown read-only next to the planning tasks and opened in OpTasks. */
export interface OpenItem {
  id: string;
  /** Template prefix and number, e.g. "PP-12". */
  label: string;
  subject: string;
  deadline: string | null;
  overdue: boolean;
  projectNumber: string | null;
  /** The task in OpTasks. */
  link: string;
}

/** Only web addresses are opened; anything else from the answer is ignored. */
export const safeLink = (link: string): string | undefined => (/^https?:\/\//i.test(link) ? link : undefined);

export interface MyPlannerTasks {
  tasks: PlannerTask[];
  openItems: OpenItem[];
}

export type UpdateKind = 'Planned' | 'Changed' | 'Removed';

/** A notice for the signed-in person: a lead planned them, changed or removed their assignment. */
export interface PlanUpdate {
  id: string;
  what: UpdateKind;
  kind: AssignmentKind;
  label: string;
  firstDay: string;
  lastDay: string;
  firstDayBefore: string | null;
  lastDayBefore: string | null;
  at: string;
  by: string;
  departmentId: string;
  department: string;
  read: boolean;
}

export interface PlanUpdates {
  unread: number;
  items: PlanUpdate[];
}

export type ScheduleView = 'me' | 'team' | 'myProjects' | 'byProject';
export type ScheduleZoom = 'week' | 'month' | 'quarter';

/** How a person arranged Field Planner for themselves; everything left out is the standard. */
export interface PersonalView {
  tiles?: string[] | null;
  hidden?: string[] | null;
  view?: ScheduleView | null;
  zoom?: ScheduleZoom | null;
  department?: string | null;
  filter?: string | null;
  /** Per department the planned people in the order the lead put their lines. */
  lines?: Record<string, string[]> | null;
  /** How wide a tile of the start page is: 1, 2 columns or 3 for the whole width. */
  widths?: Record<string, number> | null;
}

export interface ShiftedPosition {
  assignmentId: string;
  personId: string | null;
  person: string | null;
  code: string;
  firstDay: string;
  lastDay: string;
  newFirstDay: string;
  newLastDay: string;
}

/** A milestone of a project moved since the department planned with it. */
export interface MilestoneProposal {
  projectId: string;
  project: string;
  milestone: string;
  from: string;
  to: string;
  days: number;
  positions: ShiftedPosition[];
}

export const NO_PLANNER: PlannerAccess = { enabled: false, open: false, activate: false, leadOf: [], memberOf: [], utilisation: false, projects: false, enterProjects: false, adminOf: [] };

/** The server's answer with every list present: a missing or null list is empty, a missing flag false. */
export function completeAccess(answer: Partial<PlannerAccess> | null): PlannerAccess {
  const a = answer ?? {};
  return { ...NO_PLANNER, ...a, leadOf: a.leadOf ?? [], memberOf: a.memberOf ?? [], adminOf: a.adminOf ?? [] };
}

export const FIELD_PLANNER_PATH = '/fieldplanner';
export const FIELD_PLANNER_SETUP_PATH = '/fieldplanner/setup';
/**
 * "Admin" of Team Planner is split like the Admin area of the rest of the app (Franz, 2026-12-03):
 * two areas in the left menu, each list a page of its own below its area.
 */
export const PLANNER_ADMIN_PARTS = {
  department: ['tasks', 'costCenters', 'department'],
  master: ['departments', 'codes', 'wbs', 'plants', 'trainings'],
} as const;
export type PlannerAdminArea = keyof typeof PLANNER_ADMIN_PARTS;
export type PlannerAdminPart = typeof PLANNER_ADMIN_PARTS[PlannerAdminArea][number];
const PLANNER_ADMIN_SLUGS: Record<PlannerAdminPart, string> = {
  tasks: 'tasks', costCenters: 'cost-centers', department: 'settings', departments: 'departments', codes: 'codes', wbs: 'wbs', plants: 'plants', trainings: 'trainings',
};
export const plannerAdminAreaPath = (area: PlannerAdminArea) => `${FIELD_PLANNER_SETUP_PATH}/${area}`;
export const plannerAdminPartPath = (area: PlannerAdminArea, part: PlannerAdminPart) => `${plannerAdminAreaPath(area)}/${PLANNER_ADMIN_SLUGS[part]}`;
/** The areas of "Admin" a person gets: the department area for leads, the people a lead gave it to and master admins (who read), the master area for master admins. */
export function plannerAdminAreas(access: Pick<PlannerAccess, 'leadOf' | 'adminOf' | 'activate'>): PlannerAdminArea[] {
  return [
    ...(access.leadOf.length > 0 || access.adminOf.length > 0 || access.activate ? ['department' as const] : []),
    ...(access.activate ? ['master' as const] : []),
  ];
}
/** The area and list an address of "Admin" names; the area alone when the address stops there. */
export function plannerAdminPlace(path: string): { area: PlannerAdminArea; part?: PlannerAdminPart } | null {
  const [area, slug, more] = path.startsWith(`${FIELD_PLANNER_SETUP_PATH}/`) ? path.slice(FIELD_PLANNER_SETUP_PATH.length + 1).split('/') : [];
  if ((area !== 'department' && area !== 'master') || more !== undefined) return null;
  if (slug === undefined) return { area };
  const part = (PLANNER_ADMIN_PARTS[area] as readonly PlannerAdminPart[]).find((p) => PLANNER_ADMIN_SLUGS[p] === slug);
  return part ? { area, part } : null;
}
export const FIELD_PLANNER_PROJECTS_PATH = '/fieldplanner/projects';
export const FIELD_PLANNER_TEAM_PATH = '/fieldplanner/team';
export const FIELD_PLANNER_SCHEDULE_PATH = '/fieldplanner/schedule';
export const FIELD_PLANNER_UTILISATION_PATH = '/fieldplanner/utilisation';
export const FIELD_PLANNER_TASKS_PATH = '/fieldplanner/tasks';

export const fieldPlanner = {
  // A list the server leaves out counts as empty: "adminOf" came as null for everybody who cannot
  // open Team Planner, and the app went white (2026-12-04).
  access: () => request<Partial<PlannerAccess>>('GET', '/api/fieldplanner/access').then(completeAccess),
  departments: () => request<PlannerDepartment[]>('GET', '/api/fieldplanner/departments'),
  setActive: (id: string, active: boolean) => request<{ id: string }>('PUT', `/api/fieldplanner/departments/${id}`, { active }),
  projects: () => request<PlannerProjectList>('GET', '/api/fieldplanner/projects'),
  enterProject: (input: PlannerProjectInput) => request<PlannerProject>('POST', '/api/fieldplanner/projects', input),
  changeProject: (id: string, input: PlannerProjectInput) => request<PlannerProject>('PUT', `/api/fieldplanner/projects/${id}`, input),
  codes: () => request<PlannerCodes>('GET', '/api/fieldplanner/codes'),
  setCodes: (input: Pick<PlannerCodes, 'functions' | 'fields' | 'wbsAccounts'>) => request<PlannerCodes>('PUT', '/api/fieldplanner/codes', input),
  /** Whom a lead can add: planned people and accounts, searched by name, email or company. */
  people: (q: string) => request<PersonCandidate[]>('GET', `/api/fieldplanner/people?q=${encodeURIComponent(q)}`),
  mergePeople: (fromId: string, intoId: string) => request<{ id: string }>('POST', `/api/fieldplanner/people/${fromId}/merge`, { intoId }),
  team: (departmentId: string) => request<Team>('GET', `/api/fieldplanner/departments/${departmentId}/team`),
  addMember: (departmentId: string, input: TeamMemberInput) => request<TeamMember>('POST', `/api/fieldplanner/departments/${departmentId}/team`, input),
  changeMember: (departmentId: string, memberId: string, input: TeamMemberInput) =>
    request<TeamMember>('PUT', `/api/fieldplanner/departments/${departmentId}/team/${memberId}`, input),
  removeMember: (departmentId: string, memberId: string) => request<void>('DELETE', `/api/fieldplanner/departments/${departmentId}/team/${memberId}`),
  /** Links an entry without access to the OpTasks account with this email. */
  inviteMember: (departmentId: string, memberId: string, input: { email: string }) =>
    request<TeamMember>('POST', `/api/fieldplanner/departments/${departmentId}/team/${memberId}/invite`, input),
  setSettings: (departmentId: string, input: PlannerSettings) => request<PlannerSettings>('PUT', `/api/fieldplanner/departments/${departmentId}/settings`, input),
  addCostCenter: (departmentId: string, input: Omit<CostCenter, 'id'>) => request<CostCenter>('POST', `/api/fieldplanner/departments/${departmentId}/cost-centers`, input),
  changeCostCenter: (departmentId: string, id: string, input: Omit<CostCenter, 'id'>) =>
    request<CostCenter>('PUT', `/api/fieldplanner/departments/${departmentId}/cost-centers/${id}`, input),
  removeCostCenter: (departmentId: string, id: string) => request<void>('DELETE', `/api/fieldplanner/departments/${departmentId}/cost-centers/${id}`),
  schedule: (departmentId: string, from: string, to: string) =>
    request<Schedule>('GET', `/api/fieldplanner/departments/${departmentId}/schedule?from=${from}&to=${to}`),
  addAssignment: (departmentId: string, input: AssignmentInput) => request<{ id: string }>('POST', `/api/fieldplanner/departments/${departmentId}/assignments`, input),
  changeAssignment: (departmentId: string, id: string, input: AssignmentInput) =>
    request<{ id: string }>('PUT', `/api/fieldplanner/departments/${departmentId}/assignments/${id}`, input),
  removeAssignment: (departmentId: string, id: string) => request<void>('DELETE', `/api/fieldplanner/departments/${departmentId}/assignments/${id}`),
  assignment: (departmentId: string, id: string) => request<AssignmentDetail>('GET', `/api/fieldplanner/departments/${departmentId}/assignments/${id}`),
  /** The team member moves or shortens the own assignment. */
  moveOwn: (departmentId: string, id: string, firstDay: string, lastDay: string) =>
    request<{ id: string }>('PUT', `/api/fieldplanner/departments/${departmentId}/assignments/${id}/days`, { firstDay, lastDay }),
  /** The signed-in person enters the days they come to the office, and takes them out again. */
  addOffice: (departmentId: string, firstDay: string, lastDay: string) =>
    request<{ id: string }>('POST', `/api/fieldplanner/departments/${departmentId}/office-days`, { firstDay, lastDay }),
  removeOffice: (departmentId: string, id: string) => request<void>('DELETE', `/api/fieldplanner/departments/${departmentId}/office-days/${id}`),
  /** Every stay of the assignment; what is sent replaces what was there. */
  setStays: (departmentId: string, id: string, stays: Stay[]) =>
    request<(Stay & { complete: boolean })[]>('PUT', `/api/fieldplanner/departments/${departmentId}/assignments/${id}/stays`, { stays }),
  seen: (departmentId: string, id: string) => request<void>('POST', `/api/fieldplanner/departments/${departmentId}/assignments/${id}/seen`),
  calendar: () => request<CalendarFeed>('GET', '/api/fieldplanner/calendar'),
  newCalendar: () => request<CalendarFeed>('POST', '/api/fieldplanner/calendar'),
  revokeCalendar: () => request<void>('DELETE', '/api/fieldplanner/calendar'),
  myTasks: () => request<MyPlannerTasks>('GET', '/api/fieldplanner/tasks/mine'),
  setTaskDone: (id: string, done: boolean) => request<{ id: string }>('PUT', `/api/fieldplanner/tasks/${id}/done`, { done }),
  /** The open tasks of a department and what was ticked lately; for one project or one person all of them. */
  tasks: (departmentId: string, of: { projectId?: string; personId?: string } = {}) =>
    request<PlannerTask[]>('GET', `/api/fieldplanner/departments/${departmentId}/tasks?${new URLSearchParams(Object.entries(of).filter((e): e is [string, string] => !!e[1]))}`),
  task: (id: string) => request<PlannerTaskDetail>('GET', `/api/fieldplanner/tasks/${id}`),
  changeTask: (id: string, input: { title: string; dueDay: string | null; note: string }) => request<{ id: string }>('PUT', `/api/fieldplanner/tasks/${id}`, input),
  /** Attaches a picture or document (the file as it is; shrink a photo first with `prepareAttachment`). */
  attachTaskFile: (id: string, file: Blob, fileName: string) =>
    upload<{ id: string }>(`/api/fieldplanner/tasks/${id}/files?${new URLSearchParams({ fileName })}`, file, undefined, 'application/octet-stream'),
  removeTaskFile: (id: string, fileId: string) => request<void>('DELETE', `/api/fieldplanner/tasks/${id}/files/${fileId}`),
  addTask: (departmentId: string, input: { personId: string; title: string; dueDay: string | null; projectId: string | null; standardTaskId?: string; note?: string; forProject?: boolean }) =>
    request<{ id: string }>('POST', `/api/fieldplanner/departments/${departmentId}/tasks`, input),
  handOverTask: (id: string, personId: string) => request<{ id: string }>('PUT', `/api/fieldplanner/tasks/${id}/person`, { personId }),
  removeTask: (departmentId: string, id: string) => request<void>('DELETE', `/api/fieldplanner/departments/${departmentId}/tasks/${id}`),
  standardTasks: (departmentId: string) => request<StandardTasks>('GET', `/api/fieldplanner/departments/${departmentId}/standard-tasks`),
  putStandardTask: (departmentId: string, id: string | null, input: StandardTaskInput) =>
    request<StandardTask>(id ? 'PUT' : 'POST', `/api/fieldplanner/departments/${departmentId}/standard-tasks${id ? `/${id}` : ''}`, input),
  removeStandardTask: (departmentId: string, id: string) => request<void>('DELETE', `/api/fieldplanner/departments/${departmentId}/standard-tasks/${id}`),
  taskSelection: (departmentId: string, projectId: string) =>
    request<TaskSelection>('GET', `/api/fieldplanner/departments/${departmentId}/projects/${projectId}/task-selection`),
  setTaskSelection: (departmentId: string, projectId: string, standardTaskIds: string[]) =>
    request<TaskSelection>('PUT', `/api/fieldplanner/departments/${departmentId}/projects/${projectId}/task-selection`, { standardTaskIds }),
  utilisation: (from: string, weeks: number) => request<Utilisation>('GET', `/api/fieldplanner/utilisation?from=${from}&weeks=${weeks}`),
  wbs: (projectId: string) => request<WbsElement[]>('GET', `/api/fieldplanner/projects/${projectId}/wbs`),
  addWbs: (projectId: string, account: string, plantSuffix: string) => request<WbsElement>('POST', `/api/fieldplanner/projects/${projectId}/wbs`, { account, plantSuffix }),
  updates: () => request<PlanUpdates>('GET', '/api/fieldplanner/updates'),
  readUpdates: () => request<void>('POST', '/api/fieldplanner/updates/read'),
  view: () => request<PersonalView>('GET', '/api/fieldplanner/view'),
  setView: (view: PersonalView) => request<PersonalView>('PUT', '/api/fieldplanner/view', view),
  resetView: () => request<PersonalView>('DELETE', '/api/fieldplanner/view'),
  milestoneProposals: (departmentId: string) => request<MilestoneProposal[]>('GET', `/api/fieldplanner/departments/${departmentId}/milestone-proposals`),
  applyMilestone: (departmentId: string, projectId: string, milestone: string, assignmentIds: string[]) =>
    request<{ moved: number }>('POST', `/api/fieldplanner/departments/${departmentId}/milestone-proposals`, { projectId, milestone, assignmentIds }),
  /** Addresses of the Excel downloads of a department (leads). */
  scheduleWorkbook: (departmentId: string, from: string) => `/api/fieldplanner/departments/${departmentId}/schedule.xlsx?from=${from}`,
  utilisationWorkbook: (departmentId: string) => `/api/fieldplanner/departments/${departmentId}/utilisation.xlsx`,
};

let enabled: Promise<boolean> | null = null;
/**
 * Whether this installation has Field Planner; asked once. Forms of the rest of the app show the
 * field the staff planning needs (customer's initials) only then.
 */
export function plannerEnabled(): Promise<boolean> {
  enabled ??= fieldPlanner.access().then((a) => a.enabled, () => false);
  return enabled;
}
