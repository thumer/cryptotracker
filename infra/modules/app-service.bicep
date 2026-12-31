// App Service (Linux) in the existing plan. Serves API and web app.

param name string
param location string
param tags object
param linuxFxVersion string
param appServicePlanId string

@description('Resource ID of the application\'s user-assigned identity.')
param identityId string

@description('Client ID of that identity; the application uses it to sign in to database, Key Vault and e-mail.')
param identityClientId string

param appInsightsConnectionString string
param sqlServerFqdn string
param databaseName string
param keyVaultEndpoint string
param emailEndpoint string
param emailSender string

@description('Azure OpenAI endpoint of the assistant; empty: the application says that the assistant is not set up.')
param assistantEndpoint string

param assistantDeployment string

@description('E-mail address of the first administrator; the account is created at startup if missing.')
param initialAdminEmail string

@description('Own domain, e.g. tracker.example.org; empty: the address <name>.azurewebsites.net.')
param customDomain string

var publicUrl = 'https://${empty(customDomain) ? '${name}.azurewebsites.net' : customDomain}'
var databaseConnectionString = 'Server=tcp:${sqlServerFqdn},1433;Database=${databaseName};Authentication=Active Directory Managed Identity;User Id=${identityClientId};Encrypt=True;TrustServerCertificate=False;Connection Timeout=60;'

resource app 'Microsoft.Web/sites@2023-12-01' = {
  name: name
  location: location
  tags: tags
  kind: 'app,linux'
  identity: {
    type: 'UserAssigned'
    userAssignedIdentities: {
      '${identityId}': {}
    }
  }
  properties: {
    serverFarmId: appServicePlanId
    httpsOnly: true
    clientAffinityEnabled: false
    siteConfig: {
      linuxFxVersion: linuxFxVersion
      alwaysOn: true
      http20Enabled: true
      minTlsVersion: '1.2'
      ftpsState: 'Disabled'
      healthCheckPath: '/api/health'
      appSettings: [
        {
          name: 'APPLICATIONINSIGHTS_CONNECTION_STRING'
          value: appInsightsConnectionString
        }
        {
          // Lets DefaultAzureCredential pick the right identity.
          name: 'AZURE_CLIENT_ID'
          value: identityClientId
        }
        {
          // The App Service front end terminates TLS; this makes the application see the
          // original scheme and client address (secure cookies, rate limiting per address).
          name: 'ASPNETCORE_FORWARDEDHEADERS_ENABLED'
          value: 'true'
        }
        {
          name: 'App__Mode'
          value: 'Normal'
        }
        {
          // Used in links sent by e-mail, as the domain of passkeys and as the address the NAS calls;
          // never derived from request headers in production.
          name: 'App__PublicUrl'
          value: publicUrl
        }
        {
          name: 'App__InitialAdminEmail'
          value: initialAdminEmail
        }
        {
          name: 'ConnectionStrings__Database'
          value: databaseConnectionString
        }
        {
          name: 'KeyVault__Endpoint'
          value: keyVaultEndpoint
        }
        {
          name: 'Email__Endpoint'
          value: emailEndpoint
        }
        {
          name: 'Email__Sender'
          value: emailSender
        }
        {
          name: 'Assistent__Endpoint'
          value: assistantEndpoint
        }
        {
          name: 'Assistent__Deployment'
          value: assistantDeployment
        }
        {
          name: 'TZ'
          value: 'Europe/Vienna'
        }
      ]
    }
  }
}

// Keeps the application's console output (its log) on the App Service file system.
// Without it only startup messages survive and a failure at run time leaves no trace.
resource containerLogs 'Microsoft.Web/sites/config@2023-12-01' = {
  parent: app
  name: 'logs'
  properties: {
    httpLogs: {
      fileSystem: {
        enabled: true
        retentionInDays: 7
        retentionInMb: 100
      }
    }
  }
}

// Publishing happens only through the workflow's Entra sign-in,
// never with user name and password.
resource noFtpCredentials 'Microsoft.Web/sites/basicPublishingCredentialsPolicies@2023-12-01' = {
  parent: app
  name: 'ftp'
  properties: {
    allow: false
  }
}

resource noScmCredentials 'Microsoft.Web/sites/basicPublishingCredentialsPolicies@2023-12-01' = {
  parent: app
  name: 'scm'
  properties: {
    allow: false
  }
}

output id string = app.id
output name string = app.name
output url string = 'https://${app.properties.defaultHostName}'
