// Cryptotracker – complete infrastructure of one environment.
// Deployed by the "Deploy infrastructure" workflow into the application's resource group.
// There are no passwords and no keys: all access uses managed identities.
// Data and evidence files lie in the database, so there is no storage account.

targetScope = 'resourceGroup'

@minLength(3)
@maxLength(40)
@description('Environment name. Resource names and the address <name>.azurewebsites.net derive from it.')
param environmentName string

@description('Region of all resources.')
param location string = resourceGroup().location

@description('Name of the existing App Service plan.')
param appServicePlanName string

@description('Resource group of the existing App Service plan.')
param appServicePlanResourceGroup string

@description('Runtime stack of the App Service (Linux).')
param linuxFxVersion string = 'DOTNETCORE|10.0'

@description('Object (principal) ID of the deployer identity. It becomes the Entra administrator of the SQL server so that the workflow can apply migrations and grants.')
param deployerPrincipalId string

@description('Display name of the deployer identity.')
param deployerName string

@description('E-mail address of the first administrator. Personal data: supplied by the workflow from a repository variable, never written into this repository.')
param initialAdminEmail string = ''

@description('Own domain of the application. Set it only once the domain is bound (docs/AUSROLLEN.md); empty: <name>.azurewebsites.net.')
param customDomain string = ''

var compactName = replace(environmentName, '-', '')

// Key Vault names are global, 3–24 characters, letters, digits and single hyphens, ending in a letter or digit.
var keyVaultName = 'kv-${take(compactName, 21)}'

var tags = {
  application: 'cryptotracker'
  environment: environmentName
}

// The application's own identity. User-assigned so that client ID and database user
// stay stable even when the App Service is recreated.
resource appIdentity 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' = {
  name: 'id-${environmentName}-app'
  location: location
  tags: tags
}

module monitoring 'modules/monitoring.bicep' = {
  name: 'monitoring'
  params: {
    environmentName: environmentName
    location: location
    tags: tags
    appPrincipalId: appIdentity.properties.principalId
  }
}

module database 'modules/database.bicep' = {
  name: 'database'
  params: {
    serverName: 'sql-${environmentName}'
    databaseName: compactName
    location: location
    tags: tags
    adminPrincipalId: deployerPrincipalId
    adminName: deployerName
  }
}

module email 'modules/email.bicep' = {
  name: 'email'
  params: {
    environmentName: environmentName
    tags: tags
    appPrincipalId: appIdentity.properties.principalId
    logWorkspaceId: monitoring.outputs.workspaceId
  }
}

module keyVault 'modules/key-vault.bicep' = {
  name: 'key-vault'
  params: {
    name: keyVaultName
    location: location
    tags: tags
    appPrincipalId: appIdentity.properties.principalId
    logWorkspaceId: monitoring.outputs.workspaceId
  }
}

module app 'modules/app-service.bicep' = {
  name: 'app-service'
  params: {
    name: environmentName
    location: location
    tags: tags
    linuxFxVersion: linuxFxVersion
    appServicePlanId: resourceId(appServicePlanResourceGroup, 'Microsoft.Web/serverfarms', appServicePlanName)
    identityId: appIdentity.id
    identityClientId: appIdentity.properties.clientId
    appInsightsConnectionString: monitoring.outputs.appInsightsConnectionString
    sqlServerFqdn: database.outputs.serverFqdn
    databaseName: database.outputs.databaseName
    keyVaultEndpoint: keyVault.outputs.uri
    emailEndpoint: email.outputs.endpoint
    emailSender: email.outputs.sender
    initialAdminEmail: initialAdminEmail
    customDomain: customDomain
  }
}

// The first administrator is also the one who is told when the application is down.
module alerts 'modules/alerts.bicep' = if (!empty(initialAdminEmail)) {
  name: 'alerts'
  params: {
    environmentName: environmentName
    tags: tags
    appId: app.outputs.id
    alertEmail: initialAdminEmail
  }
}

output appName string = app.outputs.name
output appUrl string = app.outputs.url
output sqlServerFqdn string = database.outputs.serverFqdn
output databaseName string = database.outputs.databaseName
output appIdentityName string = appIdentity.name
output appIdentityClientId string = appIdentity.properties.clientId
