// Team Planner on Azure (docs/deployment.md). Deployed into the resource group of OpTasks: it uses the
// App Service plan, the SQL database, the storage account, the Key Vault, Communication Services
// and the Log Analytics workspace that the OpTasks template created there (their names are
// computed the same way), and adds only its own web app with its identity and roles.

@description('Short environment name, the same as the OpTasks deployment in this resource group (e.g. prod).')
param environmentName string

@description('Azure region; Brazil South keeps personal data in Brazil (LGPD).')
param location string = 'brazilsouth'

@description('Public address of Team Planner, e.g. https://teamplanner.durr.com.br. Empty: the azurewebsites.net address.')
param publicBaseUrl string = ''

@description('Public address of OpTasks, e.g. https://optasks.durr.com.br: links to open tasks and the key API.')
param opTasksBaseUrl string

@description('Directory (tenant) id of the Entra ID directory people sign in with (today an own directory of Team Planner).')
param entraTenantId string

@description('Application (client) id of the app registration of Team Planner in that directory.')
param entraClientId string

@secure()
@description('Client secret of that app registration. Stored in Key Vault; the app reads it from there.')
param entraClientSecret string

@secure()
@description('A key of the OpTasks key API with the scope "people" (OpTasks: Admin > API keys), for the open OpTasks tasks. Empty: they are not shown.')
param opTasksApiKey string = ''

@description('Sender of the training reminder emails, e.g. optasks@durr.com.br (a sender OpTasks already has).')
param emailSenderAddress string

@description('Send the training reminder emails.')
param remindersEnabled bool = true

@description('Create the role assignments (needs Owner or User Access Administrator on the resource group).')
param assignRoles bool = true

var suffix = '${environmentName}-${uniqueString(resourceGroup().id)}'
var tags = {
  app: 'teamplanner'
  environment: environmentName
}

// ---------- What OpTasks created in this resource group ----------

resource plan 'Microsoft.Web/serverfarms@2023-12-01' existing = {
  name: 'asp-ppm-${suffix}'
}

resource sqlServer 'Microsoft.Sql/servers@2023-08-01-preview' existing = {
  name: 'sql-ppm-${suffix}'
}

resource sqlDb 'Microsoft.Sql/servers/databases@2023-08-01-preview' existing = {
  parent: sqlServer
  name: 'ppm'
}

resource storage 'Microsoft.Storage/storageAccounts@2023-05-01' existing = {
  name: take('stppm${environmentName}${uniqueString(resourceGroup().id)}', 24)
}

resource blobService 'Microsoft.Storage/storageAccounts/blobServices@2023-05-01' existing = {
  parent: storage
  name: 'default'
}

// Attachments of planning tasks are stored like the files of OpTasks, in its container "media".
resource mediaContainer 'Microsoft.Storage/storageAccounts/blobServices/containers@2023-05-01' existing = {
  parent: blobService
  name: 'media'
}

resource vault 'Microsoft.KeyVault/vaults@2023-07-01' existing = {
  name: take('kv-ppm-${suffix}', 24)
}

resource communication 'Microsoft.Communication/communicationServices@2023-04-01' existing = {
  name: 'acs-ppm-${suffix}'
}

resource logs 'Microsoft.OperationalInsights/workspaces@2023-09-01' existing = {
  name: 'log-ppm-${suffix}'
}

// ---------- Team Planner ----------

resource insights 'Microsoft.Insights/components@2020-02-02' = {
  name: 'appi-teamplanner-${suffix}'
  location: location
  kind: 'web'
  tags: tags
  properties: {
    Application_Type: 'web'
    WorkspaceResourceId: logs.id
    DisableIpMasking: false // keep client IPs out of telemetry (LGPD)
  }
}

// Secrets of Team Planner only; the app may read these two and nothing else in the vault.
resource entraSecret 'Microsoft.KeyVault/vaults/secrets@2023-07-01' = {
  parent: vault
  name: 'teamplanner-entra-client-secret'
  properties: { value: entraClientSecret }
}

resource opTasksKeySecret 'Microsoft.KeyVault/vaults/secrets@2023-07-01' = {
  parent: vault
  name: 'teamplanner-optasks-api-key'
  properties: { value: empty(opTasksApiKey) ? 'none' : opTasksApiKey }
}

var webName = 'app-teamplanner-${suffix}'
var defaultUrl = 'https://${webName}.azurewebsites.net'
var baseUrl = empty(publicBaseUrl) ? defaultUrl : publicBaseUrl
var opTasksKeySetting = empty(opTasksApiKey) ? [] : [
  { name: 'OpTasks__ApiKey', value: '@Microsoft.KeyVault(SecretUri=${opTasksKeySecret.properties.secretUri})' }
]

resource web 'Microsoft.Web/sites@2023-12-01' = {
  name: webName
  location: location
  tags: tags
  identity: { type: 'SystemAssigned' }
  properties: {
    serverFarmId: plan.id
    httpsOnly: true
    clientAffinityEnabled: false
    siteConfig: {
      linuxFxVersion: 'DOTNETCORE|10.0'
      alwaysOn: true
      minTlsVersion: '1.2'
      ftpsState: 'Disabled'
      http20Enabled: true
      healthCheckPath: '/health/ready'
      connectionStrings: [
        {
          name: 'Planner'
          type: 'SQLAzure'
          connectionString: 'Server=tcp:${sqlServer.properties.fullyQualifiedDomainName},1433;Database=${sqlDb.name};Authentication=Active Directory Managed Identity;Encrypt=True'
        }
      ]
      appSettings: concat([
        { name: 'ASPNETCORE_ENVIRONMENT', value: 'Production' }
        { name: 'ASPNETCORE_FORWARDEDHEADERS_ENABLED', value: 'true' }
        { name: 'APPLICATIONINSIGHTS_CONNECTION_STRING', value: insights.properties.ConnectionString }
        { name: 'App__PublicBaseUrl', value: baseUrl }
        { name: 'App__OpTasksBaseUrl', value: opTasksBaseUrl }
        { name: 'OpTasks__BaseUrl', value: opTasksBaseUrl }
        { name: 'Entra__TenantId', value: entraTenantId }
        { name: 'Entra__ClientId', value: entraClientId }
        { name: 'Entra__ClientSecret', value: '@Microsoft.KeyVault(SecretUri=${entraSecret.properties.secretUri})' }
        { name: 'Files__Provider', value: 'AzureBlob' }
        { name: 'Files__BlobServiceUri', value: storage.properties.primaryEndpoints.blob }
        { name: 'Email__Provider', value: 'AzureCommunication' }
        { name: 'Email__AzureCommunicationEndpoint', value: 'https://${communication.properties.hostName}' }
        { name: 'Email__SenderAddress', value: emailSenderAddress }
        { name: 'Reminders__Enabled', value: remindersEnabled ? 'true' : 'false' }
        { name: 'Maintenance__Enabled', value: 'false' } // set to true during updates (docs/deployment.md)
      ], opTasksKeySetting)
    }
  }
}

// No user name and password for deployments (FTP and the SCM site).
resource ftpBasicAuth 'Microsoft.Web/sites/basicPublishingCredentialsPolicies@2023-12-01' = {
  parent: web
  name: 'ftp'
  properties: { allow: false }
}

resource scmBasicAuth 'Microsoft.Web/sites/basicPublishingCredentialsPolicies@2023-12-01' = {
  parent: web
  name: 'scm'
  properties: { allow: false }
}

// Platform logs for investigating an incident, in the Log Analytics workspace of OpTasks (90 days).
resource webDiagnostics 'Microsoft.Insights/diagnosticSettings@2021-05-01-preview' = {
  scope: web
  name: 'teamplanner-web-logs'
  properties: {
    workspaceId: logs.id
    logs: [
      { category: 'AppServiceHTTPLogs', enabled: true }
      { category: 'AppServiceConsoleLogs', enabled: true }
      { category: 'AppServiceAuditLogs', enabled: true }
      { category: 'AppServicePlatformLogs', enabled: true }
    ]
  }
}

// ---------- Roles of the app's identity (the database user is created by T-SQL, docs/deployment.md) ----------

var roles = {
  storageBlobDataContributor: 'ba92f5b4-2d11-453d-a403-e96b0029c9fe'
  storageBlobDelegator: 'db58b8e5-c6ad-4a2a-8342-4190687cbf4a'
  keyVaultSecretsUser: '4633458b-17de-408a-b874-0445c86b69e6'
  contributor: 'b24988ac-6180-42a0-ab88-20f7382dd24c'
}

// Read and write blobs in "media" only.
resource mediaRole 'Microsoft.Authorization/roleAssignments@2022-04-01' = if (assignRoles) {
  scope: mediaContainer
  name: guid(mediaContainer.id, web.id, roles.storageBlobDataContributor)
  properties: {
    principalId: web.identity.principalId
    principalType: 'ServicePrincipal'
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', roles.storageBlobDataContributor)
  }
}

// Short-lived download links (user delegation SAS) need the delegation key of the account.
resource delegatorRole 'Microsoft.Authorization/roleAssignments@2022-04-01' = if (assignRoles) {
  scope: storage
  name: guid(storage.id, web.id, roles.storageBlobDelegator)
  properties: {
    principalId: web.identity.principalId
    principalType: 'ServicePrincipal'
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', roles.storageBlobDelegator)
  }
}

resource entraSecretRole 'Microsoft.Authorization/roleAssignments@2022-04-01' = if (assignRoles) {
  scope: entraSecret
  name: guid(entraSecret.id, web.id, roles.keyVaultSecretsUser)
  properties: {
    principalId: web.identity.principalId
    principalType: 'ServicePrincipal'
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', roles.keyVaultSecretsUser)
  }
}

resource opTasksKeyRole 'Microsoft.Authorization/roleAssignments@2022-04-01' = if (assignRoles) {
  scope: opTasksKeySecret
  name: guid(opTasksKeySecret.id, web.id, roles.keyVaultSecretsUser)
  properties: {
    principalId: web.identity.principalId
    principalType: 'ServicePrincipal'
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', roles.keyVaultSecretsUser)
  }
}

// Sending email with Entra ID needs a role on the Communication Services resource, as for OpTasks.
resource communicationRole 'Microsoft.Authorization/roleAssignments@2022-04-01' = if (assignRoles) {
  scope: communication
  name: guid(communication.id, web.id, 'contributor')
  properties: {
    principalId: web.identity.principalId
    principalType: 'ServicePrincipal'
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', roles.contributor)
  }
}

output webAppName string = web.name
output webAppUrl string = baseUrl
@description('Name of the database user to create for the app (docs/deployment.md, "Database access").')
output databaseUser string = web.name
output signInRedirectUri string = '${baseUrl}/signin-oidc'
