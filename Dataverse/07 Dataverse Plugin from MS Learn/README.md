# Dataverse follow-up plug-in: build, register, and test

When someone creates an Account, Dataverse runs this C# plug-in in the background. It creates a Task for a follow-up approximately one week later and links it to that Account. The model-driven app lets you open an Account and see its related tasks. Despite the task subject, **the plug-in does not send an email**.

This walkthrough uses the [Microsoft FollowupPlugin sample](https://github.com/microsoft/PowerApps-Samples/tree/81d1364ff6ac4d4f94ba2719d308efc31995059e/dataverse/orgsvc/CSharp/FollowupPlugin) included here. It uses the `IPlugin` project, not the alternative `PluginBase` project. **Start in a development or sandbox environment.** An enabled step runs for every new Account in that environment, whether it was created in this app, another app, an import, or an integration.

For the separate plug-in that rewrites Account list queries, see [RetrieveMultipleAccountPreOperation](./RetrieveMultipleAccountPreOperation/README.md).

For the bound function that checks whether a user has the System Administrator role, see [IsSystemAdminCustomAPI](./IsSystemAdminCustomAPI/README.md).

For the actions that export FetchXML results to a CSV note and clean up that note, see [ExportDataUsingFetchXmlToAnnotation](./ExportDataUsingFetchXmlToAnnotation/README.md).

## Before you start

- Use Windows with Visual Studio and the **.NET desktop development** workload. In Visual Studio Installer, ensure the **.NET Framework 4.6.2 targeting pack** and .NET Framework SDK tools are installed. The sample is a .NET Framework project, not a modern .NET project.
- Install the [Power Platform CLI](https://learn.microsoft.com/en-us/power-platform/developer/cli/introduction). Confirm that `pac --version` runs.
- Use an environment with a Dataverse database. For this walkthrough, sign in as a **System Administrator** in that environment so you can register the assembly, create and publish the app, and test with Accounts and Tasks. Use the same environment in the registration tool and in [Power Apps](https://make.powerapps.com/).
- In Power Apps, select your environment, then **Solutions > New solution**. Name it `PlugInFromLearnDoc`, select an existing development publisher or create one, and select **Create**. If that unmanaged solution already exists in your development environment, open it instead.

## 1. Develop and build the plug-in

1. Open [FollowupPlugin.sln](./FollowupPlugin/FollowupPlugin.sln) in Visual Studio. In Solution Explorer, locate **FollowupPlugin (IPlugin)** and open [FollowupPlugin.cs](./FollowupPlugin/FollowupPlugin/FollowupPlugin.cs). The project's NuGet dependencies include `Microsoft.CrmSdk.CoreAssemblies`, which provides the Dataverse SDK interfaces.
2. Read `PowerApps.Samples.FollowupPlugin.Execute(IServiceProvider)` in this order. If you are writing your own version, implement the same sequence in a public class that implements `IPlugin`:

   | Step | What the code does |
   | --- | --- |
   | Get the context | Gets `IPluginExecutionContext` and `ITracingService` from `serviceProvider`. The context gives the plug-in the triggering request. |
   | Check the target | Reads `InputParameters["Target"]` and continues only if it is an `Entity` with logical name `account`. |
   | Prepare a Task | Creates an `Entity("task")` and sets its subject, description, category, and scheduled start and end. The sample uses `DateTime.Now.AddDays(7)`; a displayed date and time can depend on time-zone handling. |
   | Link the Account | Reads the new Account ID from `OutputParameters["id"]` and sets the Task's `regardingobjectid` to an Account `EntityReference`. This is why the step is registered for **PostOperation** and how the app can show Tasks for just that Account. |
   | Save the Task | Uses `IOrganizationServiceFactory` to create a service for `context.UserId`, then calls `service.Create(followup)`. Dataverse applies that user's permissions. |

3. Build a signed Release DLL. Open **Developer PowerShell for Visual Studio** and change to the folder containing this README. Run:

   ```powershell
   Set-Location .\FollowupPlugin

   # Generate a key once for a new learning registration; keep it outside Git.
   $key = Join-Path $HOME 'FollowupPlugin-Learning.snk'
   if (-not (Test-Path -LiteralPath $key)) {
       sn.exe -k $key
       if ($LASTEXITCODE -ne 0) { throw 'Could not generate the signing key.' }
   }

   msbuild.exe .\FollowupPlugin.sln /t:Restore /p:RestorePackagesConfig=true
   if ($LASTEXITCODE -ne 0) { throw 'NuGet restore failed.' }

   msbuild.exe '.\FollowupPlugin\FollowupPlugin (IPlugin).csproj' /t:Build /p:Configuration=Release "/p:AssemblyOriginatorKeyFile=$key"
   if ($LASTEXITCODE -ne 0) { throw 'Plug-in build failed.' }

   sn.exe -vf .\FollowupPlugin\bin\Release\FollowupPluginIP.dll
   ```

   Use `FollowupPlugin\FollowupPlugin\bin\Release\FollowupPluginIP.dll` relative to this README. Do not upload the SDK DLLs from the output folder. If `sn.exe` is not found, check the Visual Studio developer shell and .NET Framework SDK tools. If the build cannot find the .NET Framework reference assemblies, install the **4.6.2 targeting pack**, not just the runtime.

   **Updating an existing registration?** Before building, point `$key` to the original signing key instead of generating a new one. Keep the key private and retain it for future updates. Review NuGet security advisories before using this sample in production.

## 2. Register the assembly and the step

The **assembly** contains the compiled code. The **step** tells Dataverse exactly when to run it. You need both.

1. Run `pac tool prt` to open the **Plug-in Registration Tool**. Select **Create new connection**, sign in, and select your development environment. Confirm its organization URL before uploading the DLL.
2. Choose **Register > Register New Assembly**, browse to `FollowupPluginIP.dll`, and select `PowerApps.Samples.FollowupPlugin`. Set **Isolation Mode** to **Sandbox** and **Location** to **Database**, then select **Register Selected Plugins**.
3. Expand `FollowupPluginIP`, right-click the `PowerApps.Samples.FollowupPlugin` type, and select **Register New Step**. Enter:

   | Setting | Value |
   | --- | --- |
   | Message | `Create` |
   | Primary Entity | `account` |
   | Secondary Entity / Filtering Attributes | Leave blank |
   | Event Pipeline Stage of Execution | **PostOperation** |
   | Execution Mode | **Asynchronous** |
   | Run in User's Context | **Calling User** |
   | Execution Order | Leave the default |
   | Unsecure and Secure Configuration | Leave blank |
   | Delete AsyncOperation if StatusCode = Successful | Leave unchecked during learning if you want to inspect successful jobs |

4. Select **Register New Step** and confirm the step is **Enabled**. No pre-image or post-image is needed. Register the step only once; duplicate enabled steps can create duplicate Tasks.
5. In Power Apps, open `PlugInFromLearnDoc` in the same environment. Use **Add existing** to add `FollowupPluginIP` as a **Plug-in assembly**, then add the new **Plug-in step**. Depending on the Maker UI, look under **More > Developer** or **Other**. Adding the assembly alone does not add its step to the solution.
6. For a later code-only update with the same assembly identity, use **Update** on the existing assembly in the registration tool and select the rebuilt DLL. Check that the existing step still points to the plug-in type. Do not register a second assembly or step just to test a rebuild.

## 3. Build the model-driven test app

### Create the Accounts and Tasks pages

1. In `PlugInFromLearnDoc`, select **New > App > Model-driven app**, enter **Follow-up Plugin Test**, and select **Create**.
2. In the app designer, select **Add page > Dataverse table**. Add the existing **Account** and **Task** tables with **Show in navigation** selected. Repeat **Add page** if your designer adds one table at a time. Confirm the navigation contains **Accounts** and **Tasks**. You do not need to create tables or relationships.
3. Select **Save**. You can publish after configuring the Account form below.

### Add a Tasks tab to the Account form

1. In the same solution, add the existing **Account** table if it is not listed: **Add existing > Table > Account**. You do not need to include all table objects. Go to **Tables > Account > Forms** and open the current **Main** Account form. If it isn't listed in the solution, add the existing form as an Account table object first.
2. In the form designer, choose **Save a copy** and name it **Account - Follow-up Plugin Test**. Verify you are editing the copy, not the original. If needed, add the copy to the solution as an Account form.
3. Select **Component** and add a **1-column tab**. Set the tab label to **Tasks**, then place it where you want it (for example, after **Files**). Select the section inside the tab, or add a **1-column section** if it has none.
4. With that section selected, choose **Component > Subgrid**. In the subgrid settings, select **Show related records**, choose **Tasks (Regarding)**, and set the default view to **All Tasks**. Set the grid label to **Related Tasks**. The relationship (`Account_Tasks`) restricts the grid to Tasks whose **Regarding** value is the current Account; the **All Tasks** view controls which columns the grid displays.
5. Select **Save and publish** in the form designer and wait for it to finish. Publishing a table's customization can also publish other saved changes on that table, so do this in the development environment.
6. Reopen the app designer. Under **Pages**, select the **Account form** page. In its Forms pane, add **Account - Follow-up Plugin Test** to **In this app** if necessary. Remove the other Account main forms **from this app only** using **... > Remove**. Do not delete the original forms from Dataverse. Check that the copied form is the only Account main form listed under **In this app**.
7. **Save** and **Publish** the app, then select **Play**. Keep the app administrator-only while testing. If you share it later, verify that the users' security roles allow them to open the app, create an Account, and create/read and relate Tasks as needed. App access alone does not grant table permissions.

## 4. Test end to end

1. Open **Follow-up Plugin Test > Accounts > New**. Enter a recognizable account name such as `TEST - Follow-up Plugin`, complete any required fields, and save. Use a **new** Account; updating an old one does not trigger the `Create` step.
2. Reopen the saved Account from the **Accounts** list. Select **Tasks** on the Account form, not **Tasks** in the side navigation. Asynchronous execution can take a short time; refresh the grid if it is initially empty.
3. Verify that **Related Tasks** contains **Send e-mail to the new customer.** Open the row and check that **Regarding** points to the Account you created and that the Task has a future due date. An unrelated Account should not show that Task in its grid.

| If you see this | Check this first |
| --- | --- |
| No Tasks tab | Verify the copied form was published, selected for the Account page, and the app was published. Reopen the Account from the app's Accounts list. |
| Tasks tab exists but no Task was created | Verify the assembly and enabled step are in the same environment. Check **System Jobs** for the asynchronous Account/Create step and open the job for error details. If it reports a permissions error, check the calling user's Task creation and relationship privileges. |
| Task is in the app's Tasks page but not in the Account grid | Open the Task and verify **Regarding** points to the correct Account. Check the subgrid uses **Tasks (Regarding)** and **Show related records**, and that the selected view does not filter the row out. |
| More than one matching Task | Check for duplicate enabled Account/Create steps in the registration tool. |

If you need more diagnostics, temporarily enable [plug-in trace logging](https://learn.microsoft.com/en-us/power-apps/developer/data-platform/logging-tracing) in the development environment and reproduce with one fresh Account. The sample writes its success-looking trace message **before** creating the Task, so verify the Task itself or the asynchronous job result. Turn trace logging back down after debugging. When finished, disable the step if you no longer want automatic Tasks in that environment, and remove only test records you created.

## Microsoft Learn references

- [Write and register a plug-in tutorial](https://learn.microsoft.com/en-us/power-apps/developer/data-platform/tutorial-write-plug-in)
- [Register a plug-in](https://learn.microsoft.com/en-us/power-apps/developer/data-platform/register-plug-in)
- [Package plug-in assemblies and steps in a solution](https://learn.microsoft.com/en-us/power-platform/alm/plugin-component)
- [Create a model-driven app with the designer](https://learn.microsoft.com/en-us/power-apps/maker/model-driven-apps/create-model-driven-app)
- [Add or remove forms in an app](https://learn.microsoft.com/en-us/power-apps/maker/model-driven-apps/create-add-remove-forms-views-dashboards)
- [Configure a subgrid](https://learn.microsoft.com/en-us/power-apps/maker/model-driven-apps/form-designer-add-configure-subgrid)
- [Original sample README](./FollowupPlugin/README.md)
