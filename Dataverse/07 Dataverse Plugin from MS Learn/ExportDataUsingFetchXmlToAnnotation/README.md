# Export FetchXML results to a CSV note

This Dataverse plug-in project implements the two actions in [Microsoft's ExportDataUsingFetchXmlToAnnotation sample](https://github.com/microsoft/PowerApps-Samples/tree/master/dataverse/orgsvc/CSharp/ExportDataUsingFetchXmlToAnnotation), using the `aia` publisher prefix.

| Custom API | Required input | Output |
| --- | --- | --- |
| `aia_ExportDataUsingFetchXmlToAnnotation` | `FetchXml` (String) | `AnnotationId` (Guid) |
| `aia_CleanupExportedDataAnnotations` | `AnnotationId` (Guid), returned by export | None |

Both actions run under the caller's Dataverse permissions and additionally require `prvPublishCustomization`. The export writes a UTF-8 CSV attachment to a Dataverse note. It fails if there are no values to export or if the output exceeds 1,000 rows or 1 MiB. The environment's attachment policy still applies. Use a narrow query with an explicit column list and a filter; the action controls paging, so do not supply `page`, `count`, or `paging-cookie`.

Unlike Microsoft's parameterless bulk cleanup, the cleanup action requires the exact note ID. It verifies that the note was created and is still owned by the caller and has the expected export markers. It never searches for other notes to delete. Use the same account for export and cleanup.

## Build and register

1. Install the .NET SDK. Use a private strong-name key outside the repository, and reuse it when updating the assembly. From this sample directory:

   ```powershell
   dotnet build .\ExportDataUsingFetchXmlToAnnotation.csproj -c Release "-p:AssemblyOriginatorKeyFile=C:\path\to\ExportDataUsingFetchXmlToAnnotation.snk"
   ```

2. Use the [Plug-in Registration Tool](https://learn.microsoft.com/en-us/power-apps/developer/data-platform/register-plug-in) to register `bin\Release\net462\ExportDataUsingFetchXmlToAnnotation.dll` with **Sandbox** isolation and **Database** storage. Add the assembly to your unmanaged solution.
3. [Create both Custom APIs](https://learn.microsoft.com/en-us/power-apps/developer/data-platform/create-custom-api-maker-portal) in the same solution. For each, select **Global** binding, **Is Function: No**, **Is Private: No**, **Enabled for Workflow: No**, **Allowed Custom Processing Step Type: None**, and **Execute Privilege Name: `prvPublishCustomization`**.
4. Set the export action's plug-in type to `FetchXmlAnnotationSample.ExportDataUsingFetchXmlToAnnotationPlugin`, and the cleanup action's type to `FetchXmlAnnotationSample.CleanUpExportedDataAnnotationsPlugin`. Add the request and response definitions in the table above. No separate plug-in steps are needed.

## Run the C# integration test

Configure the Entra desktop app and set `DATAVERSE_URL`, `DATAVERSE_CLIENT_ID`, and `DATAVERSE_TENANT_ID` locally as described in the [Web Access console setup](../WebAccessPlugin/README.md#c-console-with-interactive-microsoft-sign-in). From the parent directory, run:

```powershell
dotnet run --project .\ExportDataUsingFetchXmlToAnnotation.ConsoleTest --no-launch-profile -- --run
```

The console targets the configured environment and requires the explicit `--run` flag. It sends a FetchXML query for just the ID of one existing test Account, verifies the returned note's filename, MIME type, and exact CSV content, then calls cleanup and confirms the note is gone. It prints the note ID before verifying the CSV so you can recover it if the run is interrupted. It does not modify the Account. If the fixture does not exist in your environment, substitute an existing test Account ID.

The console opens Microsoft sign-in in your default browser; `az login` is not needed. Sign in with an account that can access the configured environment and has the Publish Customizations privilege.

To debug, start VS Code with the variables in its process environment, set a breakpoint in the console project, and select **C#: FetchXML Export and Cleanup (Live Dataverse)** in **Run and Debug**, then press **F5**. This profile passes `--run` and creates a temporary note after sign-in. Let the console finish so it can clean up the note.

If the export response lacks a valid `AnnotationId`, the console reports the response keys and skips cleanup rather than guessing which note to delete. Check for a test note before rerunning.

The actions can also be called with the Dataverse Web API: `POST /api/data/v9.2/aia_ExportDataUsingFetchXmlToAnnotation` with `{"FetchXml":"<fetch>...</fetch>"}` and `POST /api/data/v9.2/aia_CleanupExportedDataAnnotations` with `{"AnnotationId":"<exported note GUID>"}`.

## Test from the model-driven app

In your environment, open **FetchXML Export and Cleanup Test** at `https://YOUR-ORG.crm.dynamics.com/main.aspx?appid=<app-id>` and select **Export and Cleanup**. Use an existing administrator account; the app does not grant any new permissions. If the fixture does not exist in your environment, substitute an existing test Account ID in [the web resource script](./ModelDrivenTest/test.js) before publishing it.

1. Select **Run export**. The app displays the returned `AnnotationId` and verifies that the CSV contains only the fixture Account ID.
2. Select **Download CSV** under the preview to save the original attachment as `exportdatausingfetchxml.csv`. Dataverse stores the file on the export note, not on the Account.
3. Select **Delete export note**. The app passes that same ID to cleanup and checks that the note is no longer readable. Keep the page open until removal is confirmed. Cleanup does not affect a downloaded copy.

The [app specification](./ModelDrivenTest/app-spec.json) defines the navigation and the two web resources. This test does not modify the Account, the Follow-up app, or the cloud flow.
