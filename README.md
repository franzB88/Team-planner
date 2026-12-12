# Team Planner

Staff planning for the departments of Dürr Brasil: who is at which customer when, on which WBS
element or cost center, with which tasks; utilisation, trainings and measuring instruments.
It runs next to OpTasks Brasil and uses its people, departments and projects.

- What it does: [docs/team-planner.md](docs/team-planner.md)
- How it fits with OpTasks (same database, Entra ID sign-in): [docs/decisions/0001-separate-app.md](docs/decisions/0001-separate-app.md)
- Code layout and local development: [docs/architecture.md](docs/architecture.md)
- Azure and Entra ID set-up, updates: [docs/deployment.md](docs/deployment.md)
- Conventions: [docs/conventions.md](docs/conventions.md)

| Folder | Content |
| --- | --- |
| `server/` | ASP.NET Core API (.NET 10) and its tests |
| `web/` | React web client |
| `infra/` | Bicep template of the web app (portal copy in `infra/portal/`) |

Proprietary; see [LICENSE](LICENSE).
