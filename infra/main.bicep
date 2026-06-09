@description('Environment name (dev, staging, prod)')
@minLength(2)
param env string = 'dev'

@description('Base app name used in resource naming')
@minLength(3)
param appName string = 'ragchatbot'

@description('Azure region')
param location string = resourceGroup().location

@description('Azure region for SQL Server (East US is currently not accepting new SQL servers)')
param sqlLocation string = 'westus2'

@description('SQL Server resource name override (change to avoid naming conflicts)')
param sqlServerName string = 'sql-${appName}-${env}1'

@description('AI Search service name override (globally unique — change if name is taken)')
param searchServiceName string = 'srch-${appName}-${env}'

@description('Object ID of the user/SP running the deployment — granted Key Vault Secrets Officer so they can set secrets after deploy')
param deployerObjectId string

@description('SQL admin username')
param sqlAdminUser string = 'chatbotadmin'

@secure()
@description('SQL admin password — stored in Key Vault, never in params file')
param sqlAdminPassword string

@description('GPT-4o deployment name in your AOAI instance')
param aoaiChatDeployment string = 'gpt-4o'

@description('Embedding deployment name in your AOAI instance')
param aoaiEmbeddingDeployment string = 'text-embedding-ada-002'


// ── Naming convention ────────────────────────────────────────────────────────
var prefix = '${appName}-${env}'
var tags = {
  environment: env
  project: appName
  managedBy: 'bicep'
}

// ── Log Analytics + App Insights ─────────────────────────────────────────────
resource logAnalytics 'Microsoft.OperationalInsights/workspaces@2022-10-01' = {
  name: 'log-${prefix}'
  location: location
  tags: tags
  properties: {
    sku: { name: 'PerGB2018' }
    retentionInDays: 30
  }
}

resource appInsights 'Microsoft.Insights/components@2020-02-02' = {
  name: 'appi-${prefix}'
  location: location
  tags: tags
  kind: 'web'
  properties: {
    Application_Type: 'web'
    WorkspaceResourceId: logAnalytics.id
  }
}

// ── Key Vault ─────────────────────────────────────────────────────────────────
resource keyVault 'Microsoft.KeyVault/vaults@2023-07-01' = {
  name: 'kv-${prefix}'
  location: location
  tags: tags
  properties: {
    sku: { family: 'A', name: 'standard' }
    tenantId: subscription().tenantId
    enableRbacAuthorization: true
    enableSoftDelete: true
    softDeleteRetentionInDays: 7
  }
}

// Secrets stored in Key Vault (values injected at deploy time via --parameters)
resource sqlPasswordSecret 'Microsoft.KeyVault/vaults/secrets@2023-07-01' = {
  parent: keyVault
  name: 'SqlAdminPassword'
  properties: { value: sqlAdminPassword }
}

resource jwtKeySecret 'Microsoft.KeyVault/vaults/secrets@2023-07-01' = {
  parent: keyVault
  name: 'JwtKey'
  properties: { value: uniqueString(subscription().id, prefix, 'jwt') }
}

// ── Azure SQL ─────────────────────────────────────────────────────────────────
resource sqlServer 'Microsoft.Sql/servers@2023-05-01-preview' = {
  name: sqlServerName
  location: sqlLocation
  tags: tags
  properties: {
    administratorLogin: sqlAdminUser
    administratorLoginPassword: sqlAdminPassword
    minimalTlsVersion: '1.2'
    publicNetworkAccess: 'Enabled'
  }
}

resource sqlDb 'Microsoft.Sql/servers/databases@2023-05-01-preview' = {
  parent: sqlServer
  name: 'ChatBotDb'
  location: sqlLocation
  tags: tags
  sku: { name: 'Basic', tier: 'Basic' }
  properties: { collation: 'SQL_Latin1_General_CP1_CI_AS' }
}

resource sqlFirewallAzure 'Microsoft.Sql/servers/firewallRules@2023-05-01-preview' = {
  parent: sqlServer
  name: 'AllowAzureServices'
  properties: { startIpAddress: '0.0.0.0', endIpAddress: '0.0.0.0' }
}

// ── Storage Account (Blob for documents) ─────────────────────────────────────
resource storageAccount 'Microsoft.Storage/storageAccounts@2023-01-01' = {
  name: 'st${replace(prefix, '-', '')}docs'
  location: location
  tags: tags
  sku: { name: 'Standard_LRS' }
  kind: 'StorageV2'
  properties: {
    minimumTlsVersion: 'TLS1_2'
    allowBlobPublicAccess: false
    supportsHttpsTrafficOnly: true
  }
}

resource blobContainer 'Microsoft.Storage/storageAccounts/blobServices/containers@2023-01-01' = {
  name: '${storageAccount.name}/default/documents'
  properties: { publicAccess: 'None' }
}

// ── Azure AI Search ───────────────────────────────────────────────────────────
resource aiSearch 'Microsoft.Search/searchServices@2023-11-01' = {
  name: searchServiceName
  location: location
  tags: tags
  sku: { name: 'basic' }
  properties: {
    replicaCount: 1
    partitionCount: 1
    publicNetworkAccess: 'enabled'
  }
}

// ── Azure OpenAI ──────────────────────────────────────────────────────────────
resource openAI 'Microsoft.CognitiveServices/accounts@2023-10-01-preview' = {
  name: 'aoai-${prefix}'
  location: location
  tags: tags
  kind: 'OpenAI'
  sku: { name: 'S0' }
  properties: {
    customSubDomainName: 'aoai-${prefix}'
    publicNetworkAccess: 'Enabled'
  }
}

resource chatDeployment 'Microsoft.CognitiveServices/accounts/deployments@2023-10-01-preview' = {
  parent: openAI
  name: aoaiChatDeployment
  sku: { name: 'Standard', capacity: 10 }
  properties: {
    model: { format: 'OpenAI', name: 'gpt-4o', version: '2024-11-20' }
  }
}

resource embeddingDeployment 'Microsoft.CognitiveServices/accounts/deployments@2023-10-01-preview' = {
  parent: openAI
  name: aoaiEmbeddingDeployment
  dependsOn: [chatDeployment]
  sku: { name: 'Standard', capacity: 10 }
  properties: {
    model: { format: 'OpenAI', name: 'text-embedding-ada-002', version: '2' }
  }
}

// ── Azure Container Registry ──────────────────────────────────────────────────
resource acr 'Microsoft.ContainerRegistry/registries@2023-07-01' = {
  // @minLength(3) on appName + @minLength(2) on env guarantees ≥7 chars after 'cr' prefix
  #disable-next-line BCP334
  name: 'cr${replace(appName, '-', '')}${replace(env, '-', '')}'
  location: location
  tags: tags
  sku: { name: 'Basic' }
  properties: { adminUserEnabled: false }
}

// ── Container Apps Environment ────────────────────────────────────────────────
resource containerEnv 'Microsoft.App/managedEnvironments@2023-05-01' = {
  name: 'cae-${prefix}'
  location: location
  tags: tags
  properties: {
    appLogsConfiguration: {
      destination: 'log-analytics'
      logAnalyticsConfiguration: {
        customerId: logAnalytics.properties.customerId
        sharedKey: logAnalytics.listKeys().primarySharedKey
      }
    }
  }
}

// ── Static Web App (Frontend) ─────────────────────────────────────────────────
resource staticWebApp 'Microsoft.Web/staticSites@2023-01-01' = {
  name: 'stapp-${prefix}-fe'
  location: 'eastus2'
  tags: tags
  sku: { name: 'Free', tier: 'Free' }
  properties: {}
}

// ── Container App (API) ───────────────────────────────────────────────────────
// Sensitive secrets start empty; update with real values after setting KV secrets:
//   az containerapp secret set -n ca-<prefix>-api -g <rg> \
//     --secrets aoai-api-key=<val> search-api-key=<val> storage-conn-str=<val>
resource apiContainerApp 'Microsoft.App/containerApps@2023-05-01' = {
  name: 'ca-${prefix}-api'
  location: location
  tags: tags
  identity: { type: 'SystemAssigned' }
  properties: {
    managedEnvironmentId: containerEnv.id
    configuration: {
      ingress: {
        external: true
        targetPort: 8080
        transport: 'http'
      }
      secrets: [
        { name: 'sql-password', value: sqlAdminPassword }
      ]
    }
    template: {
      containers: [
        {
          name: 'api'
          image: 'mcr.microsoft.com/azuredocs/containerapps-helloworld:latest'
          resources: { cpu: json('0.5'), memory: '1Gi' }
          env: [
            { name: 'ASPNETCORE_ENVIRONMENT', value: 'Production' }
            { name: 'ASPNETCORE_URLS', value: 'http://+:8080' }
            { name: 'ApplicationInsights__InstrumentationKey', value: appInsights.properties.InstrumentationKey }
            { name: 'Jwt__Key', value: uniqueString(subscription().id, prefix, 'jwt') }
            { name: 'Jwt__Issuer', value: 'chatbot-api' }
            { name: 'Jwt__Audience', value: 'chatbot-client' }
            { name: 'ConnectionStrings__DefaultConnection', value: 'Server=${sqlServer.properties.fullyQualifiedDomainName},1433;Database=ChatBotDb;User Id=${sqlAdminUser};Password=${sqlAdminPassword};TrustServerCertificate=True' }
            { name: 'AzureOpenAI__Endpoint', value: openAI.properties.endpoint }
            { name: 'AzureOpenAI__ApiKey', value: '' }
            { name: 'AzureOpenAI__ChatDeployment', value: aoaiChatDeployment }
            { name: 'AzureOpenAI__EmbeddingDeployment', value: aoaiEmbeddingDeployment }
            { name: 'AzureStorage__ConnectionString', value: '' }
            { name: 'AzureStorage__ContainerName', value: 'documents' }
            { name: 'AzureSearch__Endpoint', value: 'https://${aiSearch.name}.search.windows.net' }
            { name: 'AzureSearch__ApiKey', value: '' }
            { name: 'AzureSearch__IndexName', value: 'rag-documents' }
            { name: 'Cors__AllowedOrigins__0', value: 'https://${staticWebApp.properties.defaultHostname}' }
          ]
        }
      ]
      scale: { minReplicas: 0, maxReplicas: 2 }
    }
  }
}

// ── RBAC: Container App → Key Vault Secrets User ──────────────────────────────
var kvSecretsUserRoleId = '4633458b-17de-408a-b874-0445c86b69e6'

resource kvRoleAssignment 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(keyVault.id, apiContainerApp.id, kvSecretsUserRoleId)
  scope: keyVault
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', kvSecretsUserRoleId)
    principalId: apiContainerApp.identity.principalId
    principalType: 'ServicePrincipal'
  }
}

// ── RBAC: Deployer → Key Vault Secrets Officer (allows setting secrets post-deploy) ──
var kvSecretsOfficerRoleId = 'b86a8fe4-44ce-4948-aee5-eccb2c155cd7'

resource kvDeployerRoleAssignment 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(keyVault.id, deployerObjectId, kvSecretsOfficerRoleId)
  scope: keyVault
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', kvSecretsOfficerRoleId)
    principalId: deployerObjectId
    principalType: 'User'
  }
}

// ── RBAC: Container App → ACR Pull ────────────────────────────────────────────
var acrPullRoleId = '7f951dda-4ed3-4680-a7ca-43fe172d538d'

resource acrPullRole 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(acr.id, apiContainerApp.id, acrPullRoleId)
  scope: acr
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', acrPullRoleId)
    principalId: apiContainerApp.identity.principalId
    principalType: 'ServicePrincipal'
  }
}

// ── Outputs ───────────────────────────────────────────────────────────────────
output apiUrl string = 'https://${apiContainerApp.properties.configuration.ingress.fqdn}'
output frontendUrl string = 'https://${staticWebApp.properties.defaultHostname}'
output sqlServerFqdn string = sqlServer.properties.fullyQualifiedDomainName
output keyVaultUri string = keyVault.properties.vaultUri
output appInsightsKey string = appInsights.properties.InstrumentationKey
output acrLoginServer string = acr.properties.loginServer
