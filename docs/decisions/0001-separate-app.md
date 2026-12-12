# 0001 – Team Planner as an app of its own next to OpTasks

Date: 2026-12-10 (Franz: "Den Team Planner bitte komplett trennen. Zwei separate Apps.";
"Team Planner Entra ID vorsehen. OpTasks unabhängig ohne Entra erstmal"; "Vielleicht erstmal als
eigenes Entra-Verzeichnis").

## Context
Team Planner was built as a module of OpTasks (OpTasks ADR 0010) and removed from it again on
2026-12-10 (OpTasks ADR 0011, PR #268): Dürr IT reviews OpTasks, and a smaller, single-purpose app
is easier to review. Its tables (schema `fieldplanner`) stayed in the OpTasks database with every
row. Franz wants to host it later in the same Azure subscription, keep its data, and have no
logins of its own.

## Decision
- **Own repository, own web app, same database.** This repository holds Team Planner only. It runs
  as a second web app on the App Service plan of OpTasks and uses the OpTasks database: its own
  tables in the schema `fieldplanner` (taken over with their rows, see below) and, read only, the
  people, companies, departments and projects of OpTasks. One place per information stays the
  rule: nothing of OpTasks is copied.
- **Sign-in with Microsoft Entra ID only.** For now an own Entra directory (tenant) that Franz
  keeps; later the Dürr directory, by changing three settings (`Entra__TenantId`,
  `Entra__ClientId`, the client secret). Only accounts of that one directory can sign in. The
  email of the sign-in (claim `email`, else `preferred_username`) must belong to exactly one
  active OpTasks account; that account is the person. OpTasks itself keeps its own sign-in
  without Entra ID.
- **What Team Planner writes in OpTasks tables:** projects of the register (`projects.Projects`
  with `InUse = false`, and their milestones) as before the split, and the file records of task
  attachments (`files.StoredFiles`, blobs in the container `media`). Nothing else.
- **Open OpTasks tasks** come through the OpTasks key API (scope "people") and open in OpTasks.
- **Accounts are made in OpTasks.** "Give access" in Team Planner links an entry without access to
  an existing OpTasks account; Team Planner sends no invitations.
- **Taking the tables over.** The first migration (`Baseline`) is exactly the 24 tables OpTasks
  had created. On the first `migrate` the app finds them and marks `Baseline` as applied in its
  own history table `fieldplanner.__TeamPlannerMigrations` instead of creating them; the later
  migrations (first `AddAuditEvents`) run as usual. A new, empty database gets all tables.

## Consequences
- A column change in one of the OpTasks tables Team Planner maps needs a matching change here
  (the tests carry a copy of their definition, `OpTasksTables.sql`).
- The app's database user gets rights on the schema `fieldplanner` and only the listed rights on
  OpTasks tables (docs/deployment.md).
- Somebody without an OpTasks account cannot use Team Planner; external people without access are
  still planned as entries without access.
