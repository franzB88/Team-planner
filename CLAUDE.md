# Instructions for AI assistants working in this repository

- Read `README.md` and the files in `docs/` before making changes; they are the source of truth
  for scope and decisions.
- Write **everything in English**: code, identifiers, comments, commit messages, docs.
- Follow `docs/conventions.md`.
- Team Planner shares the database of OpTasks (`docs/decisions/0001-separate-app.md`): its
  migrations touch only the schema `fieldplanner`; OpTasks tables are mapped with
  `ExcludeFromMigrations` and written only where that decision says.
- Permission rules live in the permission service (`server/src/TeamPlanner.Api/Planner/Permissions.cs`);
  pages never decide from roles.
- Never commit secrets. Configuration comes from environment variables / Azure Key Vault.
- Avoid AGPL/GPL dependencies in anything that is deployed. Prefer MIT, BSD, Apache-2.0.
- When a decision in `docs/` changes, update the doc in the same pull request.
