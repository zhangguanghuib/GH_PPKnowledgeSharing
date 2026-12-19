# Create and use custom APIs

An end-to-end C# implementation of Microsoft's
[Create and use custom APIs](https://learn.microsoft.com/en-us/power-apps/developer/data-platform/custom-api).
It includes a Dataverse plug-in, a console client that creates the API definition
and invokes it, and local unit tests.

## API contract

| Setting | Value |
| --- | --- |
| Unique name / SDK message | `sample_HelloWorld` |
| Binding | Global (unbound) |
| Operation | Action (`IsFunction = false`), called with HTTP POST |
| Required request parameter | `Name`, String (type 10), non-blank |
| Response property | `Greeting`, String (type 10) |
| Example | `Name = "Ada"` returns `Greeting = "Hello, Ada!"` |
| Main operation | `DataverseCustomApi.HelloWorldPlugin`, stage 30 |
| Additional processing steps | None |
| Discovery | Public (`IsPrivate = false`) for learning and testing |

The plug-in trims surrounding whitespace and rejects missing, blank, or
non-string input with `InvalidPluginExecutionException`. It does not create or
modify business records. Names are not written to plug-in traces.

An Action is used so the API can also be called from Power Automate's
**Perform an unbound action** Dataverse connector operation. It is not a
Function or a separately registered SDK message processing step.

## Projects and prerequisites

- [CustomApi.Plugin](CustomApi.Plugin): signed .NET Framework 4.8 class library.
  Only Dataverse-provided SDK assemblies are needed at runtime.
- [CustomApi.Client](CustomApi.Client): .NET Framework 4.8 console application
  using `Microsoft.PowerPlatform.Dataverse.Client.ServiceClient`.
- [CustomApi.Tests](CustomApi.Tests): xUnit/Moq tests; no environment or
  credentials required.
- [ApiContract.cs](Common/ApiContract.cs): message and parameter names compiled
  into both the plug-in and client without another runtime assembly.

Build and run on Windows with a .NET SDK, the .NET Framework 4.8 developer
pack, and access to an authorized NuGet feed. For registration, install the
Power Platform CLI and Plug-in Registration Tool, and use an account with
solution customization and plug-in registration permissions in a development
Dataverse environment.

## 1. Build and test locally

From this directory, generate a signing key **only for a new assembly** using
a Visual Studio Developer PowerShell prompt:

```powershell
sn.exe -k .\CustomApi.Plugin\CustomApi.Plugin.snk
```

The key is ignored by Git. A local key was generated during initial setup.
Back it up securely and restore the **same key** after cloning or when building
updates to a registered assembly. Do not regenerate it for updates: that
changes the assembly identity. Build and test:

```powershell
dotnet restore .\DataverseCustomApi.sln
dotnet build .\DataverseCustomApi.sln --configuration Release --no-restore
dotnet test .\CustomApi.Tests\CustomApi.Tests.csproj --configuration Release --no-build --no-restore
```

If necessary, add `--source <your-authorized-feed-url>` to the restore command.
These commands make no Dataverse changes.

## 2. Register the main-operation plug-in

1. In Power Apps, create an **unmanaged solution** named `CustomAPIExample`
   (unique name), with a publisher whose customization prefix is `sample`.
   The API prefix must match the solution publisher. If using another prefix,
   change the message name in [ApiContract.cs](Common/ApiContract.cs), the
   message check/error in [HelloWorldPlugin.cs](CustomApi.Plugin/HelloWorldPlugin.cs),
   and corresponding tests and examples before building.
2. Launch `pac tool prt` and connect explicitly to your development environment.
3. Register `CustomApi.Plugin\bin\Release\net48\CustomApi.Plugin.dll` with
   **Sandbox** isolation and **Database** storage.
4. Copy the registered **plug-in type ID** for
   `DataverseCustomApi.HelloWorldPlugin` (not the assembly ID).
5. Add the registered plug-in assembly and its type to your unmanaged solution.

**Do not register a step.** The API's `PluginTypeId` selects the plug-in as its
main operation. Secure/unsecure configuration is not available for this
main-operation plug-in.

## 3. Connect the console client

Set `DATAVERSE_CONNECTION_STRING` in your local process. Never put credentials
in source-controlled files or command arguments. For interactive OAuth, register
your own Entra public-client application with a localhost redirect URI and the
delegated Dynamics CRM `user_impersonation` permission:

```powershell
$env:DATAVERSE_CONNECTION_STRING = 'AuthType=OAuth;Url=https://your-org.crm.dynamics.com;AppId=<your-public-client-app-id>;RedirectUri=http://localhost;LoginPrompt=Auto'
```

Use the redirect URI configured on your app registration. PAC sign-in is
separate from `ServiceClient` sign-in. For unattended authentication, supply a
supported certificate-based or client-secret connection string through your
local secret-management process; do not check it in. See
[ServiceClient connection strings](https://learn.microsoft.com/en-us/power-apps/developer/data-platform/xrm-tooling/use-connection-strings-xrm-tooling-connect).

## 4. Create the custom API using C#

**This command writes metadata to the environment in the connection string.**
Replace the placeholder with the plug-in type ID copied in step 2:

```powershell
.\CustomApi.Client\bin\Release\net48\CustomApi.Client.exe create '<plug-in-type-guid>' CustomAPIExample
```

[CustomApiOperations.cs](CustomApi.Client/CustomApiOperations.cs) checks the
registered type, refuses to overwrite an existing `sample_HelloWorld`, and uses
one `CreateRequest` with related request/response entities and
`SolutionUniqueName`. This follows
[Create a custom API with code](https://learn.microsoft.com/en-us/power-apps/developer/data-platform/create-custom-api-with-code).
The command does not register assemblies, create the solution/publisher, or
update existing API definitions. If creation fails, inspect the reported
Dataverse fault and resolve it rather than deleting an existing API blindly.

The API, request parameter, and response property have `IsCustomizable = false`
so their contracts are protected when transported in a managed solution.
Use your unmanaged development solution for iteration; export a **managed**
solution for downstream deployment. For a production API, decide whether to
set an existing `ExecutePrivilegeName`; this learning sample does not impose
an additional privilege. All calls still require Dataverse authentication and
environment access. `IsPrivate` is a discovery/support choice, not authorization.

## 5. Invoke the API

### C# SDK console client

```powershell
.\CustomApi.Client\bin\Release\net48\CustomApi.Client.exe invoke 'Ada'
```

Expected output:

```text
Hello, Ada!
```

The client sends `new OrganizationRequest("sample_HelloWorld")` with the `Name`
parameter and reads `response.Results["Greeting"]`. Missing or invalid output
is reported as an error, not success.

### Dataverse Web API

With an access token for your environment:

```http
POST https://your-org.crm.dynamics.com/api/data/v9.2/sample_HelloWorld
Authorization: Bearer <access-token>
OData-MaxVersion: 4.0
OData-Version: 4.0
Accept: application/json
Content-Type: application/json

{"Name":"Ada"}
```

The JSON response includes `"Greeting": "Hello, Ada!"`. Because this is a
global Action, do not append it to an entity URL or invoke it with GET.

### Power Automate

Use **Microsoft Dataverse > Perform an unbound action**, select
`sample_HelloWorld`, provide `Name`, and consume the returned `Greeting`.
Refresh the connector metadata if a newly created action is not yet listed.

## Microsoft Learn string-reversal example

The same signed assembly also contains
[Sample_CustomAPIExample.cs](CustomApi.Plugin/Sample_CustomAPIExample.cs), an
adaptation of the [Microsoft Learn plug-in example](https://learn.microsoft.com/en-us/power-apps/developer/data-platform/custom-api#write-a-plug-in-for-your-custom-api).
It handles `sample_CustomAPIExample` at stage 30 and reverses `StringParameter`
into `StringProperty`. A null or empty string leaves the output unset if it
reaches the plug-in. It also accepts `aia_CustomAPIExample` for solutions with
the `aia` publisher prefix; use that name in both the API record and request URL.

After registering or updating the assembly in the Plug-in Registration Tool,
[create a separate custom API](https://learn.microsoft.com/en-us/power-apps/developer/data-platform/create-custom-api-maker-portal)
in your unmanaged `sample`-publisher solution:

| Setting | Value |
| --- | --- |
| Unique name | `sample_CustomAPIExample` |
| Binding type | Global |
| Is Function / Is Private | No / No |
| Allowed custom processing step type | None |
| Plug-in type | `CustomAPIExamples.Sample_CustomAPIExample` |
| Request parameter | `StringParameter`, String, Is Optional = No |
| Response property | `StringProperty`, String |

Set the plug-in type on the API itself; do not register a processing step.
The existing console commands still target `sample_HelloWorld`. To try the
reversal API, send an authenticated Web API request to
`POST /api/data/v9.2/sample_CustomAPIExample` with JSON body
`{"StringParameter":"Dataverse"}`. The response includes
`"StringProperty":"esrevataD"`.

## Package the string-reversal API from solution files

[CustomAPIExample](CustomAPIExample) follows the
[Microsoft Learn solution-files walkthrough](https://learn.microsoft.com/en-us/power-apps/developer/data-platform/create-custom-api-solution).
It packages `sample_CustomAPIExample`, its required string input and string
response, and the signed reversal plug-in as an unmanaged solution. The API
references the plug-in by its export key; no separate step is needed.

From this directory, using the existing signing key:

```powershell
dotnet build .\CustomApi.Plugin\CustomApi.Plugin.csproj --configuration Release
if ($LASTEXITCODE -ne 0) { throw 'Plug-in build failed.' }
$env:CUSTOM_API_PLUGIN_DLL = (Resolve-Path .\CustomApi.Plugin\bin\Release\net48\CustomApi.Plugin.dll).Path
New-Item -ItemType Directory -Force .\CustomAPIExample\bin\Release | Out-Null
pac solution pack --folder .\CustomAPIExample\src --map .\CustomAPIExample\PackMapping.xml --packagetype Unmanaged --zipfile .\CustomAPIExample\bin\Release\CustomAPIExample.zip
```

The mapping packages the built DLL without checking it into source control.
With `CUSTOM_API_PLUGIN_DLL` set, the walkthrough's MSBuild route also works:
`dotnet build .\CustomAPIExample\CustomAPIExample.cdsproj` writes the unmanaged
package to `CustomAPIExample\bin\Debug\CustomAPIExample.zip`.

For a first import, confirm that the target has no conflicting solution, API,
or assembly. With an authenticated PAC profile, specify the target explicitly:

```powershell
pac solution import --environment '<target-environment-id>' --path .\CustomAPIExample\bin\Release\CustomAPIExample.zip
```

Verify the components in the imported solution, then POST
`{"StringParameter":"Dataverse"}` to `/api/data/v9.2/sample_CustomAPIExample`.
The installed plug-in should return `"StringProperty":"esrevataD"`.

## Query Custom API metadata with C#

[CustomApi.Query](CustomApi.Query) runs the read-only `QueryExpression` from
[Custom API tables](https://learn.microsoft.com/en-us/power-apps/developer/data-platform/custom-api-tables?tabs=queryexpression#retrieve-data-about-custom-apis).
It filters by API unique name and prints the metadata for the API, request
parameters (`req.`), response properties (`resp.`), and plug-in type
(`plugintype.`). It does not invoke or modify the API.

Open this directory as a VS Code workspace, install the Microsoft C# extension,
and select **Debug CustomApi.Query** under **Run and Debug**. Press **F5** to build
and launch the app. When VS Code prompts, enter the Dataverse organization URL
(not a Maker Portal or app URL). You can also run it from a terminal:

```powershell
dotnet run --project .\CustomApi.Query -- https://your-org.crm.dynamics.com sample_CustomAPIExample
```

Sign in in the Microsoft window with an account that can read the metadata.
Complete MFA if prompted. No Azure CLI login, manually supplied access token,
or password in the project is needed. This local debugging sample uses the
[Microsoft-documented OAuth sample client](https://learn.microsoft.com/en-us/power-apps/developer/data-platform/xrm-tooling/use-connection-strings-xrm-tooling-connect#connection-string-parameters).
If tenant policy blocks the sample client, use your organization's approved
public-client app registration and redirect URI instead.

With no arguments, the project reads `DATAVERSE_ORGANIZATION_URL` and queries
`sample_CustomAPIExample`. To query a different API, pass its unique name along
with the organization URL as shown above.

Each result is a joined row: multiple request parameters and
response properties can repeat across rows. Dataverse omits null attributes,
so an API with no plug-in still appears but has no `plugintype.` fields.

## Troubleshooting

- **API not found:** check environment URL, API unique name, POST vs GET, and
  whether creation succeeded.
- **Empty/missing Greeting:** verify the API's response property name and
  `PluginTypeId` association. Registering the DLL alone does not attach it.
- **Invalid registration:** this plug-in requires `sample_HelloWorld`, stage 30;
  no separate processing step should be registered.
- **Duplicate API:** creation is intentionally create-only. Inspect the existing
  definition in the solution; no existing metadata is silently replaced.
- **Authentication/permissions:** use your own app registration and verify
  environment access and customization privileges.
- **CLI:** `--help` is offline; exit code 0 means success, 2 means invalid
  arguments/missing connection settings, and 1 means an API/connection error.

## Further reading

- [Custom API tables and choices](https://learn.microsoft.com/en-us/power-apps/developer/data-platform/custom-api-tables)
- [Register plug-ins](https://learn.microsoft.com/en-us/power-apps/developer/data-platform/register-plug-in)
- [Export FetchXML results to an annotation sample](https://learn.microsoft.com/en-us/power-apps/developer/data-platform/org-service/samples/export-data-fetchxml-annotation-custom-api-sample?tabs=sdk)
- [Community custom API walkthrough](https://powerdynamixx.blogspot.com/2024/03/develop-custom-api-in-power-apps-using.html)
