# Architecture

- **Server** `server/src/TeamPlanner.Api` (ASP.NET Core, .NET 10, EF Core on Azure SQL). Serves
  the REST API under `/api` and the built web client (`wwwroot`) for every other path.
  - `Planner/` the function: services, endpoints, permission rules (`Permissions.cs`), domain.
  - `OpTasks/` the OpTasks tables it reads (excluded from its migrations), the project register,
    the client of the OpTasks key API (open tasks).
  - `Hosting/` start-up, Entra ID sign-in (`SignIn.cs`), middleware, `migrate` command.
  - `Data/` the `PlannerDbContext` and the migrations (history `fieldplanner.__TeamPlannerMigrations`).
  - `Files/`, `Notifications/`, `Audit/` blob storage, email (training reminders), audit log.
- **Web client** `web/` (React, TypeScript, Vite), English, Portuguese (Brazil), Spanish.
- **Infrastructure** `infra/main.bicep`: the web app and its roles, in the resource group of OpTasks.

How the parts fit with OpTasks: [decisions/0001](decisions/0001-separate-app.md). The function:
[team-planner.md](team-planner.md). Deployment: [deployment.md](deployment.md).

## Local development

1. SQL Server in Docker: `docker run -d --name ppmsql -e ACCEPT_EULA=Y -e MSSQL_SA_PASSWORD=Local-dev-only-1 -p 1433:1433 mcr.microsoft.com/mssql/server:2022-latest`.
2. Create the OpTasks tables: run OpTasks' own `migrate` against the database `ppm`
   (`server/tests/TeamPlanner.Api.Tests/Infrastructure/OpTasksTables.sql` holds the tables Team
   Planner needs, for a database without OpTasks).
3. `cd server && dotnet run --project src/TeamPlanner.Api -- migrate`, then
   `ASPNETCORE_URLS=http://localhost:5090 dotnet run --project src/TeamPlanner.Api`.
4. `cd web && npm ci && npm run dev`, open http://localhost:5174. Without Entra ID settings the
   development sign-in by email is offered (Development environment only).

Tests: `cd server && dotnet test` (starts SQL Server in Docker), `cd web && npm test`.
