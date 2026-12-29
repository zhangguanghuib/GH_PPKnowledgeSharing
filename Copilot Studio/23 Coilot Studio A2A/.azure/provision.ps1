param(
    [Parameter(Mandatory)]
    [guid]$SubscriptionId,
    [Parameter(Mandatory)]
    [guid]$TenantId,
    [Parameter(Mandatory)]
    [ValidateNotNullOrEmpty()]
    [string]$WebAppName,
    [Parameter(Mandatory)]
    [ValidateNotNullOrEmpty()]
    [string]$ModelResourceGroup,
    [Parameter(Mandatory)]
    [ValidateNotNullOrEmpty()]
    [string]$ModelAccountName,
    [string]$AzureConfigDirectory,
    [ValidateSet('eastus2', 'eastus', 'centralus', 'westus3')]
    [string]$Region = 'eastus2'
)

$ErrorActionPreference = 'Stop'
if ($AzureConfigDirectory) {
    $env:AZURE_CONFIG_DIR = $AzureConfigDirectory
}

$subscription = $SubscriptionId.ToString()
$tenant = $TenantId.ToString()
$group = 'rg-a2a-connectivity-test'
$appName = $WebAppName
$planName = 'asp-a2a-connectivity-test'
$statePath = Join-Path $PSScriptRoot 'deployment.json'

function Invoke-AzureJson {
    param([string[]]$Arguments)
    $output = & az @Arguments --output json
    if ($LASTEXITCODE -ne 0) {
        throw "Azure CLI failed: $($Arguments[0..1] -join ' ')"
    }
    if ($output) {
        return ($output -join "`n" | ConvertFrom-Json)
    }
}

$account = Invoke-AzureJson @('account', 'show', '--subscription', $subscription)
if ($account.tenantId -ne $tenant) {
    throw 'The target subscription tenant does not match the approved tenant.'
}

if (Test-Path $statePath) {
    $state = Get-Content -Raw $statePath | ConvertFrom-Json -AsHashtable
    if ($state.subscriptionId -ne $subscription -or $state.tenantId -ne $tenant) {
        throw 'Deployment state does not match the approved subscription and tenant.'
    }
    $state.region = $Region
} else {
$existingApi = @(Invoke-AzureJson @(
    'ad', 'app', 'list', '--display-name', 'a2a-connectivity-test-api'
))
if ($existingApi.Count -gt 1) {
    throw 'Multiple matching API registrations exist; select the intended registration explicitly.'
}
$api = if ($existingApi.Count -eq 1) { $existingApi[0] } else {
    Invoke-AzureJson @(
        'ad', 'app', 'create', '--display-name', 'a2a-connectivity-test-api',
        '--sign-in-audience', 'AzureADMyOrg'
    )
}
$scopeId = [guid]::NewGuid().ToString()
$apiUri = "api://$($api.appId)"
$apiSettings = @{
    identifierUris = @($apiUri)
    api = @{
        requestedAccessTokenVersion = 2
        oauth2PermissionScopes = @(@{
            id = $scopeId
            value = 'access_as_user'
            type = 'User'
            isEnabled = $true
            adminConsentDisplayName = 'Invoke the A2A connectivity test agent'
            adminConsentDescription = 'Allow authenticated delegated access to the test agent.'
            userConsentDisplayName = 'Invoke the A2A connectivity test agent'
            userConsentDescription = 'Invoke the test agent on your behalf.'
        })
    }
} | ConvertTo-Json -Depth 10
$apiSettingsPath = Join-Path $PSScriptRoot '.api-registration-request.json'
$apiSettings | Set-Content -Path $apiSettingsPath -Encoding utf8
$null = Invoke-AzureJson @(
    'rest', '--method', 'PATCH',
    '--url', "https://graph.microsoft.com/v1.0/applications/$($api.id)",
    '--headers', 'Content-Type=application/json',
    '--body', "@$apiSettingsPath"
)
$preauthorization = @{
    api = @{
        preAuthorizedApplications = @(@{
            appId = '04b07795-8ddb-461a-bbee-02f9e1bf7b46'
            delegatedPermissionIds = @($scopeId)
        })
    }
} | ConvertTo-Json -Depth 6
$preauthorization | Set-Content -Path $apiSettingsPath -Encoding utf8
$null = Invoke-AzureJson @(
    'rest', '--method', 'PATCH',
    '--url', "https://graph.microsoft.com/v1.0/applications/$($api.id)",
    '--headers', 'Content-Type=application/json',
    '--body', "@$apiSettingsPath"
)
Remove-Item -LiteralPath $apiSettingsPath
$null = Invoke-AzureJson @('ad', 'sp', 'create', '--id', $api.appId)

$permissions = @(@{
    resourceAppId = $api.appId
    resourceAccess = @(@{ id = $scopeId; type = 'Scope' })
}) | ConvertTo-Json -Depth 6 -AsArray
$permissionsPath = Join-Path $PSScriptRoot '.connector-permissions-request.json'
$permissions | Set-Content -Path $permissionsPath -Encoding utf8
$connector = Invoke-AzureJson @(
    'ad', 'app', 'create', '--display-name', 'a2a-connectivity-test-connector',
    '--sign-in-audience', 'AzureADMyOrg',
    '--required-resource-accesses', $permissionsPath
)
Remove-Item -LiteralPath $permissionsPath
$null = Invoke-AzureJson @('ad', 'sp', 'create', '--id', $connector.appId)

$state = [ordered]@{
    subscriptionId = $subscription
    tenantId = $tenant
    resourceGroup = $group
    region = $Region
    appServicePlan = $planName
    webAppName = $appName
    publicUrl = "https://$appName.azurewebsites.net"
    apiApplicationId = $api.appId
    apiApplicationObjectId = $api.id
    connectorApplicationId = $connector.appId
    connectorApplicationObjectId = $connector.id
    scope = "$apiUri/access_as_user"
    authorizationUrl = "https://login.microsoftonline.com/$tenant/oauth2/v2.0/authorize"
    tokenUrl = "https://login.microsoftonline.com/$tenant/oauth2/v2.0/token"
    modelDeployment = 'gpt-chat-latest'
}
$state | ConvertTo-Json | Set-Content -Path $statePath -Encoding utf8
}

$null = Invoke-AzureJson @(
    'group', 'create', '--subscription', $subscription,
    '--name', $group, '--location', 'eastus2',
    '--tags', 'purpose=a2a-connectivity-test'
)
$null = Invoke-AzureJson @(
    'appservice', 'plan', 'create', '--subscription', $subscription,
    '--resource-group', $group, '--name', $planName,
    '--location', $Region, '--sku', 'B1', '--is-linux'
)
$null = Invoke-AzureJson @(
    'webapp', 'create', '--subscription', $subscription,
    '--resource-group', $group, '--plan', $planName,
    '--name', $appName, '--runtime', 'DOTNETCORE:10.0',
    '--https-only', 'true', '--assign-identity'
)
$null = Invoke-AzureJson @(
    'webapp', 'config', 'set', '--subscription', $subscription,
    '--resource-group', $group, '--name', $appName,
    '--always-on', 'true', '--min-tls-version', '1.2',
    '--ftps-state', 'Disabled'
)
$identity = Invoke-AzureJson @(
    'webapp', 'identity', 'show', '--subscription', $subscription,
    '--resource-group', $group, '--name', $appName
)
$modelScope = "/subscriptions/$subscription/resourceGroups/$ModelResourceGroup/providers/Microsoft.CognitiveServices/accounts/$ModelAccountName"
$null = Invoke-AzureJson @(
    'role', 'assignment', 'create', '--subscription', $subscription,
    '--assignee-object-id', $identity.principalId,
    '--assignee-principal-type', 'ServicePrincipal',
    '--role', 'Cognitive Services OpenAI User', '--scope', $modelScope
)
$state['managedIdentityPrincipalId'] = $identity.principalId
$state | ConvertTo-Json | Set-Content -Path $statePath -Encoding utf8
Write-Output "Provisioned $($state.publicUrl). Non-secret configuration: $statePath"
