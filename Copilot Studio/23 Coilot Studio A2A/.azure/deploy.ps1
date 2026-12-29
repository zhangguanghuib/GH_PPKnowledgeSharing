param(
    [Parameter(Mandatory)]
    [ValidateNotNullOrEmpty()]
    [string]$ModelEndpoint,
    [string]$AzureConfigDirectory
)

$ErrorActionPreference = 'Stop'
$modelUri = $null
if (-not [Uri]::TryCreate($ModelEndpoint, [UriKind]::Absolute, [ref]$modelUri) -or
    $modelUri.Scheme -ne 'https' -or
    -not $modelUri.AbsolutePath.EndsWith('/openai/v1/', [StringComparison]::Ordinal) -or
    $modelUri.Query -ne '' -or $modelUri.Fragment -ne '' -or $modelUri.UserInfo -ne '') {
    throw 'ModelEndpoint must be a trusted HTTPS OpenAI base ending /openai/v1/.'
}
if ($AzureConfigDirectory) {
    $env:AZURE_CONFIG_DIR = $AzureConfigDirectory
}
$state = Get-Content -Raw (Join-Path $PSScriptRoot 'deployment.json') | ConvertFrom-Json
$publishPath = Join-Path $PSScriptRoot 'publish'
$zipPath = Join-Path $PSScriptRoot 'connectivity-agent.zip'
if (-not (Test-Path (Join-Path $publishPath 'ConnectivityAgent.dll'))) {
    throw 'Publish the Release linux-x64 application before deployment.'
}

$common = @('--subscription', $state.subscriptionId, '--resource-group', $state.resourceGroup, '--name', $state.webAppName)
& az webapp config appsettings set @common --settings `
    "Agent__TenantId=$($state.tenantId)" `
    "Agent__Audience=$($state.apiApplicationId)" `
    "Agent__PublicUrl=$($state.publicUrl)" `
    'Agent__RequiredScope=access_as_user' `
    "Agent__ModelEndpoint=$ModelEndpoint" `
    'Agent__ModelDeployment=gpt-chat-latest' `
    'Agent__ExecutionTimeoutSeconds=60' `
    'Agent__MaxOutputTokens=512' `
    'Agent__MaxRequestBodyBytes=32768' `
    'ASPNETCORE_ENVIRONMENT=Production' `
    --output none
if ($LASTEXITCODE -ne 0) { throw 'Failed to configure application settings.' }

& az webapp config set @common --startup-file 'dotnet ConnectivityAgent.dll' --output none
if ($LASTEXITCODE -ne 0) { throw 'Failed to configure the startup command.' }

& az webapp cors add @common --allowed-origins https://copilotstudio.preview.microsoft.com --output none
if ($LASTEXITCODE -ne 0) { throw 'Failed to configure the discovery origin.' }

Compress-Archive -Path (Join-Path $publishPath '*') -DestinationPath $zipPath -Force
& az webapp deploy @common --src-path $zipPath --type zip --track-status false --output none
if ($LASTEXITCODE -ne 0) { throw 'App Service deployment failed.' }
Write-Output "Deployment completed: $($state.publicUrl)"
