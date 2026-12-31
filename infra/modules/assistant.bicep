// The assistant's model: a Foundry resource (Azure AI Services) with one chat deployment.
// No keys: local authentication is off, the application signs in with its managed identity.
// Costs arise only per token; neither the resource nor the deployment has a base fee.

param environmentName string
param tags object

@description('Region of the resource; must offer the model as Data Zone Standard.')
param location string

@description('Principal ID of the application identity; may ask the model and nothing else.')
param appPrincipalId string

@description('Resource ID of the Log Analytics workspace that receives the audit logs.')
param logWorkspaceId string

param model string
param modelVersion string

@description('Rate limit in thousands of tokens per minute. Capacity costs nothing; usage is paid per token.')
param capacityThousandTokensPerMinute int = 50

// Cognitive Services OpenAI User: inference only, no management of deployments.
var openAiUser = '5e0bd9bd-7b93-4f28-af87-19fc36ad61bd'

resource account 'Microsoft.CognitiveServices/accounts@2025-06-01' = {
  name: 'ai-${environmentName}'
  location: location
  tags: tags
  kind: 'AIServices'
  sku: {
    name: 'S0'
  }
  properties: {
    // Needed for sign-in with Entra ID; it is also the host name of the endpoint.
    customSubDomainName: 'ai-${environmentName}'
    disableLocalAuth: true
    publicNetworkAccess: 'Enabled'
    networkAcls: {
      defaultAction: 'Allow'
    }
  }
}

// Data Zone Standard keeps the processing of the calls inside the EU data zone.
resource chat 'Microsoft.CognitiveServices/accounts/deployments@2025-06-01' = {
  parent: account
  name: model
  sku: {
    name: 'DataZoneStandard'
    capacity: capacityThousandTokensPerMinute
  }
  properties: {
    model: {
      format: 'OpenAI'
      name: model
      version: modelVersion
    }
    versionUpgradeOption: 'OnceNewDefaultVersionAvailable'
  }
}

resource appMayAsk 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  scope: account
  name: guid(account.id, appPrincipalId, openAiUser)
  properties: {
    principalId: appPrincipalId
    principalType: 'ServicePrincipal'
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', openAiUser)
  }
}

// Who called what and when, and the metrics. Request and response logs stay off on purpose: they would contain the questions.
resource auditLogs 'Microsoft.Insights/diagnosticSettings@2021-05-01-preview' = {
  scope: account
  name: 'ai-to-log-analytics'
  properties: {
    workspaceId: logWorkspaceId
    logs: [
      {
        categoryGroup: 'audit'
        enabled: true
      }
    ]
    metrics: [
      {
        category: 'AllMetrics'
        enabled: true
      }
    ]
  }
}

output endpoint string = 'https://${account.properties.customSubDomainName}.openai.azure.com/'
output deployment string = chat.name
