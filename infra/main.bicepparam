using './main.bicep'

// Values without any personal or account reference live here.
// Subscription, tenant and the deployer identity come from the GitHub environment in the workflow.

param environmentName = 'humer-cryptotracker'
param appServicePlanName = 'ASP-P0V3-default'
param appServicePlanResourceGroup = 'rg-shared'

param deployerPrincipalId = readEnvironmentVariable('DEPLOYER_PRINCIPAL_ID', '')
param deployerName = readEnvironmentVariable('DEPLOYER_NAME', '')
param initialAdminEmail = readEnvironmentVariable('INITIAL_ADMIN_EMAIL', '')
param customDomain = readEnvironmentVariable('CUSTOM_DOMAIN', '')
