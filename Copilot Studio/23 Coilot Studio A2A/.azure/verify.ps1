param([string]$AzureConfigDirectory)

$ErrorActionPreference = 'Stop'
if ($AzureConfigDirectory) {
    $env:AZURE_CONFIG_DIR = $AzureConfigDirectory
}
$state = Get-Content -Raw (Join-Path $PSScriptRoot 'deployment.json') | ConvertFrom-Json
$base = $state.publicUrl

function Read-ResponseJson {
    param($Response)
    $text = if ($Response.Content -is [byte[]]) {
        [Text.Encoding]::UTF8.GetString($Response.Content)
    } else {
        $Response.Content
    }
    return ($text | ConvertFrom-Json)
}

$health = Invoke-RestMethod -Uri "$base/health" -TimeoutSec 30
if ($health.status -ne 'ok') { throw 'Health check failed.' }
$cardResponse = Invoke-WebRequest -Uri "$base/a2a/.well-known/agent-card.json" `
    -Headers @{ Origin = 'https://copilotstudio.preview.microsoft.com' } -TimeoutSec 30
$card = Read-ResponseJson $cardResponse
if ($cardResponse.Headers['Access-Control-Allow-Origin'] -ne 'https://copilotstudio.preview.microsoft.com') {
    throw 'Copilot Studio discovery CORS check failed.'
}
if ($card.protocolVersion -ne '0.3.0' -or $card.preferredTransport -ne 'JSONRPC' -or $card.url -ne "$base/a2a") {
    throw 'The card does not advertise the expected A2A 0.3.0 JSON-RPC endpoint.'
}
$anonymous = Invoke-WebRequest -Method Post -Uri "$base/a2a" `
    -ContentType application/json -Body '{}' -SkipHttpErrorCheck -TimeoutSec 30
if ([int]$anonymous.StatusCode -ne 401) {
    throw "Anonymous agent execution must return 401, got $([int]$anonymous.StatusCode)."
}

$token = & az account get-access-token --subscription $state.subscriptionId `
    --scope $state.scope --query accessToken --output tsv
if ($LASTEXITCODE -ne 0 -or -not $token) {
    throw 'Unable to obtain a delegated verification token.'
}
try {
    $request = @{
        jsonrpc = '2.0'
        id = [guid]::NewGuid().ToString()
        method = 'message/send'
        params = @{
            message = @{
                kind = 'message'
                messageId = [guid]::NewGuid().ToString()
                role = 'user'
                parts = @(@{ kind = 'text'; text = 'Reply with the single word CONNECTED.' })
            }
        }
    } | ConvertTo-Json -Depth 8
    $response = Invoke-WebRequest -Method Post -Uri "$base/a2a" `
        -Headers @{ Authorization = "Bearer $token" } -ContentType application/json `
        -Body $request -TimeoutSec 90
    $result = Read-ResponseJson $response
    $answer = ($result.result.parts | ForEach-Object { $_.text }) -join ''
    if ($result.error -or $result.result.kind -ne 'message' -or $result.result.role -ne 'agent' -or $answer.Trim() -ne 'CONNECTED') {
        throw 'Authenticated A2A execution did not return the expected model answer.'
    }
} finally {
    $token = $null
}

$verification = [ordered]@{
    verifiedAtUtc = [DateTime]::UtcNow.ToString('o')
    publicUrl = $base
    protocolVersion = '0.3.0'
    discovery = 'passed'
    discoveryCors = 'passed'
    anonymousExecution = 'rejected with 401'
    authenticatedModelExecution = 'CONNECTED'
    modelDeployment = $state.modelDeployment
    copilotStudioDelegation = 'not yet verified'
}
$verification | ConvertTo-Json | Set-Content (Join-Path $PSScriptRoot 'verification.json') -Encoding utf8
$verification | ConvertTo-Json
