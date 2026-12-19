# RetrieveMultipleAccountPreOperation

This Dataverse plug-in adapts Microsoft's [PreOperation query sample](https://learn.microsoft.com/en-us/power-apps/developer/data-platform/org-service/samples/modify-query-preoperation-stage) and its [reference implementation](https://github.com/microsoft/PowerApps-Samples/tree/master/dataverse/orgsvc/CSharp/RetrieveMultipleAccountPreOperation).

[`RetrieveMultipleAccountPreOperation.cs`](./RetrieveMultipleAccountPreOperation.cs) runs before Dataverse executes an Account list query. It replaces filters on the root Account's `statecode` with `statecode != 1` (not inactive) for FetchXML and QueryExpression. It preserves other filters, including linked-table status conditions, and applies the new restriction outside the caller's `OR` groups. Filtering before retrieval also lets Dataverse handle paging on the filtered query. There is no extra server call from the plug-in.

**This is not a security control.** As in the sample, `QueryByAttribute` passes through unchanged. The step also does not intercept single-record `Retrieve`. While enabled, supported list queries can show different results across the whole environment: for example, an inactive-only view can now return active Accounts that satisfy its other filters.

## Build

Use Windows, a .NET SDK, and the .NET Framework 4.6.2 developer/targeting tools. From this folder in Developer PowerShell for Visual Studio:

```powershell
$key = Join-Path $HOME 'RetrieveMultipleAccountPreOperation.snk'
if (-not (Test-Path $key)) { sn.exe -k $key }
dotnet build .\RetrieveMultipleAccountPreOperation.csproj -c Release "-p:AssemblyOriginatorKeyFile=$key"
sn.exe -vf .\bin\Release\net462\RetrieveMultipleAccountPreOperation.dll
```

For a new registration, generate the key once and keep it outside Git. When updating a registered assembly, use its original signing key, not a new one.

## Register and enable

1. Start in a development environment. Run `pac tool prt` and connect to the intended Dataverse organization.
2. Register `bin\Release\net462\RetrieveMultipleAccountPreOperation.dll` with **Sandbox** isolation and **Database** storage.
3. Under the `AccountQuerySample.RetrieveMultipleAccountPreOperation` type, register one step: **RetrieveMultiple**, primary table **account**, stage **PreOperation**, mode **Synchronous**, execution order **1**, and **Calling User**. Leave filtering attributes and configuration empty; no images are needed.
4. Add the assembly and the step separately to your unmanaged solution.
5. To stop rewriting queries, **disable the step** in the Plug-in Registration Tool. You do not need to delete the assembly or change the app.

## Test

**Offline:** After a Release build, run [`Test-QueryRewrite.ps1`](./Test-QueryRewrite.ps1) in Windows PowerShell 5.1:

```powershell
powershell.exe -NoProfile -File .\Test-QueryRewrite.ps1
```

It checks the compiled plug-in's query rewrite for both formats, including top-level `OR`, nested status conditions, linked-table predicates, and pass-through inputs.

**Live (read-only):** Use PowerShell 7 and Azure CLI. Sign in with `az login`, then use the Dataverse organization URL and two existing Account IDs that your identity can read. The script checks their state before testing:

```powershell
.\Test-Dataverse.ps1 -EnvironmentUrl 'https://YOUR-ORG.crm.dynamics.com' `
    -ActiveAccountId '<active-account-guid>' -InactiveAccountId '<inactive-account-guid>'
```

[`Test-Dataverse.ps1`](./Test-Dataverse.ps1) checks exact result IDs for OData and FetchXML, with and without an explicit inactive filter. Run it with `-Baseline` before enabling the step in a development environment. The unfiltered-status queries should return both fixture Accounts at baseline, and the explicit inactive queries should return only the inactive fixture. With the step enabled, all four queries should return only the active fixture. The test does not create, change, or deactivate any Account.

### C# console test

The [console project](../RetrieveMultipleAccountPreOperation.ConsoleTest/RetrieveMultipleAccountPreOperation.ConsoleTest.csproj) covers the five query paths in [Microsoft's test example](https://github.com/microsoft/PowerApps-Samples/blob/master/dataverse/orgsvc/CSharp/RetrieveMultipleAccountPreOperation/README.md#code-to-test-this-sample). It uses exact Account IDs instead of a city name so the expected results don't depend on what other records exist.

With the .NET 8 SDK and Azure CLI installed, run `az login`. If the fixture Accounts exist in your environment, set `DATAVERSE_URL` and run with no arguments. For F5 debugging, start VS Code with `DATAVERSE_URL` in its process environment. To run from the folder that contains both projects:

```powershell
$env:DATAVERSE_URL = 'https://YOUR-ORG.crm.dynamics.com'
dotnet run --project .\RetrieveMultipleAccountPreOperation.ConsoleTest
```

To override the defaults for another environment or different Accounts:

```powershell
dotnet run --project .\RetrieveMultipleAccountPreOperation.ConsoleTest -- `
    'https://YOUR-ORG.crm.dynamics.com' '<active-account-guid>' '<inactive-account-guid>'
```

Replace the placeholders with the Dataverse organization URL and two existing Account IDs your signed-in user can read. SDK `QueryExpression` and `FetchExpression`, Web API OData, and Web API FetchXML are each tested with and without an explicit inactive filter. SDK `QueryByAttribute` is the control: it should still return the inactive fixture. Add `--baseline` when testing a development environment where the step is disabled. The test is read-only and exits nonzero if a check fails.
