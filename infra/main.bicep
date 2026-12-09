// GlowCare on Azure: App Service (Linux) and Azure SQL. Tiers are parameters; choose them for your load and budget.
param location string = resourceGroup().location
param name string = 'glowcare-${uniqueString(resourceGroup().id)}'
param appSkuName string = 'B1'
param sqlSkuName string = 'S0'
param sqlAdminLogin string
@secure()
param sqlAdminPassword string
@description('Base64 of 32 random bytes. Keep a safe copy: uploaded documents cannot be read without it.')
@secure()
param documentKey string
param smtpHost string
param smtpUser string
@secure()
param smtpPassword string
param emailFrom string
param initialAdminEmail string
@secure()
param initialAdminPassword string

resource sql 'Microsoft.Sql/servers@2023-08-01-preview' = {
  name: '${name}-sql'
  location: location
  properties: {
    administratorLogin: sqlAdminLogin
    administratorLoginPassword: sqlAdminPassword
    minimalTlsVersion: '1.2'
  }
}

resource allowAzure 'Microsoft.Sql/servers/firewallRules@2023-08-01-preview' = {
  parent: sql
  name: 'AllowAzureServices'
  properties: { startIpAddress: '0.0.0.0', endIpAddress: '0.0.0.0' }
}

resource db 'Microsoft.Sql/servers/databases@2023-08-01-preview' = {
  parent: sql
  name: 'GlowCare'
  location: location
  sku: { name: sqlSkuName }
}

// Point-in-time restore between the weekly backups.
resource pointInTime 'Microsoft.Sql/servers/databases/backupShortTermRetentionPolicies@2023-08-01-preview' = {
  parent: db
  name: 'default'
  properties: { retentionDays: 14 }
}

// Weekly backups kept for one year.
resource weekly 'Microsoft.Sql/servers/databases/backupLongTermRetentionPolicies@2023-08-01-preview' = {
  parent: db
  name: 'default'
  properties: { weeklyRetention: 'P52W' }
}

resource plan 'Microsoft.Web/serverfarms@2023-12-01' = {
  name: '${name}-plan'
  location: location
  kind: 'linux'
  sku: { name: appSkuName }
  properties: { reserved: true }
}

resource app 'Microsoft.Web/sites@2023-12-01' = {
  name: name
  location: location
  properties: {
    serverFarmId: plan.id
    httpsOnly: true
    siteConfig: {
      linuxFxVersion: 'DOTNETCORE|10.0'
      alwaysOn: true
      minTlsVersion: '1.2'
      ftpsState: 'Disabled'
      healthCheckPath: '/health'
      appSettings: [
        { name: 'ConnectionStrings__GlowCare', value: 'Server=tcp:${sql.properties.fullyQualifiedDomainName},1433;Database=${db.name};User ID=${sqlAdminLogin};Password=${sqlAdminPassword};Encrypt=True' }
        { name: 'Database__MigrateOnStartup', value: 'true' }
        { name: 'AppData', value: '/home/data' }
        { name: 'Documents__Key', value: documentKey }
        { name: 'GlowCare__PublicBaseUrl', value: 'https://${name}.azurewebsites.net' }
        { name: 'ASPNETCORE_FORWARDEDHEADERS_ENABLED', value: 'true' }
        { name: 'Email__Smtp__Host', value: smtpHost }
        { name: 'Email__Smtp__UserName', value: smtpUser }
        { name: 'Email__Smtp__Password', value: smtpPassword }
        { name: 'Email__Smtp__From', value: emailFrom }
        { name: 'InitialAdmin__Email', value: initialAdminEmail }
        { name: 'InitialAdmin__Password', value: initialAdminPassword }
      ]
    }
  }
}

output url string = 'https://${app.properties.defaultHostName}'
