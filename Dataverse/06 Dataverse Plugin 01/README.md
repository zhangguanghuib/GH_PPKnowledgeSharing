# Dataverse plug-ins

This solution contains an SDK-style C# class library targeting **.NET Framework
4.8**, using the targeting pack already installed on this computer. Dataverse
supports this target; see [supported .NET Framework versions](https://learn.microsoft.com/en-us/power-apps/developer/data-platform/supported-customizations#support-for-net-framework-versions).
The `dotnet` SDK runs the build tools; the resulting plug-in targets .NET
Framework, not modern .NET.

## Build

Run from this directory:

```powershell
dotnet restore .\DataversePlugins.sln
dotnet build .\DataversePlugins.sln --configuration Release --no-restore
```

If the configured NuGet sources are unavailable, supply a package source that
you are authorized to use. Replace this example URL with your own:

```powershell
dotnet restore .\DataversePlugins.sln --source https://your-package-feed.example/v3/index.json
```

The output is
`DataversePlugins\bin\Release\net48\DataversePlugins.dll`.

## Develop and register

- Add business logic to [OpportunityCreatePreOperation.cs](DataversePlugins/OpportunityCreatePreOperation.cs), or
  add more public classes implementing `Microsoft.Xrm.Sdk.IPlugin`.
- The opportunity Create/PreOperation plug-in blocks creation for accounts whose
  `dls_accountstatus` is Suspended (`776940000`). It sets the opportunity rating
  to Hot when the related account has a won opportunity in the last three months.
- Use the Plug-in Registration Tool (`pac tool prt`) to register the signed DLL
  with **Sandbox** isolation and **Database** storage, then register a step for
  the desired message, table, and execution stage.
- The Dataverse SDK assemblies are provided by the server. Do not upload them
  alongside your DLL. Additional runtime dependencies require a plug-in package.

## Repeatable deployment

[Deploy-Plugins.ps1](Deploy-Plugins.ps1) requires PowerShell 7, Azure CLI, the
.NET SDK, the .NET Framework 4.8 targeting pack, and the original signing key.
The environment URL and tenant ID are required parameters; there is no default
deployment target. Keep your actual values in your local shell or deployment
system, not in source control.
Running it changes live behavior: it creates or updates and **enables** the
synchronous opportunity Create/PreOperation step, order 1, as the calling user.
Only `DataversePlugins.OpportunityCreatePreOperation` is registered by this script;
add explicit registration definitions when introducing more plug-in classes.

Set your target values locally, replacing these placeholders, and sign in if
necessary (PAC and Azure CLI use separate sign-ins):

```powershell
$environmentUrl = 'https://your-org.crm.dynamics.com/'
$tenantId = '<your-tenant-id>'
az login --tenant $tenantId --allow-no-subscriptions --scope "$($environmentUrl.TrimEnd('/'))/.default"
```

Deploy from this directory:

```powershell
pwsh -File .\Deploy-Plugins.ps1 -EnvironmentUrl $environmentUrl -TenantId $tenantId
```

If needed, supply your authorized package source, replacing the example URL:

```powershell
pwsh -File .\Deploy-Plugins.ps1 -EnvironmentUrl $environmentUrl -TenantId $tenantId -NuGetSource https://your-package-feed.example/v3/index.json
```

The script checks the required account Choice column and its Suspended option.
For initial setup only, `-CreateMissingAccountStatus` explicitly authorizes creating
the nullable `dls_accountstatus` column with Suspended as its only defined option
and publishing account customizations. Existing accounts are not modified; a
blank status is not treated as Suspended. Ordinarily, transport custom columns
through a solution instead. This script registers unmanaged components in the
default solution; it does not create or import an ALM solution.

Subsequent runs reuse assembly, plug-in type, and step IDs. The script checks
signing identity, refuses ambiguous duplicate registrations and major/minor
assembly version changes, and verifies the uploaded DLL bytes and step settings
using the Web API. Tokens stay in memory and are not written to project files.
It does not create business records or execute a business transaction as a test.
Operations are not transactional; if a later operation fails, earlier changes
remain. Resolve the reported error and rerun to complete the registration.

## Signing key

A local strong-name key has been generated at
`DataversePlugins\DataversePlugins.snk` and is ignored by Git. Keep this key
securely backed up and reuse it for updates to an already registered assembly.
Changing it changes the assembly identity.

After cloning elsewhere, restore the same key before building. For a new,
unregistered assembly only, create a new key from a Visual Studio Developer
PowerShell prompt:

```powershell
sn.exe -k .\DataversePlugins\DataversePlugins.snk
```
