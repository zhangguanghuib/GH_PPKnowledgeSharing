param(
    [Parameter(Mandatory)][uri]$EnvironmentUrl
)

$ErrorActionPreference = 'Stop'
if ($EnvironmentUrl.Scheme -ne 'https' -or !$EnvironmentUrl.IsDefaultPort -or
    $EnvironmentUrl.UserInfo -or $EnvironmentUrl.PathAndQuery -ne '/' -or $EnvironmentUrl.Fragment -or
    $EnvironmentUrl.IdnHost -notmatch '^[a-z0-9-]+\.crm[0-9]*\.dynamics\.com$') {
    throw 'Provide an HTTPS Dataverse organization URL.'
}

$org = $EnvironmentUrl.GetLeftPart([UriPartial]::Authority)
$token = az account get-access-token --resource $org --query accessToken --output tsv
if ($LASTEXITCODE -ne 0 -or !$token) { throw 'Cannot acquire a Dataverse token. Run az login first.' }

$headers = @{ Authorization = "Bearer $token"; Accept = 'application/json'; 'OData-Version' = '4.0' }
$result = Invoke-RestMethod "$org/api/data/v9.2/aia_WebAccessProbe" -Method Post `
    -Headers $headers -ContentType 'application/json' -Body '{}'
if ($null -eq $result.HttpStatusCode -or $result.HttpStatusCode -lt 200 -or $result.HttpStatusCode -ge 300) {
    throw "Expected the action to return a successful external HttpStatusCode; got '$($result.HttpStatusCode)'."
}
$result | Select-Object HttpStatusCode
