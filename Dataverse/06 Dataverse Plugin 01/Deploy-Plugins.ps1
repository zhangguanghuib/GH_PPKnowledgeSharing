#requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [uri] $EnvironmentUrl,
    [Parameter(Mandatory)] [guid] $TenantId,
    [string] $NuGetSource,
    [switch] $CreateMissingAccountStatus
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

if ($EnvironmentUrl.Scheme -ne 'https' -or $EnvironmentUrl.AbsolutePath -ne '/') {
    throw 'EnvironmentUrl must be an HTTPS organization root URL.'
}

$organizationUrl = $EnvironmentUrl.AbsoluteUri.TrimEnd('/')
$apiUrl = "$organizationUrl/api/data/v9.2"
$project = Join-Path $PSScriptRoot 'DataversePlugins\DataversePlugins.csproj'
$assemblyPath = Join-Path $PSScriptRoot 'DataversePlugins\bin\Release\net48\DataversePlugins.dll'
$typeName = 'DataversePlugins.OpportunityCreatePreOperation'
$stepName = "${typeName}: Create of opportunity (PreOperation)"

$null = Get-Command az, dotnet -ErrorAction Stop
if (-not (Test-Path (Join-Path $PSScriptRoot 'DataversePlugins\DataversePlugins.snk'))) {
    throw 'Restore the original DataversePlugins.snk signing key before deployment.'
}

$tokenJson = & az account get-access-token --resource "$organizationUrl/" --tenant $TenantId --output json
if ($LASTEXITCODE -ne 0) {
    throw "Sign in first: az login --tenant $TenantId --allow-no-subscriptions --scope $organizationUrl/.default"
}
$accessToken = ($tokenJson | ConvertFrom-Json).accessToken
$headers = @{
    Authorization = "Bearer $accessToken"
    'OData-MaxVersion' = '4.0'
    'OData-Version' = '4.0'
    Accept = 'application/json'
}

function Invoke-Dataverse {
    param(
        [Parameter(Mandatory)] [string] $Path,
        [string] $Method = 'Get',
        [hashtable] $Body
    )

    $request = @{
        Uri = "$apiUrl/$Path"
        Method = $Method
        Headers = $headers
    }
    if ($PSBoundParameters.ContainsKey('Body')) {
        $request.ContentType = 'application/json; charset=utf-8'
        $request.Body = ConvertTo-Json -InputObject $Body -Depth 20 -Compress
    }
    Invoke-RestMethod @request
}

function Get-Matches {
    param([string] $EntitySet, [string] $Select, [string] $Filter)

    $encodedFilter = [uri]::EscapeDataString($Filter)
    $result = Invoke-Dataverse "${EntitySet}?`$select=$Select&`$filter=$encodedFilter&`$top=2"
    if (@($result.value).Count -gt 1) {
        throw "Multiple matching $EntitySet records found. Resolve duplicate registrations before deploying."
    }
    $result.value
}

function New-Label {
    param([string] $Text)
    @{ LocalizedLabels = @(@{ Label = $Text; LanguageCode = 1033 }) }
}

$who = Invoke-Dataverse 'WhoAmI'
Write-Host "Connected to $organizationUrl (organization $($who.OrganizationId))."

$restoreArguments = @('restore', $project)
if ($NuGetSource) {
    $restoreArguments += @('--source', $NuGetSource)
}
& dotnet @restoreArguments
if ($LASTEXITCODE -ne 0) { throw 'Package restore failed; nothing was deployed.' }
& dotnet build $project --configuration Release --no-restore
if ($LASTEXITCODE -ne 0) { throw 'Build failed; nothing was deployed.' }

$assemblyName = [System.Reflection.AssemblyName]::GetAssemblyName($assemblyPath)
$publicKeyToken = [Convert]::ToHexString($assemblyName.GetPublicKeyToken()).ToLowerInvariant()
if (-not $publicKeyToken) { throw 'The plug-in assembly must be strong-name signed.' }
$content = [Convert]::ToBase64String([IO.File]::ReadAllBytes($assemblyPath))
if ([IO.FileInfo]::new($assemblyPath).Length -gt 16MB) {
    throw 'The plug-in assembly exceeds the Dataverse 16 MB limit.'
}

$message = @(Get-Matches 'sdkmessages' 'sdkmessageid' "name eq 'Create'")
if ($message.Count -ne 1) { throw 'The Create SDK message was not found.' }
$messageId = $message[0].sdkmessageid
$filter = @(Get-Matches 'sdkmessagefilters' 'sdkmessagefilterid' "primaryobjecttypecode eq 'opportunity' and _sdkmessageid_value eq $messageId")
if ($filter.Count -ne 1) { throw 'The opportunity Create SDK message filter was not found.' }
$filterId = $filter[0].sdkmessagefilterid

$escapedName = $assemblyName.Name.Replace("'", "''")
$assemblies = @(Get-Matches 'pluginassemblies' 'pluginassemblyid,publickeytoken,version' "name eq '$escapedName'")
if ($assemblies.Count -eq 1) {
    if ($assemblies[0].publickeytoken -ne $publicKeyToken) {
        throw 'The registered assembly uses a different signing key. Restore the original key.'
    }
    $registeredVersion = [version] $assemblies[0].version
    if ($registeredVersion.Major -ne $assemblyName.Version.Major -or
        $registeredVersion.Minor -ne $assemblyName.Version.Minor) {
        throw 'Major/minor assembly version changes require an explicit registration migration.'
    }
}

$columnPath = "EntityDefinitions(LogicalName='account')/Attributes"
$column = Invoke-Dataverse "${columnPath}?`$select=LogicalName,AttributeType&`$filter=LogicalName%20eq%20'dls_accountstatus'"
if (@($column.value).Count -eq 0) {
    if (-not $CreateMissingAccountStatus) {
        throw 'account.dls_accountstatus is missing. Import its solution or explicitly use -CreateMissingAccountStatus.'
    }
    $null = Invoke-Dataverse $columnPath 'Post' @{
        '@odata.type' = 'Microsoft.Dynamics.CRM.PicklistAttributeMetadata'
        SchemaName = 'dls_AccountStatus'
        DisplayName = (New-Label 'Account Status')
        Description = (New-Label 'Account status used by the opportunity creation plug-in.')
        RequiredLevel = @{ Value = 'None' }
        OptionSet = @{
            '@odata.type' = 'Microsoft.Dynamics.CRM.OptionSetMetadata'
            IsGlobal = $false
            OptionSetType = 'Picklist'
            Options = @(@{
                Value = 776940000
                Label = (New-Label 'Suspended')
            })
        }
    }
    $null = Invoke-Dataverse 'PublishXml' 'Post' @{
        ParameterXml = '<importexportxml><entities><entity>account</entity></entities></importexportxml>'
    }
    Write-Host 'Created and published account.dls_accountstatus (Suspended = 776940000).'
} elseif ($column.value[0].AttributeType -ne 'Picklist') {
    throw 'account.dls_accountstatus must be a Choice column.'
}

$choice = Invoke-Dataverse "$columnPath(LogicalName='dls_accountstatus')/Microsoft.Dynamics.CRM.PicklistAttributeMetadata?`$select=LogicalName&`$expand=OptionSet"
if (@($choice.OptionSet.Options | Where-Object Value -eq 776940000).Count -ne 1) {
    throw 'account.dls_accountstatus does not contain the required Suspended option value 776940000.'
}

if ($assemblies.Count -eq 0) {
    $assemblyId = [guid]::NewGuid().ToString()
    $null = Invoke-Dataverse 'pluginassemblies' 'Post' @{
        pluginassemblyid = $assemblyId
        name = $assemblyName.Name
        version = $assemblyName.Version.ToString()
        culture = 'neutral'
        publickeytoken = $publicKeyToken
        isolationmode = 2
        sourcetype = 0
        content = $content
    }
    Write-Host "Created assembly $assemblyId."
} else {
    $assemblyId = $assemblies[0].pluginassemblyid
    $null = Invoke-Dataverse "pluginassemblies($assemblyId)" 'Patch' @{
        content = $content
        isolationmode = 2
        sourcetype = 0
    }
    Write-Host "Updated assembly $assemblyId."
}

$types = @(Get-Matches 'plugintypes' 'plugintypeid' "_pluginassemblyid_value eq $assemblyId and typename eq '$typeName'")
if ($types.Count -eq 0) {
    $typeId = [guid]::NewGuid().ToString()
    $null = Invoke-Dataverse 'plugintypes' 'Post' @{
        plugintypeid = $typeId
        typename = $typeName
        name = $typeName
        friendlyname = 'Opportunity Create PreOperation'
        'pluginassemblyid@odata.bind' = "/pluginassemblies($assemblyId)"
    }
} else {
    $typeId = $types[0].plugintypeid
}

$steps = @(Get-Matches 'sdkmessageprocessingsteps' 'sdkmessageprocessingstepid' "_eventhandler_value eq $typeId and _sdkmessageid_value eq $messageId and _sdkmessagefilterid_value eq $filterId and stage eq 20 and mode eq 0")
$stepBody = @{
    name = $stepName
    description = 'Block opportunity creation for suspended accounts; set Hot rating when a recent won opportunity exists.'
    stage = 20
    mode = 0
    rank = 1
    supporteddeployment = 0
    asyncautodelete = $false
    'sdkmessageid@odata.bind' = "/sdkmessages($messageId)"
    'sdkmessagefilterid@odata.bind' = "/sdkmessagefilters($filterId)"
    'eventhandler_plugintype@odata.bind' = "/plugintypes($typeId)"
    'impersonatinguserid@odata.bind' = $null
}
if ($steps.Count -eq 0) {
    $stepId = [guid]::NewGuid().ToString()
    $stepBody.sdkmessageprocessingstepid = $stepId
    $null = Invoke-Dataverse 'sdkmessageprocessingsteps' 'Post' $stepBody
    Write-Host "Created step $stepId."
} else {
    $stepId = $steps[0].sdkmessageprocessingstepid
    $null = Invoke-Dataverse "sdkmessageprocessingsteps($stepId)" 'Patch' $stepBody
    Write-Host "Updated step $stepId."
}
$null = Invoke-Dataverse "sdkmessageprocessingsteps($stepId)" 'Patch' @{ statecode = 0; statuscode = 1 }

$registeredAssembly = Invoke-Dataverse "pluginassemblies($assemblyId)?`$select=content,isolationmode,sourcetype"
$registeredStep = Invoke-Dataverse "sdkmessageprocessingsteps($stepId)?`$select=stage,mode,rank,statecode,supporteddeployment,_eventhandler_value,_sdkmessageid_value,_sdkmessagefilterid_value,_impersonatinguserid_value"
if ($registeredAssembly.content -cne $content -or
    $registeredAssembly.isolationmode -ne 2 -or $registeredAssembly.sourcetype -ne 0 -or
    $registeredStep.stage -ne 20 -or $registeredStep.mode -ne 0 -or
    $registeredStep.rank -ne 1 -or $registeredStep.statecode -ne 0 -or
    $registeredStep.supporteddeployment -ne 0 -or
    $registeredStep._eventhandler_value -ne $typeId -or
    $registeredStep._sdkmessageid_value -ne $messageId -or
    $registeredStep._sdkmessagefilterid_value -ne $filterId -or
    $null -ne $registeredStep._impersonatinguserid_value) {
    throw 'Post-deployment verification failed. Inspect the registered assembly and step.'
}

Write-Host "Verified deployment: assembly $assemblyId; type $typeId; enabled step $stepId."
Write-Host 'Create / opportunity / PreOperation (20) / synchronous / order 1 / calling user.'
