#Requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][uri]$EnvironmentUrl,
    [Parameter(Mandatory)][guid]$ActiveAccountId,
    [Parameter(Mandatory)][guid]$InactiveAccountId,
    [switch]$Baseline
)

$ErrorActionPreference = 'Stop'
$org = $EnvironmentUrl.GetLeftPart([UriPartial]::Authority)
if ($EnvironmentUrl.Scheme -ne 'https' -or $EnvironmentUrl.Host -notmatch '\.crm\d*\.dynamics\.com$') {
    throw 'Provide an HTTPS Dataverse organization URL (for example https://org.crm.dynamics.com).'
}
if ($ActiveAccountId -eq $InactiveAccountId -or $ActiveAccountId -eq [guid]::Empty -or $InactiveAccountId -eq [guid]::Empty) {
    throw 'Provide two distinct, non-empty Account IDs.'
}

$token = az account get-access-token --resource $org --query accessToken --output tsv
if ($LASTEXITCODE -ne 0 -or !$token) { throw 'Cannot acquire a Dataverse token. Run az login first.' }
$headers = @{ Authorization = "Bearer $token"; Accept = 'application/json'; 'OData-Version' = '4.0'; 'If-None-Match' = 'null'; 'Cache-Control' = 'no-cache' }
$api = "$org/api/data/v9.2"

foreach ($fixture in @(@{ Id = $ActiveAccountId; State = 0 }, @{ Id = $InactiveAccountId; State = 1 })) {
    $account = Invoke-RestMethod "$api/accounts($($fixture.Id))?`$select=statecode" -Headers $headers -SkipHeaderValidation
    if ($account.statecode -ne $fixture.State) { throw "Account $($fixture.Id) is not in the expected state." }
}

function Assert-AccountResults([string]$Label, [object[]]$Expected, [string]$QueryString) {
    $result = Invoke-RestMethod "$api/accounts?$QueryString" -Headers $headers -SkipHeaderValidation
    $actual = @($result.value | ForEach-Object { [guid]$_.accountid } | Sort-Object)
    $expectedIds = @($Expected | Sort-Object)
    if (($actual -join ',') -ne ($expectedIds -join ',')) {
        throw "${Label}: expected [$($expectedIds -join ',')], got [$($actual -join ',')]."
    }
    Write-Output "PASS: $Label ($($actual.Count) row(s))"
}

$idFilter = "accountid eq $ActiveAccountId or accountid eq $InactiveAccountId"
$bothIds = @($ActiveAccountId, $InactiveAccountId)
$expectedMixed = if ($Baseline) { $bothIds } else { @($ActiveAccountId) }
$expectedInactiveFilter = if ($Baseline) { @($InactiveAccountId) } else { @($ActiveAccountId) }

Assert-AccountResults 'OData mixed Account IDs' $expectedMixed "`$select=accountid&`$filter=$([uri]::EscapeDataString($idFilter))"
$statusFilter = "($idFilter) and statecode eq 1"
Assert-AccountResults 'OData explicit inactive filter' $expectedInactiveFilter "`$select=accountid&`$filter=$([uri]::EscapeDataString($statusFilter))"

$fetchIds = "<filter type='or'><condition attribute='accountid' operator='eq' value='$ActiveAccountId'/><condition attribute='accountid' operator='eq' value='$InactiveAccountId'/></filter>"
$fetchPrefix = "<fetch><entity name='account'><attribute name='accountid'/>"
$fetchStatus = "<filter><condition attribute='statecode' operator='eq' value='1'/></filter>"
$fetchEnd = '</entity></fetch>'
Assert-AccountResults 'FetchXML mixed Account IDs' $expectedMixed "fetchXml=$([uri]::EscapeDataString($fetchPrefix + $fetchIds + $fetchEnd))"
Assert-AccountResults 'FetchXML explicit inactive filter' $expectedInactiveFilter "fetchXml=$([uri]::EscapeDataString($fetchPrefix + $fetchIds + $fetchStatus + $fetchEnd))"
