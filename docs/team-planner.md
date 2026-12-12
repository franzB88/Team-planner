# Team Planner

Staff planning for the departments of Dürr Brasil: who is at which customer when, booked on which
WBS element or cost center, and which tasks they have there. Built as a module of OpTasks
(2026-12-02 to 12-08) and separated into this app on 2026-12-10
([decisions/0001](decisions/0001-separate-app.md)). This document describes the function as built.

**Names.** On the screen and in the documents it is **Team Planner**. In the code the old name
"Field Planner" stays: folder `Planner`, classes `FieldPlanner…`, schema `fieldplanner`, addresses
`/fieldplanner` and `/api/fieldplanner`, setting `FieldPlanner__Enabled`. Nothing in the database
is renamed.

**Sign-in and people.** Team Planner has no accounts and no passwords of its own. People sign in
with Microsoft Entra ID; the email of the sign-in must belong to an active OpTasks account, and
that account is the person in Team Planner (name, company, department, master admin). Who is in
which department, and who heads it, is kept in OpTasks.

## What it does

- **Schedule.** One line per team member with their function code; bars show the project code
  (customer initials + last two digits of the project number); zoom week, month, quarter;
  filters by team, project, WBS element or cost center. Whole days only.
- **Rough plan, then refinement.** The department lead puts assignments on team members (first day,
  last day; no share of the week since 2026-12-03). The team member moves or shortens their own assignment
  freely, without approval and without a notification, and enters their travel data (below). A moved assignment is highlighted for the lead until the lead has opened it once.
- **Travel data.** The team member enters for each assignment (Franz, 2026-12-02): where they
  stay overnight (name and place of the accommodation), the day they arrive and the day they
  leave, and how they travel there and back, each one of car, flight or public transport, with
  the travel time. An assignment whose travel data is missing is marked for the person and the
  lead; it is not blocked. For a person without access the lead enters it.
  An assignment has as many arrivals and departures as the person travels (Franz, 2026-12-03):
  home in between and back again is a second stay. The schedule draws the assignment split into
  its stays; the assignment itself stays one.
  Accommodation and travel data are read only by the person themselves, the other members of
  the team that planned the assignment and its leads (Franz, 2026-12-02). People of other
  departments planned in the same project see the assignment with its first and last day,
  nothing of the travel; an external in a team sees only the own, as everywhere.
- **Overbooking.** Two positions of one person on the same day are shown as a conflict.
- **Absences.** Vacation and training are planned like assignments, as bars of their own kind,
  without project, WBS element or travel data. There are exactly these two kinds (Franz,
  2026-12-02: no sick leave). They count in the overbooking check and in the utilisation.
- **Days in the office** (Franz, 2026-12-03: "one should also be able to enter in the schedule
  when one comes to the office"). A fourth kind of bar, "Office", without project, WBS element
  or travel data. A lead plans it like vacation and training. A team member enters the own
  ones alone: dragging across days of the own line in the schedule adds them at once, the bar is
  moved and stretched like the own work, and the panel has "Remove these office days"
  (`POST` and `DELETE …/office-days`; the server takes only the own person and only this kind).
  No approval, no notice, no mark for the lead. Office days say where somebody is while
  nothing else is planned: they do not count as planned twice and not in the utilisation.
  They are in the calendar feed and in the Excel download.
- **Positions without a person** (Franz, 2026-12-02). In a project the lead plans functions
  first: a position is a function code with first day, last day and days per week, on a
  WBS element or cost center, and nobody on it yet. The lead chooses the person later and can
  change them at any time; the position stays the same. An assignment is a position with a
  person. Open positions count as demand at once. The plant part of a position is one trade or
  several, each chosen from the trade list ("Oven EC" and "Oven TC"); there is no entry for a
  whole group such as all ovens.
- **Utilisation plan, for leads only** (Franz, 2026-12-02). Team members do not see it. A lead
  also reads the utilisation plan of every other department that uses Team Planner (the numbers
  and the chart, not its people or assignments). Every internal team member counts as one head;
  there is no part time.
  - *Per week one number for the whole department*, in percent: the planned days of that week
    (all positions, with or without a person, vacation and training included)
    divided by the number of **internal** team members times five. 100 % is the internal head
    count: with 12 internal people a demand of 12 full weeks is 100 %, of 21 is 175 %; externals
    are not part of the base. Six days for everybody is 120 %. Open positions make it go far above 100 %; that is
    wanted, it shows that people are missing. Shown for internal people and externals apart
    and together.
  - *Chart over the coming year*, one point per week. Two stacked areas from the bottom: the
    internal team members, on top the externals; always the full head count (vacation and
    training do not lower it, they count as utilisation). Three lines over them: the demand
    (all positions), what is planned (positions with a person, vacation and training) and what
    is open (positions without a person). Where the demand runs above the areas, people are
    missing. Below it, on the same weeks, a strip of its own with the percent of each week as a
    bar, a line at 100 % and the weeks above it darker; never a second scale in the chart of
    the people. Pointing at a week shows its numbers (heads, demand, planned, open, percent).
- **By project.** Besides the schedule by person the lead has a view of all projects with only
  the own people, sorted by project: each project a block, below it the own positions and
  people there.
- **The team member chooses the view of the start page** (Franz, 2026-12-02), whichever they
  like better; the choice is remembered: *only me, one line* (all own assignments, vacation and
  training in one line), *the whole internal team* (one line per internal person of the team),
  or *my projects* (one line per project the person has, with the role, as in the plan of the
  project, showing only themselves).
- **Everybody arranges the own start page** (Franz, 2026-12-02). The start page is made of
  tiles: schedule, updates, planning tasks, missing travel data, for a lead also the schedule
  of the department, the most urgent tasks and changed assignments. Each person puts the tiles in order by drag and drop and hides the
  ones they do not need; on a phone they stand one below the other in that order. The schedule
  remembers per person the view, the zoom and the filters; a lead also orders the lines of the
  people by drag and drop. "Reset" brings the standard back. The settings belong to the person
  (`PersonalView`) and never change what somebody may see. No free layout with sizes and columns.
- **Updates in the app, no email.** When a lead plans a person, changes or removes their
  assignment, the person gets a notice at the top of Team Planner (a list of updates with
  what changed, marked until read). No email is sent.
- **Internal and external apart.** In the plan of the department the internal people and the
  externals are two separate blocks, each with its heading.
- **Moving by drag and drop.** In the schedule a bar is moved or stretched with the mouse or the
  finger, by whoever may change that assignment (the lead, the team member the own).
- **A moved milestone offers to move the assignments** (Franz, 2026-12-02). When a milestone date
  of a project changes in the rest of the app, the lead sees a proposal to move the positions of
  that project that start or end after it by the same number of days. Nothing moves until the
  lead confirms; the lead can leave single positions out.
- **Calendar feed.** A team member can subscribe to the own assignments, vacation and training
  as a calendar (iCalendar address with a secret token, revocable under My account) and sees
  them in Outlook. Project and days only; no travel data.
- **Excel download.** The lead downloads the schedule and the utilisation plan as an Excel file.
- **Projects.** A project list with filters; people are planned inside a project. Every project
  of the installation is listed. The schedule shows only projects with assignments.
- **Planning tasks.** Tasks the lead assigns while planning (from the department's standard
  tasks). They are Team Planner's own and have nothing to do with the tasks, permits and checks
  of the rest of the app (Franz, 2026-12-02: "ganz unabhängig voneinander"): they are stored,
  created and ticked only here, and the rest of the app does not know them. Team Planner only
  **shows** the person's open tasks of the app next to them in the small overview, read through
  the Items service and opened where they belong; it never changes them. The team member's
  dashboard shows both for all their projects; a project shows both for that project.
- **Only invited people see it.** Team Planner is visible to the leads of the departments it was
  activated for and to the people such a lead added to the team, nobody else (see "Who sees
  Team Planner"). A team member reads the plan of the own team (every team they are in) and the
  whole plan of the projects they are planned in, including the people of other departments
  there; nothing else (Franz, 2026-12-02). A lead reads the same for the own department and the
  projects its team is planned in. Each department edits only its own plan. Externals who work in a team are
  planned like its other members but see only their own assignments and their own planning tasks.

## Roles

| Role | Who | May |
| --- | --- | --- |
| Lead | the heads of a department (`DepartmentHead`) for which a master admin activated Team Planner | plan the own department, add people to its team, create projects in the register, set up the department's Admin tabs |
| Team member | internal person a lead added to the team, whatever their job (not everyone is an engineer) | read the plan of the own team and of the projects they are planned in, move and shorten own assignments, enter travel, tick own tasks |
| External in a team | a person of an external provider with an account whom a lead added to the department's team | see only the own assignments and own tasks in the own projects; enter travel, tick own tasks; no schedule of others, no project list |
| Master admin | as elsewhere | activate Team Planner for a department, keep the global lists, read the plans and the utilisation of every department (Franz, 2026-12-02) |
| Everybody else, internal or not | | nothing: no entry, no button, calls refused |
| Person without access | anybody a lead added for planning only | nothing: no account |

## Who sees Team Planner

Decided by Franz on 2026-12-02, three levels:

1. **Per installation.** Team Planner is its own app; the setting `FieldPlanner__Enabled`
   (on unless set to `false`) can switch it off without removing it: the server then refuses its
   calls with `module_off` (409) and nobody sees the pages.
2. **Per department.** Only a master admin activates Team Planner for a department, in Field
   Planner's own "Admin" page (`/fieldplanner/setup`): the departments are listed as a tree with
   their heads and one switch each. The switch stands there and not under Admin > Standards >
   Departments, so that the rest of the app knows nothing of Team Planner. Its heads are then
   leads. A head of a department without it sees nothing. Switching a department off hides its
   plan and deletes nothing; every switch is written to the audit log
   (`fieldplanner.department.switched`).
3. **Per person.** A lead adds people to the team in the Admin tab "Team"; that is the invitation
   into Team Planner. Only they see it. Being internal, or being in the department, is not enough.

**One list of planned people for the installation.** Every person who is planned is one
`PlannedPerson`, once for the whole installation, never once per department:

- A person with an account always comes from the accounts of OpTasks. Team Planner keeps only the
  link to the user and the function code; name, company, email and department are read from the
  OpTasks tables, not copied.
- A person without access (below) is entered once with name and company. A lead who wants to
  plan somebody first searches the list and takes the existing entry.
- `TeamMember` puts a planned person into the team of a department. One person can be in the
  teams of several departments; overbooking is checked across all of them.

Externals work in the teams and can be planned (Franz, 2026-12-02). They get no department:
departments stay with internal people (OpTasks: docs/workflows.md). An external is a team member, nothing
more. An external account that is in no team and suppliers do not see Team Planner.

**People without access** (Franz, 2026-12-02: "einfach nur für den Personalplan"). A lead can add
a person to the staff plan who has no account here at all: a colleague of another Dürr company
anywhere in the world, an external, anybody. Such a person is a `PlannedPerson` without a user:
name, company and function code, nothing else. They are planned like everybody else and shown in
the schedule; they cannot sign in, get no tasks from the planning and refine nothing, so the
lead enters their dates and travel. The lead can **give such a person access** later from the Admin tab
"Team": once an OpTasks admin has invited the person into OpTasks, the lead enters the email of
that account and the entry is linked to it; it keeps its assignments and its teams. From then on
name and company come from the account. Team Planner sends no invitation of its own.
All rules are methods of the permission service (`Planner/Permissions.cs`); pages never decide from roles.

## Codes taken over from Persoplan

- **Project number** `<company><type><division>-<SAP number>`, e.g. `BR01-2966117` (Franz,
  2026-12-02: typed as two fields, company letters and number, and always shown as one; the
  former field "Leading company" is gone). The letters field opens with `BR` as a real value that can
  be changed (Franz, 2026-12-07: a grey hint looked filled in); a project stored without letters
  opens with `BR` too and gets it with the next save. First character of the number: 0–9 customer project,
  letters internal. Second character: division (1 PFS, 2 PSE, 3 PPS, 4 CTS, 5 FAS, 7 APT).
- **WBS element** = project number with the company letters (the country code) in front +
  account + plant suffix, e.g. `BR01-2966117-A1M110-820` (commissioning mechanical process,
  oven; Franz, 2026-12-07: "BR has to be in front", it was written without the letters before). Accounts and plant suffixes
  are global lists.
- **Function code** `Function:Field:Plants`, e.g. `COM:ME:OV`; on the person it is the
  qualification, on the assignment the role they are booked in.

**Plants are the trades of the rest of the app** (Franz, 2026-12-02: the two lists shall be
identical). Team Planner keeps no plant list of its own: the plant part of a function code and
the plant of a WBS element are chosen from the standard trades (Admin > Standards > Trades,
docs/workflows.md). For that a standard trade gets two more fields there, the short code of
Persoplan (`OV`, `BO`, `PTED`) and the plant suffix of the WBS element (`820`), and the trade
list is brought in line with the plants of Persoplan in step 3. How the trades of today (e.g.
Oven EC, Oven Sealer, Oven TC) and the coarser plants of Persoplan (OV) are matched is laid
before Franz as a table before anything is changed; trades of existing projects are not touched.

**Plants are the trades, and both come from the schedule template** (Franz, 2026-12-02: "wir
nehmen für beides die Gewerke aus OneSchedule ab sofort"). There is one list: the standard trades
under Admin > Standards > Trades (OpTasks: docs/workflows.md). It is brought to the plant types of the
OneSchedule template (the list the checklists are already matched with, docs/checklists.md),
and Team Planner chooses the plant of a function code and of a WBS element from it; it keeps no
plant list of its own. The plant suffix of a WBS element is typed at the WBS element (step 4); the standard trades
get no extra fields. The change of the trade list is its own pull request
before step 3; trades of existing projects are not touched. The plant short codes of Persoplan
(`OV`, `BO`, `PTED`) are coarser than this list and are not taken over as a list; a
position names the trades it is for one by one.

Milestones are **not** taken over from Persoplan: they come from the rest of the app only
(Franz, 2026-12-02). The names are the list under Admin > Standards > Milestones, the dates stand
at the project (`Project.Milestones`, OpTasks: docs/workflows.md) and are edited there. Team Planner shows
them in the schedule and keeps no list and no dates of its own. "State Zero" is not a milestone
and is not taken over.

Whoever creates a project in Team Planner can enter the milestone dates right there, as in "New
project" of the rest of the app: the offered milestones with a date field each, all optional.
They are saved through the Projects service into `Project.Milestones`, the same place.

Left out on purpose: cost rates, budget and outlook per WBS, and personal data beyond name,
department and function code.

## Where it lives

| Part | Place |
| --- | --- |
| Server | `server/src/TeamPlanner.Api/Planner`, endpoints under `/api/fieldplanner/*` |
| Own tables | SQL schema `fieldplanner` in the OpTasks database (migrations of this app) |
| OpTasks tables read | `identity.Users`, `Companies`, `Departments`, `DepartmentHeads`, `projects.Projects`, `organization.ProjectStandards` (`server/src/TeamPlanner.Api/OpTasks`) |
| OpTasks tables written | `projects.Projects` (projects of the register and their milestones), `files.StoredFiles` (attachments of planning tasks) |
| Web pages | `web/src/pages/fieldplanner`, routes under `/fieldplanner/*` |
| Texts | `web/src/i18n`, all three languages |

A person's open OpTasks tasks come through the key API of OpTasks (`POST /api/v1/people/task-counts`,
a key with the scope "people"), are shown read-only and open in OpTasks.

**Rules that keep the two apps apart:** Team Planner changes OpTasks tables only where the table
above says so, and only as OpTasks itself would (a project of the register is a project with
`InUse = false`, OpTasks takes it over). OpTasks never touches the schema `fieldplanner`. Rows of
Team Planner point to projects and people by id, without foreign keys across schemas. A change
of one of the OpTasks tables above must keep the columns Team Planner maps
(`server/tests/TeamPlanner.Api.Tests/Infrastructure/OpTasksTables.sql` is the copy the tests use).

## The project register

Built with step 2. The table `projects.Projects` is the register of the installation, and the
Projects module stays its only owner:

- `Project.InUse` says whether the rest of the app uses the project. Every existing project has
  it; a project entered in Team Planner has it not. `ProjectService.FindAsync` and `ListAsync`,
  through which every other module reaches a project, leave such a project out: it is in no list,
  its address answers 404, nobody can be put on it. `FindInRegisterAsync` and `RegisterAsync`
  are the two doors for the register.
- **In Team Planner** (`/fieldplanner/projects`, leads and master admins read, leads enter): the
  list of all projects with search, status and "only projects not used in the app yet". "New
  project" asks for the project number in two fields (company letters `BR` and number
  `01-2966117`, stored and shown as one: `BR01-2966117`), name, customer, site,
  the customer's initials and, optionally, milestone dates, which are stored at the project
  (`Project.Milestones`). A lead can change such a project until it is taken over; after that
  its data is changed in the rest of the app only (409 `project_in_use`).
- **Short name.** The customer's initials and the last two digits of the project number
  (`VW17`), computed, never stored; without initials the first two letters of the customer stand
  in (Franz, 2026-12-02), and only without a customer the project number.
- **Colour.** Every project has one of eight colours in the schedule, by the order the projects
  were entered, so a project keeps its colour whatever else is shown. Cost centers, vacation,
  training and the plans of other departments have fixed colours.
- **Project number.** A number that does not have the form `BR01-2966117` (the company letters
  may be missing) is accepted and marked
  in the list ("Number not in the SAP form"); the form says why.
- **Take-over** (Admin > Projects > New project, whoever may create projects): when the register
  holds projects that are not used yet, the form offers them at the top. Choosing one fills in
  its data; the rest is the normal creation (trades, roles, Project Manager, first org charts) on
  the same project, which keeps its id, its milestones and everything Team Planner has planned
  for it. `POST /api/projects` with `takeOverProjectId`; the audit log notes
  `projects.project.takenover`. This is a function of the Projects module and works whether or
  not the installation has Team Planner switched on.
- The customer's initials are also in the project details (Admin > project), shown only where
  the installation has Team Planner. The column `LeadingEntity` stays in the table unused; the
  migration `FieldPlannerRework` put its letters in front of the number where it held two or
  three letters.

## Team and code lists

Built in step 3. Menu entry "Team" (`/fieldplanner/team`) for the leads, one tab per department
they plan; a master admin reads the teams of all departments that use Team Planner. On the Schedule, the plan
of a department the master admin neither leads nor is in carries the note "Plan of the department …
You see it because you are a master admin; it is not your own team", so "Own staff" there is never
read as the own team (2026-12-04).

- **One list of planned people** for the installation (`PlannedPerson`): a person is in it once,
  with or without an account, and the teams of the departments point to it (`TeamMember`). A lead
  adds somebody by searching the accounts of the installation and the people other departments
  already plan; somebody found nowhere is added **without access** (name and company only).
  Supplier accounts cannot be planned. Adding a person with an account is the invitation into
  Team Planner: from then on they see it.
- **Own staff or external** follows the company of the account (the own company is own staff).
  For a person without access the lead ticks "Counts as own staff"; the head count of the
  utilisation plan (100 % = own staff) uses it.
- **Giving access later**: "Give access" on a person without access links the entry to the
  OpTasks account with that email; without such an account the lead is told to have the person
  invited in OpTasks first (`no_optasks_account`). If that account is already planned, the two
  entries are merged into one (the assignments of both stay). A master admin can merge two
  entries of the list by hand (`POST /api/fieldplanner/people/{id}/merge`).
- **Function code of a team member**: function and field from the code lists (`COM:ME`), plus
  the plants the person usually works on, plus a free "Role in the team". Plants are a pick list
  (Franz, 2026-12-02): nothing is chosen at first, a plant is picked from the standard trades or
  typed in as an own entry, and every chosen one can be taken off again. Standard trades come
  first in their order, own entries after them; at most 20. All optional. Removing somebody from the team keeps the account and the
  entry in the list.
- **Cost centers** per department (number, name, short code) and **settings** (working days per
  week 5 to 7), both kept by the lead under Admin.
- **Code lists** of the installation, kept by the master admins on the Admin page: functions
  (start: COM, CC, SM, SUP, ENG, PM, ADM), fields (ME, EL, SW, GE) and WBS accounts, each a code with a meaning. The
  WBS accounts start with the 42 accounts of the budget list of the planning workbook, under its
  seven headings (Site management, Commissioning, Project management, Contract planning,
  Installation, Engineering, Application); the plant suffixes are its fixed list (800 General,
  810 PT/EC, 820 Oven, 830 Booth, 840 Workzone, 850 Building utilities, 860 Conveyor, 180
  Steelwork, 270 Piping, 280 Insulation) and are chosen, not typed. They start filled
  and are stored once somebody changes them. A code taken off a list stays on the people and
  assignments that have it. Plants are not a list here: they are the standard trades.

People of OpTasks are read through `PeopleDirectory` (`OpTasks/Services.cs`) (name, email, company,
status, department), never through its tables.

## Schedule and utilisation

Built in step 4. Menu entries "Schedule" (`/fieldplanner/schedule`, everybody who has Field
Planner) and "Utilisation" (`/fieldplanner/utilisation`, leads and master admins).

- **A position** (`Assignment`) is work in a project or on a cost center of the department, for
  a time, with 5, 6 or 7 days a week, and a function code with its
  plants. With a person it is an assignment, without one an open position; the lead sets or
  changes the person at any time. Vacation and training are rows of their own kind, always with
  a person. A position without a function of its own takes the function of the person, but not
  the plants: they are chosen for each position (Franz, 2026-12-02: nothing pre-selected). The
  person must be in the team of the department that plans.
- **WBS elements** (`WbsElement`) belong to a project: an account of the code list and a plant
  suffix, both chosen in the panel of the position; choosing them finds the WBS element of the
  project or adds it. The WBS element of a position is optional. The suffix belongs to the
  WBS element; the standard trades got no extra fields for it (one place, and the trades of the
  rest of the app stay as they are).
- **The schedule** shows the internal people, the externals and the open positions as three
  blocks; bars that overlap stand below each other. Zoom without steps; filter by
  project or cost center; with a project chosen its milestones are marked. A red line is today.
  The schedule always opens with the current week at the left edge (Franz, 2026-12-03).
  **Zoom without steps** (Franz, 2026-12-03): Ctrl + mouse wheel, two fingers on a touchpad or
  a touch screen, or the slider above the plan change the width of a day between 2.5 and 44
  pixels; the day under the pointer stays where it is. The choice "Weeks / Months / Quarters"
  and the arrows with "Today" are gone: the plan is one strip from 13 weeks back to 100 weeks
  ahead (the server gives 800 days at most) and moves in time by scrolling sideways. The width
  is kept on the device (`localStorage`), not in the personal view; its field `zoom` is not
  read any more.
  **The plan of a project** (view "By project" and the project page; Franz, 2026-12-03) is made
  for up to fifty people: one low line per person and function, the function code in a column
  of its own after the name, and the lines in blocks by WBS element, each block opened by a
  narrow line with the code of the element; lines without a WBS element come last. Days dragged
  on a line are planned on the WBS element of its block. The code of a line ends in the name
  of the trade its WBS element stands for, `COM:ME:Oven` for the suffix 820 (Franz, 2026-12-07:
  the name, not the number); a line without a WBS element, or with one that has no suffix,
  shows function and field only.
  **No shares of the week** (Franz, 2026-12-03: not needed at all): every position counts as a
  whole one. Two positions of one person on the same day are overbooking; the utilisation plan
  counts whole days. The columns `Share` and `DefaultShare` stay in the database and are not
  read; what is sent for them is ignored.
  The days must be visible (Franz, 2026-12-03): from 5 pixels a day on every day has
  a thin line and every week a stronger one, Saturday and Sunday are shaded; from 18 pixels on
  the header also names every day (weekday letter and day of the month, today marked). Zoomed
  out further only the week lines stay.
  **What a bar says** (Franz, 2026-12-03; `projectLabel.ts`): with enough room the customer,
  the site, the name and the number of the project; with less room the rear parts go first
  (number, then name); once the site would have to go as well, the bar shows the short code.
  The text is measured against the width of the bar, so zooming in shows more.
  Everybody opens a bar to read it; how the lead plans is the next section.
- **What somebody reads** (`GET /api/fieldplanner/departments/{id}/schedule`): the leads, the
  internal team members and the master admins the whole team; an external only the own line
  and the own rows. Everything planned for the people of the team is shown, also what another
  department planned for them (grey, without its note), because overbooking is checked across
  all departments. Only the leads of the department change its rows.
- **Overbooking**: a row is marked when on one of its days the person has another position
  (`Planning.Overbooked`). It is shown, not refused.
- **Utilisation** (`GET /api/fieldplanner/utilisation`, `Planning.Utilisation`): per department
  and week the planned days of internal people, of externals and of open positions; the percent
  is their sum against the internal head count times five days. The page draws per department
  the chart of the sketch Franz approved: the two areas of heads, the lines demand, planned and
  open, below it the strip of percent with the line at 100 %, the numbers of a week on pointing
  at it, and the same numbers as a table.
- Somebody who is still planned from today on cannot be taken out of the team, and a cost center
  or WBS element with positions cannot be removed. Changes of the plan are written to the audit
  log (`fieldplanner.plan.changed`).

Not in this step: the notice to the person whose assignment changed and the lead's view by
project (step 7), moving by the team member (step 5).

## Planning by dragging

Franz, 2026-12-02 and 03: "einfach anlegen, verschieben, alles intuitiv und schnell". There is
no form and no dialog for planning any more (web: `Timeline.tsx`, `PlanBoard.tsx`,
`AssignmentDrawer.tsx`):

- **The plan runs along** (Franz, 2026-12-07): pulled to the left or right edge of what is
  shown, while days are dragged open or a bar is moved or stretched, the plan scrolls by itself,
  faster the nearer the edge (`edgeSpeed`), so that a time longer than the screen can be chosen
  in one go.
- **Create**: drag across an empty spot of a line. Where the header names every day (18 pixels
  a day and more) the days are the ones dragged across, zoomed out further whole weeks (Monday
  to Sunday). On the line of a
  person a short list opens at the pointer: the projects, "+ New project" (number in two fields,
  name, customer; entered into the register and planned at once), the cost centers, vacation,
  training. One click and the bar is there, with the function of the person and the days per week of the
  department's settings. On a touch screen a tap plans one day or one week, so that a finger can
  still scroll the plan.
- **Move and resize**: drag the bar, or its ends. **Open**: click the bar; a panel opens at the
  side. For the lead every field of it saves as it is changed, in this order (Franz,
  2026-12-03): function, field, plants, note, WBS account and plant suffix, then days, person
  and days per week; below it the travel data and "Remove position". What the position is
  booked on stands in the heading and is not chosen again in the panel (no "Booked on" list any
  more): a position for something else is removed and dragged anew. Everybody else reads the panel; the person planned enters their days and travel
  data there.
  **The tasks come first** in the panel (Franz, 2026-12-03): the tasks of the person in the
  project stand above the fields, for the lead and for the person planned.
  **Straight to the drawings** (Franz, 2026-12-03): a position or a task of a project that is
  used in the rest of the app shows "Drawings" and "Project information" at the top, and so does
  the page of the project. They lead to the project itself; nothing is copied into Team Planner
  (one place per information), and what a person may see is decided there. A project that only
  the planner knows has no drawings yet and shows no such buttons.
- **By project**: every project is a block with one line per person and function there. "+ Add
  line" adds a line in which the function, the field and the person (or nobody yet) are chosen
  right in the line; dragging across its days plans them. A project nothing is planned in yet
  is added to the view with "Add a project to plan…". The heading of a block opens the page of
  the project, a name the page of the team member.

## Project and team member pages

Franz, 2026-12-02: projects and team members are clickable (web: `DetailPages.tsx`).

- **A project** (`/fieldplanner/projects/{id}`, from the list of projects or a heading in the
  schedule): the schedule of this project with its milestones and planning as above; "People",
  every position of the project from a year back to three years ahead with person, function
  and days; "Project details", the form of the register while only Team Planner has the
  project, otherwise its data to read.
- **A team member** (`/fieldplanner/team/{memberId}`, from the team list or a name in the
  schedule; leads and master admins): the schedule of this person, one line with everything
  and one per project or cost center; the list of everything planned; function and plants.

Both pages use the plan of the department (`GET …/schedule`), so they show what the person may
read there and nothing else; there is no new address on the server.

## Refinement by the team member

Built in step 5.

- **Moving the own assignment.** Whoever is planned on work moves or shortens it: by dragging
  the own bar or with "Your days" in the opened assignment (`PUT …/assignments/{id}/days`). No
  approval, no notice. Vacation and training stay with the lead. Every move is kept as a
  `ChangeRecord` (who, when, days before and after).
- **Highlight for the lead.** A moved assignment has a mark and a frame in the lead's schedule
  until the lead opens it (`POST …/assignments/{id}/seen`); opened, it lists the moves.
- **Travel data** (`Stay`, `PUT …/assignments/{id}/stays`) is expected for work in a project
  with a person. It is a list of stays on site, each with day and means of arrival and of
  departure (car, flight, public transport), hours there and back, accommodation and place. The
  call sends the whole list and replaces what was there (at most 20 stays; two stays do not
  overlap, one may begin on the day the one before ends). The person enters it; for a person
  without access the lead does. Nothing is required: while there is no stay or one is incomplete
  the bar carries a "!" for those who may read travel data. It is read by the person, the team
  that planned the assignment and its leads (`CanReadTravel`); a master admin who is in neither
  reads the plan without it, and an external gets only the own rows anyway.
- **Split bars.** The plan tells the days of the stays that have both days
  (`AssignmentView.Stays`) to those who read travel data. With at least one, the bar of the
  assignment is drawn pale from its first to its last day and each stay solid on top; moving,
  stretching and opening still act on the one assignment. An assignment moved as a whole (both
  ends by the same days) takes its stays along; made longer or shorter, they stay where they
  are. With another person on the position, or once no travel is needed (cost center, vacation),
  the stays are removed.
- **Former table.** Until 2026-12-03 an assignment had one set of travel data (`Travels`). The
  migration `FieldPlannerStays` copies each row to a first stay; the old table stays, unused.
- **Calendar address** (`CalendarFeed`): on the start page of Team Planner a team member creates
  an address with a secret token and subscribes to it in Outlook
  (`GET /api/fieldplanner/calendar/{token}.ics`, no sign-in). It holds the own assignments,
  vacation and training from two months back as whole-day entries: project and days, no travel
  data, no notes. Only the hash of the token is stored, so the address is shown once; a new
  address replaces the old one, "Switch off" revokes it; the address stops working when the account
  is deactivated or removed (security review 2026-12-10). The card stands on the start page of
  Team Planner and not under My account, so that the rest of the app knows nothing of the module.

## Planning tasks

Built in step 6, reworked on 2026-12-03 (overview, details, attachments, giving by hand). Menu
entry "Tasks" (`/fieldplanner/tasks`): everybody sees "My tasks"; a lead has a tab per
department first, "Team <department>" (a master admin reads them). The three numbers above the
list (open, overdue, done) are buttons: a click sets the filter of the state to it (Franz,
2026-12-03). The left menu reads, in the order Franz gave on 2026-12-03: Dashboard (the start
page), Projects, Tasks, Schedule, Team, Utilisation, Admin, My account. On the screen they are
simply "tasks" (Franz, 2026-12-03: "planning tasks" was not understood); "planning task" stays
the word of this document and the code for telling them from the tasks of the rest of the app.

- **Standard tasks** (`StandardTask`) of a department: title, optional phase, and when it is due:
  so many days before or after the first or the last day of the assignment. "In every project"
  (pre-selected) is the standard. They are kept under Admin, not on the tasks page.
- **Per person or for the whole project** (Franz, 2026-12-03; `StandardTask.ForProject`,
  `PlannerTask.ForProject`). A standard task is given "to every person" (everybody planned into
  the project gets it, e.g. the integration) or "once per project". A task of the whole project
  exists once per department and project: the first person with an account who is planned there
  gets it, with the due day counted from that position. It does not follow the position
  afterwards and stays when the position is removed. Instead it is **handed over**
  (`PUT /api/fieldplanner/tasks/{id}/person`): a lead of the department or the person who has
  it gives it to somebody else of the team who can sign in, in the opened task ("Hand over
  to"). A person's own task cannot be handed over. Given by hand, a standard task of the whole
  project is not given a second time, whoever has it; an individual task can be marked "whole
  project" when a project is chosen. Lists mark such tasks with "whole project".
- **Per project** (`ProjectTaskSelection`) the lead can choose which standard tasks are given;
  without a choice the pre-selected ones apply. Task sets are no longer offered (see below).
- **No job types, no standard list per job** (Franz, 2026-12-07: "the standard lists go, there
  is no job type any more"). From 2026-12-03 to 2026-12-07 a position had a "Job type" (a task
  set under that name, Admin > Department > Job types) and its own list "Standard tasks for
  this job". Both are gone from the web app: a position gets what the department gives in the
  project (the points above), and more tasks come with "Assign tasks". The columns
  `Assignment.JobTypeId` and `Assignment.StandardTaskIds` and the table of task sets stay, so
  nothing stored is lost and no migration is needed; their endpoints were removed on 2026-12-10.
  A position that got its own list in those days still keeps it.
- **The opened job** (Franz, 2026-12-07) is headed by the full name of the project and the
  project number, never the short code. Below: the ways into the project (Drawings and Project
  information where the rest of the app uses it, and "Project schedule", which opens the plan
  of the project for whoever reads the register and otherwise the own schedule cut to that
  project), then the person, the first and the last day, then the tasks of this person in the
  project as a plain list (tick, title, due day; a paper clip where documents are attached, no
  filters and no further details), then function, field, plants, note and WBS element. "Days
  per week" is not shown any more; new positions take the working days of the department.
  A click on a bar of the schedule on the dashboard opens the job right there.
- **"Assign tasks"** shows the individual tasks first and the list of all standard tasks
  after them (Franz, 2026-12-07).
- **Created when planning**: when the lead plans a person with an account onto work in a
  project, or gives a position its person, the person gets the tasks chosen for that project
  (`PlannerTaskService.SyncAsync`). While a task is open its due day follows the assignment,
  also when the team member moves it; given to somebody else, the open tasks go with the
  assignment and the ticked ones stay. Removing the position removes its tasks. People without
  access get no tasks.
- **Given by hand** ("Assign tasks", `POST …/departments/{id}/tasks`): the lead chooses a person
  and, where it belongs to one, a project, ticks standard tasks of the department and writes as
  many individual tasks as needed, each with its due day. A standard task the person has open
  in that project already is not given twice; without a due day it is due as its rule says,
  counted from the person's assignment in the project.
- **Overview** (Franz, 2026-12-03): the tasks of a department as one list by due day, each line
  with its person and project, cut by four filters instead of a switch between groups: project,
  person, state (open, overdue, done, all) and due day (any time, within 7 or 30 days). Three
  numbers on top: open, overdue, done. The same list, cut to one project, is the
  tab "Tasks" of the project page; cut to one person it stands on the page of the team member,
  and for one person in one project in the opened position of the schedule
  (`GET …/departments/{id}/tasks?projectId=&personId=`; with a filter all tasks, the ticked
  ones as well, without one the open ones and what was ticked in the last two weeks).
- **A task opened** (`GET /api/fieldplanner/tasks/{id}`) shows person, project, due day, phase,
  whether it is a standard or an individual task, who gave it, the note and what is attached.
  The lead changes title, due day and note right there (`PUT /api/fieldplanner/tasks/{id}`,
  saved when a field is left) and removes the task. It is read by the person whose task it is
  and the leads of its department; a master admin reads; nobody else.
- **Documents and pictures** (`PlannerTaskFile`, `POST …/tasks/{id}/files`): the person whose
  task it is and the leads attach pictures (JPEG, PNG, WebP), PDF files and Word, Excel and
  PowerPoint files, up to 20 MB each and 30 per task; on a phone the file field offers the
  camera. The type is read from the content, as for the items of the app; an Office file is told
  by its container together with the ending of its name. The files lie in the Files module
  (container `media`) and are loaded through short-lived addresses. Whoever attached a file, or
  a lead, takes it off again.
- **Ticking**: the person whose task it is, or a lead of its department
  (`PUT /api/fieldplanner/tasks/{id}/done`). A task past its day is marked red.
- **The open tasks of the app** are shown below the own planning tasks: the person's open tasks,
  permits and checks, read through `ItemService.MineAsync` and opened in the rest of the app.
  Team Planner never changes them, and the rest of the app does not know the planning tasks.

## Admin

"Admin" (`/fieldplanner/setup`) holds everything that is kept once and used everywhere, every
list on a page of its own (Franz, 2026-12-03). Each list has this one place; the pages that use it point here.

| Page | What | Who |
| --- | --- | --- |
| Standard tasks | the standard tasks of a department and the choice per project | lead of the department; master admins read |
| Cost centers | number, name and short code of the cost centers of a department | lead; master admins read |
| Settings | working days per week | lead; master admins read |
| Departments with Team Planner | the switch per department | master admin |
| Functions and fields | the two code lists | master admin |
| WBS accounts | the accounts with their headings; the plant suffixes are shown, they are fixed | master admin |
| Plants | the standard trades, shown only: they are kept under Admin > Standards > Trades | master admin |
| Trainings | the mandatory trainings of the installation (NR-10, NR-35 ...), see "Mandatory trainings" | master admin |

The page is called **"Admin"** and has the sign of the admin area of the rest of the app (Franz,
2026-12-03; it was "Set-up" before, the address `/fieldplanner/setup` stays). It shows two areas
that stand clearly apart (Franz, 2026-12-03: "I want to see clearly what is the admin area of the
department leads and what is the master admin area"):

- **Department**: the first three pages, per department. The standard tasks, cost
  centers and settings belong to one department each and are set by its lead.
- **Master admin**: the last four pages, the same for all departments. Only master admins see
  this area; everybody else reads one line saying that the master admin keeps these lists.

Everything is split in the left menu the way the Admin area of the rest of the app is (Franz,
2026-12-03: "generally split everything there as in OpTasks, it is clearer"): the two areas stand
below "Admin", and the pages of an area below it while that area is open. Each page has an address
of its own (`/fieldplanner/setup/department/{tasks,job-types,cost-centers,settings}`,
`/fieldplanner/setup/master/{departments,codes,wbs,plants,trainings}`); "Admin" alone opens the first page
of the first area the person has. Phones, which have no submenu, get the areas and the pages as
two rows of tabs above the page. The department chosen stays chosen from one page to the next.

A lead sees the first area for each department they lead; a master admin sees both (and reads the
first for every department). **A lead can give a team member the page** (Franz, 2026-12-03): the
tick "May open Admin for this department" at the person on the team page (`TeamMember.Admin`,
only for somebody who can sign in). That person then keeps the three lists of this department
like the lead (`CanKeepDepartmentLists`); they plan nobody, change nobody's team, read no more of
the plan and get nothing of the master admin area. "Tasks per project" is left out for them,
because they do not read the project register. Which areas somebody gets follows from the
access the server tells (`PlannerAccess`: lead of a department, `adminOf`, may activate); what
they may change is decided by each list on the server (`CanKeepDepartmentLists`,
`CanKeepPlannerLists`). Cost centers and department settings stood on the team page before and
moved here.

## Mandatory trainings

Franz, 2026-12-07: "In Brazil we have all kinds of trainings that must be repeated regularly.
NR6, NR10, ... They shall be created in Team Planner as a standard by the master admin, and then
mandatory trainings can be given to every employee. The employee must enter the validity there.
Two and one month as well as two weeks and one week before the expiry they are reminded. After
the expiry daily. From two months before it is a task on the dashboard."

- **The list** of trainings is one list for the whole installation: name (e.g. "NR-10") and an
  optional description. Only master admins keep it, under Admin > Master admin > Trainings. A
  training that is given to people cannot leave the list; it is taken from them first.
- **Giving trainings**: the leads of a department, on the page "Trainings" (left menu, for
  everybody who opens Team Planner), per person of their team ("Choose trainings"). A training
  belongs to the person, not to the department: one entry per person and training, whichever of
  the person's leads gave it. Master admins read the trainings of every team.
- **The validity** is the last day the certificate is valid, entered by the person under "My
  trainings" on the same page. A lead of one of the person's teams may enter or correct it too,
  e.g. for a person without access. After a refresher the person enters the new date; that starts
  the reminders anew.
- **State**: *validity missing*, *valid*, *expires soon* (from two months before the last valid
  day), *expired* (from the day after it), computed every time in the time zone of the installation.
- **Task on the dashboard**: a training that expires soon, has expired or has no validity yet is a
  task of the person: on top of "My tasks" (tile and page "Tasks"), counted in "Open tasks", and in
  the tile "My trainings", which everybody with at least one training gets. It is not a
  `PlannerTask` row: the training itself is the one place, the task is shown from it.
- **Reminders** by email (English only) to the person, at 08:00 in the time zone of the
  installation like the task deadline reminders: two months, one month, two weeks and one week
  before the last valid day, and every day after it until a new date is entered. Only the step a
  day lies in is sent: a date entered three weeks ahead gets the "one month" reminder once, not
  the "two months" one late. A date entered after 08:00 is reminded from the next day on. Only
  people with an active account who are still in the team of a department that uses Team Planner
  get them; nobody can switch them off. Off with `ItemEmails__Enabled=false`, like all reminders.
  The leads of the person's teams get one email once a training has expired, none before
  (Franz, 2026-12-07: "only when expired"); they see the state of the team on the page "Trainings".
- Tables: `TrainingTypes` (tenant, name, description), `RequiredTrainings` (planned person,
  training, valid until, who changed it and when, who gave it and when), `TrainingReminders` (one
  row per training, validity and step, so nothing is sent twice). Migration
  `FieldPlannerTrainings`, additive. Merging two entries of the list of planned people moves the
  trainings along.
- **No certificate upload** (Franz, 2026-12-07): only the date is kept.

## Measuring instruments

Franz, 2026-12-07: the measuring instruments of the team (until now a SharePoint list shown in
Teams) move into Team Planner. Team members borrow and return them, and everybody sees which
instruments each person holds, "like an item in a video game". All instruments can be filtered by
the validity of their calibration, and several can be sent to calibration together.

- **Page "Instruments"** in the left menu, for everybody who opens Team Planner. One list for the
  whole installation (the areas of the list are a column, not departments). Two views:
  - *Inventory*: a card per person with the instruments they hold as slots. A slot shows the
    **name** of the instrument (e.g. "Testo 400", Franz: names, not icons), the inventory number
    and a bar for the calibration left; expired is red. A card "At calibration" and the storage
    places (folded) follow.
  - *List*: table with search, area, status and calibration filters (all, valid, expires soon,
    expired, missing, not required) with counts. Leads tick several and "Send to calibration".
- **Borrow and return by inventory number** (Franz: "scan does not work, always type the
  inventory number"): no QR code, no scanning. The field suggests while typing; the number is
  compared by letters and digits only, so "cts 0008", "CTS-0008" and "CTS 0008" are the same.
  "Take" books the instrument to oneself; taking it from a colleague is allowed and noted in the
  history ("from …"). "Return" puts it back to its storage place unless another place is typed.
  An instrument that is not in order, or whose calibration expired, cannot be taken.
- **Leads** (of any department), department admins and master admins manage: book for somebody
  else, create and edit instruments, send to calibration (lab, sent on, expected back, order;
  the holder is cleared) and enter the calibration result (calibrated on, valid until or the
  interval, certificate number). Every move is in the history of the instrument.
- **Status**: in order, at calibration, out of service, lost, retired. **Calibration state** like
  the trainings: missing, valid, expires soon (two months before), expired, not required.
- **Team Planner leads, SharePoint follows** (Franz, 2026-12-07: "basically everything through
  Team Planner, SharePoint only now and then, update everything every two months"):
  - *Excel export* (managers) in the column layout of the SharePoint list, including its `ID`,
    sorted by it, new instruments last; status "Emprestado" when somebody holds it.
  - *Import* (master admins) of the SharePoint export (`.xlsx`, up to 5,000 lines, 20 MB): first a
    preview (new, changed, same, problems, lines skipped), then "Take over". Matched by inventory
    number only. A new instrument takes everything, including the holder when the name matches
    exactly one planned person. An existing one takes the data and the calibration from the file;
    **the holder is never changed by a later import**, the status only when the file says lost,
    retired or out of service, or a newer calibration ends "at calibration". A number that is in
    the file twice is skipped (both lines); instruments missing from the file stay as they are
    and are listed.
- **Where an instrument is** (Franz, 2026-12-07: "office, people, at calibration and other, where you
  then say where"): the inventory view shows a card per person, then *Office*, *Other* (with the
  place typed) and *At calibration*. A place that is not the storage place and does not read like an
  office or cabinet counts as *Other*.
- **Drag and drop** (Franz, 2026-12-07): a slot dragged onto a person takes it for that person
  (members only onto their own card), onto *Office* returns it to its storage place, onto *Other*
  asks where, onto *At calibration* opens "Send to calibration" (leads). Mouse and touch; on a phone
  the slot is held a moment before it moves, so that swiping still scrolls.
- **Deleting** (master admins, Franz 2026-12-07 after importing too many): in the list view, tick
  several (the box in the heading ticks all that the filter shows) and "Delete"; after a
  confirmation the instruments are removed with their history. Retiring keeps an instrument.
- **Not the Devices of a project**: Devices are the plant devices of a customer project
  (docs/devices.md); instruments are the team's own tools. No shared data (one place per piece
  of information).
- **Not yet**: calibration reminder emails (planned to share the expiry steps of the trainings)
  and a notice to the holder when an instrument is sent to calibration.
- Tables: `Instruments` (number and comparison key, unique per tenant; name, area, model,
  manufacturer, purpose, accuracy, range, responsible, calibration kind, lab, certificate,
  interval, last calibrated, valid until, status, holder, taken on, storage, location, sent on,
  expected back, order, invoice, note, SharePoint `ID`) and `InstrumentEvents` (history).
  Migration `FieldPlannerInstruments`, additive. Merging two entries of the list of planned
  people moves the instruments along.

## Start page, views, notices and downloads

Built in step 7.

- **Dashboard of a lead** (Franz, 2026-12-03, after a picture of it; `dashboard.ts` reads all of
  it out of the schedules of the own departments, nothing is stored). The tile "Today" has four
  numbers that are buttons: on site today (and in how many projects), absent today (vacation,
  training), open positions, overdue tasks; they open the schedule or
  the tasks. "Arrivals and departures" lists per day and project who travels there and who
  comes back in the next 14 days (the first and last day of every stay, or of the position
  where no stays are entered), with a mark where travel data is missing. "Next milestones" names
  the dated milestones ahead with the days until then. There is no tile for who is free
  (Franz, 2026-12-03: taken out, the schedule shows it). "Positions ending soon" lists work that
  ends in the next 14 days and is not carried on in the same project. "To clear up" counts the
  people planned twice, the positions without travel data and the positions moved by the team
  (it replaces the lead's tile "Moved by team members"). No utilisation in percent.
- **Dashboard of a team member** (Franz, 2026-12-03, after a picture of it; `myDashboard.ts`
  reads it out of the schedules the person may see, from the first of January to the end of
  the year, nothing is stored). It is for whoever is planned and plans nobody. "My numbers":
  four buttons, the days until the next assignment (or the days left on the running one), open
  tasks, overdue tasks, assignments without travel data. "My next assignment": customer, site
  and project, days, function code, the two ways into the project (drawings, project
  information), the own tasks there, and beside it who planned it, the WBS element, who else is
  on site, the next milestone and whether the travel data is complete; its button opens the
  position in the schedule (the dashboard leaves the id in the session storage, the schedule
  reads it once). "My next four weeks" is the own line of the schedule, only to read. "My
  trips" lists the first day of every stay of the next 8 weeks with the state of the travel
  data. "With me on site" names who is planned on the same project in the same days, as far as
  the person can see the plan. "Milestones of my projects" and "My year" (days on site, vacation
  taken and still planned, training days, office days, projects) close it. "Updates", "My
  tasks" and "Calendar" stay; "Next assignments" and "Travel data missing" are only left for a
  lead who is also planned.
- **Start page of tiles** (`/fieldplanner`, `StartPage.tsx`). A lead has first, over the whole width, "Schedule of the next four weeks"
  (Franz, 2026-12-03): the schedule of each own department, this week and the three after it,
  one line per person with every day, only to read; a click on a bar opens the schedule. It takes
  as little height as it can (Franz, 2026-12-03): low lines and bars, the company of an external
  next to the name (`Timeline` with `compact`). Instead
  of "Planning tasks" a lead has "Most urgent tasks": the five open tasks of the own departments
  that are due first, late ones at the top, with the person and the project. Utilisation has no
  tile (Franz, 2026-12-03: not needed there); it has its own page. "Arrange" lets the person drag a tile
  to another place (Franz, 2026-12-03: by drag and drop, up, down, left and right). The tile is
  taken anywhere on it with the mouse and by its title with a finger, so that the rest of a
  tile still scrolls the page on a phone; it follows the pointer and takes the place of the tile
  it is let go on. The arrows stay for the keyboard. "Wider" gives a tile two columns, then the
  whole width, then one column again; on a phone every tile has the whole width and the button
  is not shown. Tiles can be hidden; hidden tiles stay listed there; "Reset" brings the standard
  back. On a phone the tiles stand one below the other in that order.
- **`PersonalView`**: one row per user with the order of the tiles, the hidden ones, their widths, and how the
  schedule was left: view, zoom, department, filter, and per department the order of the lines
  (`GET`, `PUT`, `DELETE /api/fieldplanner/view`). Only known tiles, views and zooms are kept.
  It never changes what somebody may see: a stored tile or view the person does not have is
  ignored.
- **Views of the schedule.** A team member switches between "Only me" (one line), "Team" (the
  internal people, below them the externals of the team) and "My projects" (one line per project
  or cost center the person has, with the role there, and a line for vacation and training). A
  lead, and a master admin who reads, switch between "Team" and "By project": every project a
  block, below it the people of the team planned there and the positions nobody is on yet; a
  click on an empty spot plans in that project. In "Team" the lead drags a name to put the lines
  in an own order, inside the internal people and inside the externals.
- **Updates** (`PlanUpdate`, table `Updates`). Written when a lead plans a person, changes days,
  target of their assignment, takes them off or removes it, also by a confirmed
  milestone move; not for a change of the note alone and not for what a person does to the own
  assignment. The person sees them in the tile "Updates" and as a notice at the top of the
  schedule until "Mark as read" (`GET /api/fieldplanner/updates`, `POST …/updates/read`);
  listed for 90 days. A notice keeps project and days itself, so it stays readable after the
  position is gone. No email.
- **A moved milestone.** Milestones stay at the project. Team Planner only remembers, per
  department and project, the dates it last planned with (`MilestoneBasis`, written when the
  department first plans in the project). When a date differs from that, the lead sees a
  proposal on the start page and above the schedule
  (`GET /api/fieldplanner/departments/{id}/milestone-proposals`): positions that start on or
  after the old date move as a whole by the same days, positions that run across it end later
  or earlier (never before their first day), positions that ended before it stay
  (`Planning.Shifted`). The lead unticks positions to leave them out and confirms, or leaves
  everything as it is; either way the new date becomes the remembered one. A new or removed
  milestone, and a date that touches no position, are taken over silently.
- **Excel** (leads): `…/departments/{id}/schedule.xlsx` with the sheets "Assignments" (one row
  per position) and "Weeks" (planned days per person and week, 53 weeks from the week shown),
  and `…/departments/{id}/utilisation.xlsx` (one row per week: heads, days, percent; also for
  master admins and the leads of other departments, who read every utilisation plan). English
  headers like the other exports; no travel data.
- **Phone layout.** The tiles in one column, the name column of the schedule narrower, the
  schedule opening at the current week, tools wrapping. Team Planner is part of the installed
  web app; not in the native apps.
- **Audit**: every change of the plan is recorded as `fieldplanner.plan.changed`, a confirmed
  milestone move with the milestone as its reason.

## Data model

New tables in schema `fieldplanner`; every row carries the tenant id and, where it belongs to a
department, the department id.

| Table | Main fields | Filled by |
| --- | --- | --- |
| `PlannedPerson` | one per person in the installation: either a user, or for a person without access name and company, later the email of an invitation | lead |
| `TeamMember` | planned person, department (the team), function code, role label | lead |
| `WbsElement` | project, account, plant suffix | lead, in the project |
| `CostCenter` | department, number, name, short code | lead; empty at start |
| `Assignment` | planned person (empty on a position nobody is on yet), kind (work, vacation, training), WBS element or cost center (work only), function code with one or several trades, first day, last day, share, days per week (5, 6, 7), status, note; the job type and the standard tasks chosen for the position from 2026-12-03 to 2026-12-07 (stored only, see "No job types") | lead plans, team member refines |
| `Stay` | assignment, arrival day and means of arrival, departure day and means of departure (car, flight, public transport), hours out and back, accommodation (name, place), position; several per assignment | team member |
| `Travel` | the travel data until 2026-12-03, one per assignment; copied to `Stay`, no longer used | (none) |
| `ChangeRecord` | assignment, who, when, before, after, seen by lead | automatic |
| `StandardTask` | department, title, phase, relative to first/last day, days, pre-selected | lead; empty at start |
| `TaskSet`, `TaskSetEntry` | department, name, standard tasks | lead; empty at start |
| `ProjectStandardTask` | project, department, standard task | lead, per project |
| `PlannerTask` | project, person, title, phase, due day, done, note; from a standard task or individual | created when planning or given by the lead |
| `PlannerTaskFile` | task, stored file, who attached it and when | the person whose task it is, lead |
| `WbsAccount`, function code parts (function, field; the plant part is a standard trade) | global code lists | pre-filled, kept by master admins |
| `CalendarFeed` | planned person, token hash, created, revoked | team member |
| `PersonalView` | user, order and visibility of the tiles, view, zoom, filters, order of lines | each person |
| `Update` | planned person, assignment, what changed, when, read | automatic |
| `MilestoneBasis` | department, project, the milestone dates the department last planned with (no milestone list of its own) | automatic |
| `DepartmentSettings` | active (set by a master admin only), working days per week, default share | master admin activates, lead keeps the rest |

Changes to existing tables (additive):

| Table | Change | Why |
| --- | --- | --- |
| `projects.Project` | flag `InUse` ("used outside Team Planner"), true for every existing project | a project created in Team Planner stays hidden elsewhere until it is taken over |
| `projects.Project` | customer initials (the leading entity of the first build is unused since 2026-12-03) | shared project data |

No table for milestones: `Project.Milestones` exists (one place for every piece of information,
docs/architecture.md).

## Rework after Franz's review (2026-12-03)

Franz looked through the first build on 2026-12-02 and asked for a simpler, faster planning. The
agreed way: a click model first, the real pages after his word ("Setze alles um"). What changed
against the sections above is written into them; in short:

- Project number in two fields shown as one, no leading company; short name falls back to the
  first two letters of the customer; one colour per project; menu "Projects" above "Team"; no
  function code under the names in the schedule (externals show their company).
- Plants as a pick list with own entries, nothing pre-selected: a new position no longer takes
  the plants of the person.
- 42 WBS accounts and the plant suffixes from the planning workbook.
- Standard trades: "ASU" added (Utilities); three entries added by hand and not wanted any more
  were taken off the saved list by the migration. Projects keep their trades.

### Package 3: several stays per assignment

Franz (2026-12-03): a team member can have several arrivals and departures within one
project and sets them up themselves; that splits the bar in the schedule, the assignment is
still one. Built as described under "Refinement by the team member": table
`fieldplanner.Stays`, the list of stays in the opened assignment with "+ Another arrival and
departure", split bars in every view of the plan.

### Package 4: tasks overview, attachments, Set-up in tabs

Franz (2026-12-03): an overview of all tasks per project and per person, a click for more;
documents and pictures on tasks; projects and team members show their tasks and tasks are given
from there; the settings of the standard tasks belong under Set-up, which has several tabs, most
of them for the master admin only. Built as described under "Planning tasks" and "Set-up":
column `Note` on `fieldplanner.Tasks`, table `fieldplanner.TaskFiles` (migration
`FieldPlannerTaskFiles`), pages `Tasks.tsx`, `TasksPage.tsx`, `TaskStandards.tsx` and
`SetupPage.tsx`.

## Open points

- **No overview of the staffing per project** (positions, filled, open per function) and **no
  part time** (Franz, 2026-12-02).
- **No check of the qualification** (Franz, 2026-12-02): a person can be put on any position,
  whatever their own function code says; no hint.
- **No import from Persoplan** (Franz, 2026-12-02): the plan starts empty; existing workbooks are
  not read in.
- **Installable like the rest** (Franz, 2026-12-02): Team Planner is part of the installed web
  app (My account > Install app, `docs/apps.md`) on phones and on computers, with a layout for
  phones. Whoever installed the app has both and switches with the button at the top; an app
  installed from `/fieldplanner` starts there. Not in the native apps and not offline at first.
- Project numbers already in the installation are not rewritten; a number that does not have
  the Persoplan format gets a hint, because its WBS codes would not match SAP.
- A lead reads, like a team member, only the own department and the projects its team is
  planned in. That is derived from the rule for team members; Franz has not said it for leads.
- Two leads could still enter the same person without access twice under different spellings.
  The search before adding is the only guard; a master admin can merge two entries.

## Changes after the UX review of 2026-12-07

Decided by Franz on 2026-12-07 after a full test of all roles on desktop and phone:

- **Phone menu**: the bar at the bottom shows the first five entries and "More", which opens
  the rest in a sheet. On a phone only the basics are needed; the rest is done on a laptop.
- **Schedule**: the text of a bar that is cut at the left edge starts where the bar comes into
  view, and the month stays readable. The mark for missing travel data is shown only for
  assignments that are running or start within four weeks (`travelDue`), and the dashboard
  counts the same. Legend and tips are folded away below the plan.
- **Undo**: after a bar was moved or stretched a notice "Saved: … · Undo" stays for seven
  seconds. "Saved" after travel data and days is a green confirmation.
- **Trainings of the team** are one table, a line per person (by name) and a column per
  training; "+" gives a training, "×" takes it away, a date is saved as it is entered. Nothing
  re-sorts after saving. The lead's dashboard lists "Trainings expired or without date" under
  "To clear up".

Second round, decided by Franz on 2026-12-07 (late evening):

- **Tasks of a department** are grouped, by person or by project (a switch), each group folds
  and shows its counters; with more than twelve tasks the groups start folded. On the page of a
  project they are grouped by person, on the page of a person by project.
- **Due today at the earliest**: a standard task given today is never due before today
  (`PlannerTaskService.NotBeforeToday`), so planning at short notice creates no tasks that are
  overdue at once. A task that was not overdue does not become overdue because its position
  moved. A due day typed by the lead is taken as typed.
- **Tiles of the lead's dashboard** lead to what they count: "On site today" and "Absent today"
  unfold the names below the tiles (`dayPeople`), "Open positions" opens the first open position
  in the schedule.
- **"Add myself"** on the team page, for a lead who is not in the own team yet.
- **Phone**: the team is a card per person, the name column of the schedule is slimmer and its
  filter has a line of its own, the top bar shows "Team Planner" in full (sign-out is a sign).
- **Small things**: the first stay of the travel data starts with the first and last day of
  the assignment; a date typed for a milestone ticks it; the line of the view "My projects" is
  called "Vacation, training and office"; a team member's trainings stand only in the tile "My
  trainings". The due day of a "once per project" task still does not follow its position
  (Franz: leave it).

