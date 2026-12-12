# Deployment

Team Planner runs as a second web app in the resource group of OpTasks (Brazil South), on the
same App Service plan and against the same database ([decisions/0001](decisions/0001-separate-app.md)).
Nothing of OpTasks changes when it is deployed.

## 1. Entra ID: directory, app registration, people

Today an own directory of Team Planner; later the Dürr directory (then only steps 1.2 and 1.3 are
done there and the three settings are changed).

1. **Directory.** Azure portal > Microsoft Entra ID > Manage tenants > Create > Microsoft Entra ID.
   Note its **Tenant ID** (Overview).
2. **App registration** in that directory: App registrations > New registration, name
   "Team Planner", "Accounts in this organizational directory only", redirect URI (Web)
   `https://<address of Team Planner>/signin-oidc` (the template prints it as `signInRedirectUri`;
   before the own address exists: `https://app-teamplanner-<env>-<…>.azurewebsites.net/signin-oidc`).
   Then:
   - Overview: note the **Application (client) ID**.
   - Authentication: front-channel logout URL may stay empty; no implicit grant.
   - Certificates & secrets > New client secret (e.g. 24 months): copy the **value** at once.
   - Token configuration > Add optional claim > ID > `email`.
3. **People.** Users > New user for each person, with **Email** (Properties > Contact
   information) set to the address of their OpTasks account. That address decides who they are in
   Team Planner; somebody without an active OpTasks account with that address is refused.

## 2. Azure resources

Deploy `infra/main.bicep` (or `infra/portal/teamplanner-azure-template.json` through "Deploy a
custom template" in the portal) into the **resource group of OpTasks**, with the same
`environmentName` as OpTasks (e.g. `prod`). Parameters: the OpTasks address, the tenant id, client
id and client secret from step 1, an OpTasks key API key with the scope "people" (OpTasks: Admin >
API keys; optional, without it the open OpTasks tasks are not shown) and the sender address of the
reminder emails (the one OpTasks uses). The client secret and the key go into the Key Vault of
OpTasks as `teamplanner-entra-client-secret` and `teamplanner-optasks-api-key`; the app may read
these two secrets only.

The template creates the web app `app-teamplanner-<env>-<…>` with its managed identity,
Application Insights, platform logs into the OpTasks Log Analytics workspace, and the roles:
blob read/write on the container `media`, Storage Blob Delegator (short-lived download links),
the two secrets, and sending email through Communication Services.

## 3. Database access

The app signs in to the database with its managed identity. A member of the SQL admin group
runs once in the query editor of the database `ppm` (the user name is the web app name, output
`databaseUser`):

```sql
CREATE USER [app-teamplanner-prod-xxxx] FROM EXTERNAL PROVIDER;
-- Its own tables: everything, including creating tables in its schema (migrations).
GRANT SELECT, INSERT, UPDATE, DELETE, ALTER, REFERENCES ON SCHEMA::fieldplanner TO [app-teamplanner-prod-xxxx];
GRANT CREATE TABLE TO [app-teamplanner-prod-xxxx];
-- OpTasks: read people, departments and standards; projects of the register; attachment records.
GRANT SELECT ON [identity].[Users] TO [app-teamplanner-prod-xxxx];
GRANT SELECT ON [identity].[Companies] TO [app-teamplanner-prod-xxxx];
GRANT SELECT ON [identity].[Departments] TO [app-teamplanner-prod-xxxx];
GRANT SELECT ON [identity].[DepartmentHeads] TO [app-teamplanner-prod-xxxx];
GRANT SELECT ON [organization].[ProjectStandards] TO [app-teamplanner-prod-xxxx];
GRANT SELECT, INSERT, UPDATE ON [projects].[Projects] TO [app-teamplanner-prod-xxxx];
GRANT SELECT, INSERT ON [files].[StoredFiles] TO [app-teamplanner-prod-xxxx];
```

## 4. App and migrations

1. Take the package `teamplanner-app` of a green CI run on `main` (GitHub > Actions > CI > the
   run > Artifacts) and deploy it, e.g. in Cloud Shell:
   `az webapp deploy -g <resource group> -n app-teamplanner-<…> --src-path teamplanner-app.zip --type zip`.
   If the command waits at "Starting the site", `https://<address>/health/version` shows whether
   the new build already runs.
2. SSH (App Service > SSH) and run `cd /home/site/wwwroot && dotnet TeamPlanner.Api.dll migrate`.
   The first run prints "Took over the existing Team Planner tables of OpTasks" and then applies
   the newer migrations (`AddAuditEvents`). It never changes OpTasks tables.
3. Open Team Planner and sign in with a person of step 1.3.

**Updates** later: maintenance mode (app setting `Maintenance__Enabled=true`), deploy, `migrate`,
maintenance mode off. Migrations only add; a backup of the database comes from OpTasks'
backups (same database).

## Own address (optional)

Like OpTasks: a CNAME (e.g. `teamplanner.durr.com.br`) to the web app, custom domain with a
managed certificate in App Service, then the parameter `publicBaseUrl` and the redirect URI of the
app registration changed to the new address.
