# Embed a Copilot Studio agent in an Account form sidebar

This guide explains how to reproduce the **PyTorch Agent** sidebar in the
**MDAWithCopilotAgent** model-driven app. It uses the files in this folder,
Microsoft Entra ID, Copilot Studio, and Power Apps. You do not need to create a
custom connector or make the agent anonymous.

The sidebar:

- Opens automatically when the configured Account form loads.
- Can be reopened with **Open PyTorch Agent** on the Account form command bar.
- Requires the user to sign in with Microsoft Entra ID.
- Sends the current Account name, phone, website, and addresses with each
  message, including available unsaved form values.

> **Before you begin:** This implementation is already deployed in the
> environment listed below. If you are updating that deployment, edit the
> existing resources and command instead of creating duplicates. Use a
> development environment first. Publishing a shared form or app can affect
> other users and can publish other pending changes.

## 1. Understand the components

```text
Account main form
  |-- OnLoad: AccountAgentPane.onLoad(executionContext)
  |     |-- captures current Account form values
  |     `-- opens the app side pane
  |
  `-- Open PyTorch Agent button
        `-- AccountAgentPane.openFromCommand(PrimaryControl)
              `-- selects or recreates the pane

Side pane
  `-- HTML + CSS + bundled JavaScript web resources
        |-- signs in through Microsoft Entra ID and MSAL
        |-- reads Account context and related addresses
        `-- calls the authenticated agent with the Microsoft 365 Agents SDK
```

The chat is a custom web resource hosted in a Power Apps side pane. It is not
the standard Copilot Studio website iframe. The Account information is added
to the **text of each user message**, not automatically configured as Copilot
Studio global variables.

### Example deployment values

These are the values used for this implementation. They identify an
environment and application; they are not client secrets. Substitute your own
values when deploying elsewhere.

| Item | Value |
| --- | --- |
| Power Platform environment ID | `7d960d8d-193a-e3bb-9652-1cb6f6acb78a` |
| Dataverse organization URL | `https://org420db4c6.crm5.dynamics.com` |
| Solution ID | `4a38b220-6200-f211-a2d0-000d3a853f9e` |
| Solution publisher prefix | `crd96_` |
| Model-driven app | `MDAWithCopilotAgent` |
| Model-driven app ID | `3a86978c-6200-f211-a2d0-000d3a80a2d2` |
| Account main form ID | `8448b78f-8f42-454e-8e2a-f8196b0419af` |
| Copilot Studio agent | `PyTorch Agent` |
| Agent ID | `2e26fe8a-6100-f211-a2d0-002248eb0618` |
| Agent schema name | `ghz_PyTorchAgent` |
| Entra app registration | `MDA Account PyTorch Agent Sidebar` |
| Entra application (client) ID | `f3b67d27-08a6-4aea-a0a7-4f283326b2bc` |
| Entra directory (tenant) ID | `50e627b2-4aa4-4b2f-a97f-a00e384850ca` |
| Registered SPA redirect URI | `https://org420db4c6.crm5.dynamics.com/main.aspx` |

Convenient links for this example:

- [Copilot Studio agent](https://copilotstudio.microsoft.com/environments/7d960d8d-193a-e3bb-9652-1cb6f6acb78a/bots/2e26fe8a-6100-f211-a2d0-002248eb0618/publish)
- [Power Apps app designer](https://make.powerapps.com/e/7d960d8d-193a-e3bb-9652-1cb6f6acb78a/s/4a38b220-6200-f211-a2d0-000d3a853f9e/app/edit/3a86978c-6200-f211-a2d0-000d3a80a2d2)
- [Account form designer](https://make.powerapps.com/e/7d960d8d-193a-e3bb-9652-1cb6f6acb78a/s/4a38b220-6200-f211-a2d0-000d3a853f9e/entity/account/form/edit/8448b78f-8f42-454e-8e2a-f8196b0419af)
- [Account main-form command designer](https://make.powerapps.com/e/7d960d8d-193a-e3bb-9652-1cb6f6acb78a/s/4a38b220-6200-f211-a2d0-000d3a853f9e/n/account/a/3a86978c-6200-f211-a2d0-000d3a80a2d2/l/0/command)

The screenshots below show the actual configuration, cropped to avoid showing
Account record data. The maker interface may look different as Microsoft
updates it.

## 2. Prerequisites

1. A published Copilot Studio agent using Microsoft authentication, and a user
   authorized to use that agent.
2. A model-driven app containing the **Account** table and the main form that
   users actually open.
3. An unmanaged solution in the same Power Platform environment. You need
   permission to create or edit and publish its web resources, form, and app
   command bar.
4. Permission to create an Entra app registration and configure its delegated
   API permission. Depending on tenant policy, an administrator may need to
   grant consent.
5. A user who can open the model-driven app, read the Account and its related
   `customeraddress` rows, and invoke the agent. Field-level security and
   Dataverse security roles still apply.
6. Node.js **20 or later**, npm, and this folder's source files on your
   computer. The dependencies are specified in `package.json` and locked in
   `package-lock.json`.
7. A browser that allows the Microsoft sign-in popup. Use the actual model-driven
   app for testing; the maker's embedded preview can have different origin and
   browser restrictions.

Only publish changes that you own or have reviewed. In particular, check for
other makers' unpublished form, table, or app changes before publishing.

## 3. Publish the agent and copy its connection URL

1. Sign in to [Copilot Studio](https://copilotstudio.microsoft.com/).
2. Select the intended environment using the environment selector.
3. Open **Agents**, then open your agent.
4. Confirm the agent uses **Microsoft authentication** and that the intended
   users have permission to use it. Do not switch to anonymous authentication
   for this example.
5. Select **Publish**, review the confirmation, and publish the agent. If it is
   already published and unchanged, no republishing is necessary.
6. Open **Channels**. In the interface used for this implementation, select
   **Web app** under **Other channels**. Some versions label this channel
   **App**.
7. Under **Microsoft 365 Agents SDK**, copy the **Connection string**. It is a
   URL ending in a conversations endpoint; the sample uses it as
   `directConnectUrl`.
8. If no connection string is shown, save and publish the agent, then reopen the
   channel. Do not replace it with a demo website URL or a Direct Line secret.

The URL is environment- and agent-specific. Treat it as configuration, not as
proof that a user is authorized to call the agent.

## 4. Create or inspect the Entra app registration

This is a browser-based **public client** using delegated user authentication.
Do not create a client secret for the JavaScript code.

### 4.1 Register the application

1. Go to the [Microsoft Entra admin center](https://entra.microsoft.com/).
2. Open **Identity** > **Applications** > **App registrations**.
3. If the registration already exists, open it and inspect its settings. Otherwise,
   select **New registration**.
4. Enter a recognizable name, such as `MDA Account PyTorch Agent Sidebar`.
5. For this single-tenant example, select **Accounts in this organizational
   directory only**. Use a different audience only if your organization's
   requirements and app configuration support it.
6. Set the redirect platform to **Single-page application (SPA)** and enter the
   exact organization URL followed by `/main.aspx`, for example:

   ```text
   https://org420db4c6.crm5.dynamics.com/main.aspx
   ```

   If the registration screen does not offer SPA, create the registration
   first, then open **Authentication** > **Add a platform** >
   **Single-page application**, enter the URI, and save.
7. In **Overview**, copy **Application (client) ID** and **Directory (tenant)
   ID**. You will place these IDs in `src/chat.js`.
8. In **Authentication**, verify that the URI is registered under **Single-page
   application**, not just under a different platform. The configured URI must
   exactly match the `redirectUri` used by the code.

The example's `main.aspx` redirect worked in a live sign-in. A dedicated,
registered redirect page may be preferable for a production deployment; do
not change the redirect URI in only one place. Test any redirect change with
your tenant's security policy.

### 4.2 Add the delegated permission

1. In the same app registration, select **API permissions** >
   **Add a permission**.
2. Select **APIs my organization uses** and search for **Power Platform API**.
3. Select **Delegated permissions**.
4. Find and select **CopilotStudio.Copilots.Invoke**, then select **Add
   permissions**.
5. Check whether your tenant permits users to consent. If administrator
   consent is required, ask an authorized administrator to review and grant
   it. Do not assume adding a permission also grants consent.
6. Confirm the user is separately authorized to use the agent. Delegated API
   permission is not a substitute for agent access or Dataverse access.

The code derives the Power Platform scope through `ScopeHelper`; for this
configuration it is `https://api.powerplatform.com/.default`.

## 5. Prepare and configure the local files

Open a terminal in this folder. For example, in VS Code, open the folder and
select **Terminal** > **New Terminal**. The following commands are PowerShell:

```powershell
node --version
npm --version
npm ci
```

`npm ci` installs the locked dependencies. If it fails, resolve the reported
Node version, package access, or network error before proceeding.

### 5.1 Set the agent and sign-in configuration

Open [`src/chat.js`](./src/chat.js) and locate these existing properties:

```javascript
directConnectUrl: "YOUR_AGENT_CONNECTION_STRING"
clientId: "YOUR_ENTRA_APPLICATION_CLIENT_ID"
authority: "https://login.microsoftonline.com/YOUR_TENANT_ID"
redirectUri: "https://YOUR_ORGANIZATION.crm.dynamics.com/main.aspx"
```

Replace the **existing values**, retaining the surrounding JavaScript syntax:

- `directConnectUrl`: the connection string copied from the agent's App/Web app
  channel.
- `clientId`: the Entra application **client ID**, not its object ID.
- `authority`: the Microsoft login URL containing your directory **tenant ID**.
- `redirectUri`: exactly the SPA URI registered in Entra.

The example values are already present in the supplied source for this
environment. Never put a client secret, access token, password, or other
credential in this browser-delivered file.

### 5.2 Target the correct model-driven app

Open [`src/account-agent-pane.js`](./src/account-agent-pane.js). Set `appId` to
the ID of your model-driven app:

```javascript
var appId = "YOUR_MODEL_DRIVEN_APP_ID";
```

The handler intentionally does nothing for a different app or a table other
than `account`. The ID is the app ID, not the environment or solution ID.
This guard matters because an Account form can be shared by multiple apps.

### 5.3 Account for a different publisher prefix

The example solution uses `crd96_`. If your solution creates resources with a
different publisher prefix, decide the **full saved resource names** first and
update these references before building:

1. In [`src/account-agent-pane.js`](./src/account-agent-pane.js), change
   `webresourceName` from `crd96_accountagent_chat.html` to the new full HTML
   resource name.
2. In [`src/account-agent-chat.html`](./src/account-agent-chat.html), change
   the CSS `href` and JavaScript `src` to the full names of the new CSS and
   bundled JavaScript resources.
3. In the form event and command configuration below, select your new full
   launcher resource name.

Use the **saved Dataverse name**, including the publisher prefix, in all
references. These are resource names, not local file paths. The table in
section 6 uses the original `crd96_` names.

### 5.4 Build and test

Run:

```powershell
npm test
npm run build
```

The tests cover the pane and Account-context logic. The build bundles the
chat source and its dependencies into `dist\account-agent-chat.js`. The
`dist` folder is generated and ignored by Git; build it before uploading.
Running the tests or build alone does **not** publish anything to Dataverse.
Fix any reported failure before continuing.

## 6. Create and publish the four web resources

In [Power Apps](https://make.powerapps.com/), select your environment, open
**Solutions**, and open the unmanaged solution containing the app. Existing
resources can be added to the solution with **Add existing** > **More** >
**Web resource** if they are not already listed.

Create or update these resources:

| Full Dataverse name in this example | Type | Local file to upload |
| --- | --- | --- |
| `crd96_accountagent_pane.js` | JavaScript/JScript | [`src/account-agent-pane.js`](./src/account-agent-pane.js) |
| `crd96_accountagent_chat.html` | HTML | [`src/account-agent-chat.html`](./src/account-agent-chat.html) |
| `crd96_accountagent_chat.css` | CSS | [`src/account-agent-chat.css`](./src/account-agent-chat.css) |
| `crd96_accountagent_chat.js` | JavaScript/JScript | `dist\account-agent-chat.js` generated in section 5 |

**Important:** Upload the generated bundle for `crd96_accountagent_chat.js`,
not `src/chat.js`. The source uses imports that a Dataverse web resource
cannot load by itself. `src/account-context.js` is included in that bundle and
is not a separate web resource.

For **each** resource:

1. Search the solution for the full name. If it already exists and is the
   resource you intend to change, open it for editing. Otherwise, select
   **New** > **More** > **Web resource**.
2. Select the type listed in the table and upload the corresponding local
   file. For a new resource, supply a descriptive display name.
3. Wait for the upload to finish. The maker may fill or change the resource name
   asynchronously after an upload. Check the final **Name** carefully before
   saving; the publisher prefix might already be supplied by the UI. Do not
   enter the prefix twice.
4. Check that the uploaded file and content are the intended ones, and that
   the full name exactly matches the table or your customized references.
5. Select **Save**, then **Publish**. Wait for publication to complete.
6. Reopen or inspect the saved resource to confirm its name. Repeat for the
   remaining files.

If a resource was accidentally created with a different name, do not point the
form to it by guesswork. Create or use the correctly named resource and verify
its content; review dependencies before removing any unused resource.

## 7. Attach the launcher to the Account form

1. In the same solution, open the **Account** table and its **Forms**.
2. Open the **main form** actually used by the app. For the example deployment,
   use the Account form linked in section 1.
3. In the form designer, open **Form libraries**.
4. Select **Add library**, search for `crd96_accountagent_pane.js`, select it,
   and add it. If it is already listed, do not add another copy.

   ![Form libraries showing the Account agent launcher](./docs/screenshots/form-libraries.png)

5. Select the form itself, then open its **Events** panel.
6. Under **On Load**, add an event handler using:

   | Setting | Value |
   | --- | --- |
   | Library | `crd96_accountagent_pane.js` |
   | Function | `AccountAgentPane.onLoad` |
   | Enabled | Yes |
   | Pass execution context as first parameter | Yes |
   | Additional parameters | None |

7. Preserve all existing form libraries and event handlers. Do not replace the
   other OnLoad handlers.
8. Select **Done** if shown, then **Save and publish** the form. Confirm the
   publication completes.

The execution context is required: `onLoad` uses it to obtain the form
context and register the bridge that supplies current values. Simply adding
the library without the handler will not open the pane.

## 8. Add the Account main-form button

1. In the solution, open the model-driven app in the modern app designer.
2. Find **Accounts**, open its **...** menu, and choose **Edit command bar**.
3. Select **Main form**, not the main grid or subgrid, and select **Edit**.
4. If **Open PyTorch Agent** already exists, select it. Otherwise choose
   **New** > **Command**.
5. Enter the label **Open PyTorch Agent**. Set **Visibility** to **Show**. An
   icon is optional.
6. Set **Action** to **Run JavaScript**.
7. Under **Library**, select `crd96_accountagent_pane.js`. If it is not in the
   list, choose **Add library** and select the published resource.
8. Enter the function name `AccountAgentPane.openFromCommand`.
9. Select **Add parameter**, and choose **PrimaryControl** as parameter 1.
   Do not substitute the form OnLoad execution context here: this command
   receives the form's primary control directly.
10. Save and publish the command bar. Wait for completion. If the app designer
    also indicates an app publication is needed, review its pending changes
    and publish the app.

   ![Command action set to JavaScript with PrimaryControl](./docs/screenshots/command-action.png)

   The narrow designer panel truncates some text in the screenshot; use the
   exact library and function names in the steps above.

The button selects an existing pane if it is collapsed, or creates it if it
was closed. Automatic opening remains enabled.

## 9. Verify the complete experience

Use a test user and fictional test data where possible. Do not change or save
a real Account simply to perform these checks.

1. Open the **published app**, not just the maker preview, and open the
   configured Account main form.
2. Confirm **PyTorch Agent** opens in the right-side pane and displays a
   disclosure that the Account details are sent with messages.
3. Select **Sign in**, complete the Microsoft sign-in popup, and grant consent
   only if appropriate. Leave the pane open while the popup is in progress.
4. Confirm the status becomes **Connected** and the agent's greeting appears.
5. Ask a harmless question, such as `What is the current account name?`.
   Confirm the response matches the form. Do not assume the agent's response
   is authoritative; verify important information in Dataverse.
6. With a fictional **new, unsaved** Account, enter a name, phone, website,
   and address. Move focus out of an edited field so its OnChange event can
   run, then ask what the agent sees. Change one value, move focus out of it,
   and ask again. Discard the test form rather than saving it if you do not
   need the test record.
7. With an approved saved test Account that has related addresses, test that
   expected addresses are returned and that the test user has access to
   them. Saved-address pagination is implemented and unit-tested, but should
   also be verified in the target environment.
8. Close the pane with its **X**, then select **Open PyTorch Agent**. Confirm
   it opens again. If it is collapsed rather than closed, confirm the button
   selects it without creating a duplicate.
9. Switch to another Account and verify that the agent receives the newly
   selected Account's values. Navigating away from an Account can leave the
   app-level pane visible, but sending is blocked unless the active page is
   the matching Account form.

In the example deployment, sign-in and a question about a saved Account name
were verified in a fresh tab. Unsaved fictional Account values were also
verified; independently verify all saved related addresses in your own
environment.

## 10. How Account data is handled

Each user message includes:

- The Account record ID, or `null` for a new unsaved Account.
- Name, phone, and website.
- Address fields: name, street lines 1-3, city, state/province, postal code,
  country, county, and post office box.

For a saved Account, [`src/account-context.js`](./src/account-context.js)
retrieves missing name/phone/website fields and pages through related
`customeraddress` rows. Available form values for addresses 1 and 2 overlay
their saved counterparts. For a new Account, the available form values are
used without querying saved addresses. An address or Account read failure
stops the message rather than silently sending incomplete data. If the form
changes during preparation, the user is asked to send the message again.

The agent receives these values as conversation text. They may therefore be
included in conversation history, logs, or agent responses according to
your organization's Copilot Studio and Power Platform configuration. Review
data classification, retention, access, and consent policies before
deployment. The text tells the agent to treat Account details as data rather
than instructions, but that wording is not a security boundary. Do not rely
on the agent to enforce access control or prevent disclosure.

The custom chat renders text and sanitized Markdown. Interactive attachments
and suggested actions are not rendered; users are directed to the agent in
Copilot Studio for those responses.

## 11. Troubleshooting

### `interaction_in_progress`

An interactive MSAL sign-in is still in progress or its browser-tab state may
have been left behind.

1. Complete or cancel any outstanding Microsoft sign-in popup before trying
   again. Check for a popup behind other windows and allow popups for the app.
2. Keep the sidebar open during sign-in, and avoid clicking sign-in repeatedly.
3. If the error remains, preserve any unsaved form work and open the app in a
   **new browser tab**. Open an Account and sign in there. In the example, a
   fresh tab successfully connected and answered an Account-name question.
4. Do not blindly clear browser storage or sign out other applications; an
   active sign-in may belong to another interaction. A permanent fix for an
   abandoned interaction has **not** been deployed in this example.

### Sign-in, consent, or access fails

- Check the tenant ID, client ID, exact SPA redirect URI, and agent connection
  string against the registration and Copilot Studio channel.
- Check that **Power Platform API** > **Delegated** >
  `CopilotStudio.Copilots.Invoke` is configured and that required user or admin
  consent has been granted.
- Check that the user can use the published agent, has the relevant licenses,
  and is permitted by your organization's Conditional Access policies.
- An HTTP 401 or 403 can have several causes; inspect the actual error and
  permissions instead of disabling authentication.

### The pane or button does not appear

- Verify the actual app ID in `src/account-agent-pane.js`, the Account main form
  used by the app, and the published launcher resource.
- Verify the OnLoad function name and **Pass execution context** setting.
- Check that the HTML, CSS, and bundled JavaScript resource names exactly
  match their references, and that all four resources are published.
- Verify that the command was added to the **Account main form**, not a grid,
  that its visibility is **Show**, and that it was published.
- Test in the live app. Maker preview can use a different origin and report
  cross-origin errors that do not occur in the live app.

### A message fails or Account details are missing

- Open the matching Account form and allow edited fields to lose focus before
  sending. Retry if the Account changed while context was being prepared.
- Check the user's Dataverse access to the Account and related
  `customeraddress` rows. If retrieval fails, the message intentionally fails.
- Check that the selected fields exist on the form or are readable from the
  saved Account. For a new unsaved record, fields absent from the form cannot
  be retrieved from Dataverse.
- If the session expired, use the offered **Sign in** button and complete the
  popup. Check the browser developer console for the specific failure without
  copying access tokens or sensitive Account values into a support request.

## 12. Updating an existing deployment

1. Make the smallest required changes to the local source and rerun
   `npm test`.
2. If `src/chat.js`, `src/account-context.js`, or a bundled dependency changed,
   run `npm run build`, then upload and publish the new
   `dist\account-agent-chat.js` to the **existing**
   `crd96_accountagent_chat.js` resource.
3. If the launcher changed, upload and publish
   `src\account-agent-pane.js` to the existing launcher resource. Upload and
   publish HTML or CSS only when those files change.
4. Save and publish the form or command bar only if their configuration
   changed. Review other pending customizations first.
5. Open the live app in a fresh tab and repeat the relevant checks in section 9.
   A browser may retain an older cached resource until it is reloaded.

## Microsoft documentation

- [Integrate a Copilot Studio agent with a web or native app using the Microsoft 365 Agents SDK](https://learn.microsoft.com/en-us/microsoft-copilot-studio/agents-experience/integrate-copilot-studio-web-native-apps)
- [Create or edit model-driven app web resources](https://learn.microsoft.com/en-us/power-apps/maker/model-driven-apps/create-edit-web-resources)
- [Configure form event handlers](https://learn.microsoft.com/en-us/power-apps/maker/model-driven-apps/configure-event-handlers-legacy)
- [Customize the model-driven app command bar](https://learn.microsoft.com/en-us/power-apps/maker/model-driven-apps/use-command-designer)
- [Use app side panes](https://learn.microsoft.com/en-us/power-apps/developer/model-driven-apps/clientapi/create-app-side-panes)
- [MSAL browser errors](https://learn.microsoft.com/en-us/entra/msal/javascript/browser/errors)
