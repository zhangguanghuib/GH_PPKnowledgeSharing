# Invoke a Dataverse plug-in that calls a website

This project adapts Microsoft's [WebAccessPlugin sample](https://github.com/microsoft/PowerApps-Samples/tree/master/dataverse/orgsvc/CSharp/WebAccessPlugin) and implements `aia_WebAccessProbe`.

## Invoke it

### Browser DevTools

Open your signed-in model-driven app in Edge or Chrome. In **DevTools > Console**, paste [Invoke-WebAccessProbe.js](./Invoke-WebAccessProbe.js), replace the `organizationUrl` placeholder in the pasted snippet, and run it. The snippet uses your browser session and prints the Dataverse HTTP status separately from the external HTTP status (expected: `200`). The signed-in user needs **Publish Customizations**.

### C# console with interactive Microsoft sign-in

The [.NET 8 console project](../WebAccessPlugin.Console/WebAccessPlugin.Console.csproj) opens your default browser to Microsoft's sign-in page on each launch. Enter your credentials there, not in the console. Microsoft Entra controls whether you use a password, MFA, or a passwordless method. The application does not store your password or print the access token. No Azure CLI login is needed for this option.

Use an approved Microsoft Entra app registration:

1. Open **App registrations > New registration** and choose **Accounts in this organizational directory only**. Alternatively, use an existing registration approved for this desktop client.
2. Under **Authentication > Add a platform > Mobile and desktop applications**, register `http://localhost` as the redirect URI. Do not create a client secret.
3. Under **API permissions > Add a permission > Dynamics CRM > Delegated permissions**, add `user_impersonation`. Have a tenant administrator grant consent if your tenant requires it.
4. From the registration's **Overview** page, copy the **Application (client) ID** and **Directory (tenant) ID**. Set the following variables locally and run from the workspace folder that contains both projects:

   ```powershell
   $env:DATAVERSE_URL = 'https://YOUR-ORG.crm.dynamics.com'
   $env:DATAVERSE_CLIENT_ID = '<application-client-id>'
   $env:DATAVERSE_TENANT_ID = '<directory-tenant-id>'
   dotnet run --project .\WebAccessPlugin.Console
   ```

   Replace the placeholders in your shell, not in the repository.

After sign-in, the console calls `aia_WebAccessProbe` and prints `Plug-in completed. External HTTP status: 200` on success. The signed-in user still needs the Dataverse **Publish Customizations** privilege.

To debug in VS Code with C# Dev Kit, start VS Code with these variables in its process environment, set a breakpoint in [Program.cs](../WebAccessPlugin.Console/Program.cs), select **C#: WebAccessPlugin.Console Debug** in **Run and Debug**, and press **F5**. Variables set only in an already-open integrated terminal are not inherited by F5.

### PowerShell with Azure CLI

Install Azure CLI and sign in to the Dataverse tenant with `az login`. From the folder containing this README, run:

```powershell
.\Invoke-WebAccessProbe.ps1 -EnvironmentUrl 'https://YOUR-ORG.crm.dynamics.com'
```

The script sends `POST /api/data/v9.2/aia_WebAccessProbe` to the specified organization with an authenticated request and an empty JSON body (`{}`). A successful response includes `HttpStatusCode: 200`, the status from the **external** website. The caller needs the Dataverse `prvPublishCustomization` privilege. If you get an authorization error, check the signed-in account and its existing privileges.

## What runs

The action's main operation runs `WebAccessSample.HttpClientPlugin` in the Dataverse sandbox. It sends a GET to the fixed public URL `https://www.microsoft.com/robots.txt`, waits up to 15 seconds for response headers, and returns the HTTP status. It doesn't follow redirects, read or log the response body, or send Dataverse record data to the site.

Unlike the upstream example, this implementation doesn't accept a URL in unsecure configuration. No Account or other table event triggers it, and the Custom API invokes the plug-in directly without a separate processing step.

## Build and register in another environment

1. Install the .NET SDK and the .NET Framework 4.6.2 developer/targeting tools. In Developer PowerShell for Visual Studio, generate a signing key once for a new registration and keep it outside Git:

   ```powershell
   $key = Join-Path $HOME 'WebAccessPlugin.snk'
   if (-not (Test-Path $key)) { sn.exe -k $key }
   dotnet build .\WebAccessPlugin.csproj -c Release "-p:AssemblyOriginatorKeyFile=$key"
   sn.exe -vf .\bin\Release\net462\WebAccessPlugin.dll
   ```

   Use the original key when updating an existing assembly.
2. Run `pac tool prt`, connect to the target organization, and register the DLL with **Sandbox** isolation and **Database** storage. Add the assembly to your unmanaged solution.
3. In that solution, create a [Custom API](https://learn.microsoft.com/en-us/power-apps/developer/data-platform/custom-api) with unique name `aia_WebAccessProbe`, binding type **Global**, **Is Function** set to **No**, **Allowed Custom Processing Step Type** set to **None**, and execute privilege `prvPublishCustomization`. Select `WebAccessSample.HttpClientPlugin` as the plug-in type. Use a solution with the `aia` publisher prefix to keep the same action name.
4. Add an **Integer** response property with unique name `HttpStatusCode`. No request parameters are needed. Run the script again with `-EnvironmentUrl 'https://YOUR-ORG.crm.dynamics.com'`.
