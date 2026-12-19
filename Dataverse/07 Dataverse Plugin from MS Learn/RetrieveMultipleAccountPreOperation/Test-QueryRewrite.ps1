#Requires -Version 5.1
$ErrorActionPreference = 'Stop'

$sdk = Join-Path $HOME '.nuget\packages\microsoft.crmsdk.coreassemblies\9.0.2.60\lib\net462\Microsoft.Xrm.Sdk.dll'
$dll = Join-Path $PSScriptRoot 'bin\Release\net462\RetrieveMultipleAccountPreOperation.dll'
$null = [Reflection.Assembly]::LoadFrom($sdk)
$plugin = [Reflection.Assembly]::LoadFrom($dll).GetType('AccountQuerySample.RetrieveMultipleAccountPreOperation', $true)
$rewrite = $plugin.GetMethod('Rewrite', [Reflection.BindingFlags]'NonPublic, Static')

function Assert-That([bool]$Condition, [string]$Message) {
    if (!$Condition) { throw $Message }
}

$query = [Microsoft.Xrm.Sdk.Query.QueryExpression]::new('account')
$query.Criteria.FilterOperator = 'Or'
$equal = [Microsoft.Xrm.Sdk.Query.ConditionOperator]::Equal
$query.Criteria.Conditions.Add([Microsoft.Xrm.Sdk.Query.ConditionExpression]::new('statecode', $equal, [object[]]@(1)))
$query.Criteria.Conditions.Add([Microsoft.Xrm.Sdk.Query.ConditionExpression]::new('name', $equal, [object[]]@('fixture')))
$linked = [Microsoft.Xrm.Sdk.Query.ConditionExpression]::new('contactalias', 'statecode', $equal, [object[]]@(0))
$query.Criteria.Conditions.Add($linked)
$nested = $query.Criteria.AddFilter([Microsoft.Xrm.Sdk.Query.LogicalOperator]::Or)
$nested.Conditions.Add([Microsoft.Xrm.Sdk.Query.ConditionExpression]::new('statecode', $equal, [object[]]@(1)))
$rewrite.Invoke($null, @($query))
$root = $query.Criteria
Assert-That ($root.FilterOperator -eq 'And' -and $root.Conditions.Count -eq 1 -and
    $root.Conditions[0].AttributeName -eq 'statecode' -and $root.Conditions[0].Operator -eq 'NotEqual' -and
    $root.Conditions[0].Values[0] -eq 1 -and $root.Filters.Count -eq 1) 'QueryExpression must AND the inactive exclusion with caller criteria.'
$caller = $root.Filters[0]
Assert-That ($caller.FilterOperator -eq 'Or' -and $caller.Filters.Count -eq 0 -and
    $caller.Conditions.Count -eq 2 -and $caller.Conditions[0].AttributeName -eq 'name' -and
    [object]::ReferenceEquals($caller.Conditions[1], $linked)) 'QueryExpression must preserve caller OR and related conditions, removing root status and empty groups.'

$fetch = [Microsoft.Xrm.Sdk.Query.FetchExpression]::new(@'
<fetch count="5">
  <entity name="account" alias="root">
    <link-entity name="contact" alias="related">
      <filter><condition attribute="statecode" operator="eq" value="0" /></filter>
    </link-entity>
    <filter type="or">
      <condition attribute="name" operator="eq" value="fixture" />
      <condition entityname="related" attribute="statecode" operator="eq" value="0" />
      <filter><condition entityname="root" attribute="statecode" operator="eq" value="1" /></filter>
    </filter>
  </entity>
</fetch>
'@)
$rewrite.Invoke($null, @($fetch))
[xml]$xml = $fetch.Query
Assert-That ($xml.fetch.count -eq '5' -and $xml.SelectNodes('/fetch/entity/filter').Count -eq 2 -and
    $null -ne $xml.SelectSingleNode('/fetch/entity/filter[@type="and"]/condition[@attribute="statecode" and @operator="neq" and @value="1"]')) 'FetchXML must preserve paging and add a separate inactive exclusion.'
Assert-That ($xml.SelectNodes('/fetch/entity/filter[@type="or"]/condition').Count -eq 2 -and
    $xml.SelectNodes('/fetch/entity/filter[@type="or"]/filter').Count -eq 0 -and
    $null -ne $xml.SelectSingleNode('/fetch/entity/filter/condition[@entityname="related"]') -and
    $null -ne $xml.SelectSingleNode('/fetch/entity/link-entity/filter/condition[@attribute="statecode"]')) 'FetchXML must preserve OR and linked status filters but remove root status and empty groups.'

$other = [Microsoft.Xrm.Sdk.Query.FetchExpression]::new('<fetch><entity name="contact" /></fetch>')
$original = $other.Query
$rewrite.Invoke($null, @($other))
Assert-That ($other.Query -ceq $original) 'A non-Account FetchXML query must be unchanged.'

$attributes = [Microsoft.Xrm.Sdk.Query.QueryByAttribute]::new('account')
$attributes.AddAttributeValue('statecode', 1)
$rewrite.Invoke($null, @($attributes))
Assert-That ($attributes.Attributes.Count -eq 1 -and $attributes.Attributes[0] -eq 'statecode' -and
    $attributes.Values[0] -eq 1) 'QueryByAttribute must be unchanged.'

Write-Output 'PASS: QueryExpression, FetchXML, non-Account pass-through, and QueryByAttribute pass-through.'
