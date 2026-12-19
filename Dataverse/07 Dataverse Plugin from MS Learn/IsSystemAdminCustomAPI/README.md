# Is System Administrator Custom API

This Dataverse sample is based on [Microsoft's IsSystemAdminCustomAPI](https://github.com/microsoft/PowerApps-Samples/tree/master/dataverse/orgsvc/CSharp/IsSystemAdminCustomAPI). The function returns `HasRole: true` if the target user has the System Administrator role directly or through a team. It matches the built-in role template ID rather than a translated role name or an environment-specific role ID. Unlike the upstream sample, this implementation executes the team query when the direct query has no match.

The function runs its reads as the caller. Like the Microsoft sample, it has no extra execute privilege: a caller may target another user subject to their Dataverse read permissions. The plug-in checks that the caller can read the target record, reports query errors rather than returning `false`, and does not change role assignments.

## Build

1. Install the .NET SDK and obtain a strong-name key for the assembly. Keep the private `.snk` file outside source control and reuse it when updating a deployed assembly.
2. In PowerShell, from this sample's directory, run:

   ```powershell
   dotnet build .\IsSystemAdminCustomAPI.csproj -c Release "-p:AssemblyOriginatorKeyFile=C:\path\to\IsSystemAdminCustomAPI.snk"
   ```

3. Use `bin\Release\net462\IsSystemAdminCustomAPI.dll` for registration.

## Register

To register the plug-in in your environment:

1. Use the [Plug-in Registration Tool](https://learn.microsoft.com/en-us/power-apps/developer/data-platform/register-plug-in) to register the DLL with **Sandbox** isolation and **Database** storage. Add the registered assembly to your unmanaged solution.
2. In that solution, [create a Custom API](https://learn.microsoft.com/en-us/power-apps/developer/data-platform/create-custom-api-maker-portal) with the settings below. `aia` is the publisher prefix for this solution; use your own prefix in another solution.

   | Setting | Value |
   | --- | --- |
   | Unique Name | `aia_IsSystemAdmin` |
   | Binding Type | Entity |
   | Bound Entity Logical Name | `systemuser` |
   | Is Function | Yes |
   | Is Private | No |
   | Allowed Custom Processing Step Type | None |
   | Execute Privilege Name | Blank |
   | Plug-in Type | `SystemAdminSample.IsSystemAdmin` |

3. Add a Custom API response property with unique name `HasRole` and type **Boolean**. The entity binding supplies `Target`; do not add it manually. Selecting the plug-in type on the API is enough; do not register a separate step.

## Invoke from browser DevTools

1. Sign in to your Dataverse organization (`https://YOUR-ORG.crm.dynamics.com`) and open DevTools on that same origin (not on `make.powerapps.com`). Replace `organizationUrl` in the pasted snippet before running it.
2. In Edge, press **Ctrl+Shift+J** and paste [Invoke-IsSystemAdmin.js](./Invoke-IsSystemAdmin.js) into the Console. Leave `targetUserId` blank to test your signed-in user via `WhoAmI`, or set it to another user's Dataverse `systemuserid` (not their Microsoft Entra object ID).
3. Press **Enter**. The Console prints `HasRole: true` or `HasRole: false`; an HTTP or response error is reported separately.

The live Web API returned Boolean `true` for an existing directly assigned administrator and Boolean `false` for an existing user with neither assignment. No team-only administrator was identified for a live positive test. No production user records or role assignments were changed.
