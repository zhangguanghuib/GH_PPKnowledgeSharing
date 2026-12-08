# My Favorites MCP App: detailed implementation and deployment guide

**Implementation record:** December 4, 2026**Framework:** the official MCP Python SDK's `mcp.server.fastmcp.FastMCP`**Host:** Azure Functions, connected to Copilot Studio Preview**Project folder:** `C:\D\ToolDevelopment\CopilotStudioMCPApp`

> **Current status:** The app is implemented and deployed. The actual form and
> a Pasta submission were verified in Copilot Studio after a full page reload.
> However, rendering remains intermittent: another fresh chat completed the
> tool without displaying the form. The save-timeout fix is deployed, but
> repeat-rendering reliability is **not fully resolved**. Agent changes were
> saved as a draft, not published.

This document records what we built, why each part is needed, how it was
configured, and how to repeat the setup. Commands are reusable instructions,
not a verbatim transcript of every command executed. Deployment identifiers,
network ranges, and agent details are placeholders or generic examples, not
an inventory of a live environment. Replace them with your own approved values.
Do not recreate or overwrite existing resources unintentionally.
Passwords, function keys, access tokens, and login caches are deliberately
excluded.

## Contents

1. [Requirements and final experience](#1-requirements-and-final-experience)
2. [Architecture and request flow](#2-architecture-and-request-flow)
3. [Files and responsibilities](#3-files-and-responsibilities)
4. [Python environment and package source](#4-python-environment-and-package-source)
5. [Implementing the FastMCP server](#5-implementing-the-fastmcp-server)
6. [Implementing the HTML app](#6-implementing-the-html-app)
7. [Building and using the local preview](#7-building-and-using-the-local-preview)
8. [Automated and browser tests](#8-automated-and-browser-tests)
9. [Azure resources and networking](#9-azure-resources-and-networking)
10. [Azure Functions configuration](#10-azure-functions-configuration)
11. [Packaging and deployment](#11-packaging-and-deployment)
12. [Connecting Copilot Studio](#12-connecting-copilot-studio)
13. [Agent instructions](#13-agent-instructions)
14. [Real Preview acceptance test](#14-real-preview-acceptance-test)
15. [Troubleshooting work and fixes](#15-troubleshooting-work-and-fixes)
16. [Current limitations and operating checklist](#16-current-limitations-and-operating-checklist)
17. [References](#17-references)

## 1. Requirements and final experience

### 1.1 What you requested

You requested an MCP App that an agent could open in a conversation, displaying
a form inspired by your supplied image:

- A robot illustration and **My Favorites** heading.
- A **Category** dropdown.
- A second dropdown whose choices depend on the category.
- A **Save favorite** button.
- A Python implementation using FastMCP and a virtual environment.
- Deployment to an Azure Function App.
- Connection to your existing Copilot Studio agent.

We used an original inline SVG robot rather than copying the reference
mascot. The interface contains no externally loaded fonts, scripts, or images.

### 1.2 Agreed data and behavior

| Category | Available favorites     |
| -------- | ----------------------- |
| Food     | Sushi, Pizza, Pasta     |
| Drink    | Coffee, Tea, Water      |
| Hobby    | Reading, Gaming, Travel |

The initial selection is **Food / Sushi**.

“Save” means **validate and share in the current conversation**. It does not
create a database record or persistent user preference. The Copilot host still
controls conversation retention.

### 1.3 Actual rendered app

The following is a screenshot of the real sandboxed app inside Copilot Studio,
not a mockup or local-only preview. It shows the Pasta selection. The host's
scrollable viewport clips part of the form; the success status is captured
separately below.

![Actual Copilot Studio app with Food / Pasta selected and confirmed success](./images/copilot-favorites-confirmed.png)

![Confirmed sharing status captured from the real app](./images/copilot-sharing-status.png)

**Read the green status carefully:** “Shared with your agent: Pasta (Food).”
The application displays this only after the host acknowledges the chat-message
request, not merely after the server validates the selection.

The conversation was also checked for the submitted message and acknowledgement:

![Copilot Studio Preview conversation showing the submitted favorite and agent acknowledgement](./images/copilot-conversation-confirmed.png)

Screenshots are point-in-time evidence of successful execution. They do not
establish that every subsequent request will render successfully.

## 2. Architecture and request flow

### 2.1 Components

```mermaid
flowchart LR
    U[User] --> C[Copilot Studio agent]
    C -->|Authenticated HTTPS /mcp| F[Azure Functions host]
    F --> P[Python FastMCP server]
    P --> T[show_favorites tool]
    P --> R[HTML UI resource]
    C --> H[Host-managed sandbox iframe]
    R -. Resource fetched by host .-> H
    H -->|postMessage tools/call| C
    C --> V[save_favorite validation]
    V --> P
    H -->|postMessage ui/message| C
    C --> A[Conversation acknowledgement]
```

The browser app does **not** make a direct cross-origin call to Azure or contain
the Azure function key. Instead, it asks its parent MCP Apps host to perform
operations through the host's configured connection.

### 2.2 Opening the form

1. The user asks to open the Favorites form.
2. The agent chooses the `show_favorites` tool.
3. The tool returns structured defaults and category choices.
4. Tool metadata tells the host where to find the UI:
   `ui://favorites/form.html`.
5. The host retrieves that resource through MCP `resources/read`.
6. The resource uses MIME type `text/html;profile=mcp-app`.
7. The host creates a sandbox iframe and loads the HTML.
8. The app completes the MCP Apps initialization handshake.
9. The host sends the originating tool result to the app.
10. The app populates and enables the dropdowns.

An MCP resource URI is a logical identifier, not a URL that you browse to
directly.

### 2.3 Saving a selection

```mermaid
sequenceDiagram
    actor User
    participant App as Favorites HTML iframe
    participant Host as Copilot MCP Apps host
    participant MCP as Python MCP server
    User->>App: Choose Food / Pasta and click Save
    App->>App: Disable fields and show Sharing...
    App->>Host: tools/call save_favorite
    Host->>MCP: Validate category and favorite
    MCP-->>Host: Structured selection and message
    Host-->>App: Tool response
    App->>Host: ui/message with text content block
    Host->>Host: Add user message to conversation
    Host-->>App: Acknowledge ui/message
    App->>App: Show Shared with your agent
    Host-->>User: Agent acknowledges favorite
```

There are two distinct success conditions:

- **Validation success:** the selection is allowed.
- **Conversation delivery acknowledgement:** the host accepted the message.

A successful `save_favorite` response alone does not prove that the agent
received a chat message.

## 3. Files and responsibilities

| File                                           | Purpose                                                                  |
| ---------------------------------------------- | ------------------------------------------------------------------------ |
| [server.py](../server.py)                       | FastMCP setup, settings, tools, HTML resource, health and preview routes |
| [web/favorites.html](../web/favorites.html)     | Actual app UI, styles, SVG robot, MCP Apps bridge                        |
| [web/preview.html](../web/preview.html)         | Local sandbox host that exercises the real server                        |
| [tests/test_server.py](../tests/test_server.py) | Six HTTP integration tests                                               |
| [pyproject.toml](../pyproject.toml)             | Python version, SDK dependency, Microsoft package source                 |
| [uv.lock](../uv.lock)                           | Resolved dependency versions                                             |
| [requirements.txt](../requirements.txt)         | Exported dependencies for Azure remote build                             |
| [host.json](../host.json)                       | Azure Functions self-hosted MCP custom-handler configuration             |
| [.env.example](../.env.example)                 | Local environment variable template                                      |
| [.funcignore](../.funcignore)                   | Exclusions for Functions publishing workflows                            |
| [.gitignore](../.gitignore)                     | Local environment/cache exclusions                                       |
| [README.md](../README.md)                       | Shorter setup and operating reference                                    |

The `.venv` directory is local. It is not uploaded to Azure. Azure installs
Linux-compatible dependencies during its remote build.

## 4. Python environment and package source

### 4.1 Prerequisites

For local development:

1. Install Python 3.14 or later, matching the project's declared minimum.
2. Install `uv`.
3. Open the project in VS Code.
4. Use a PowerShell terminal in the project directory.

For deployment, also install Azure CLI and ensure you have permission to create
the required Azure resources and assign the managed identity's storage role.
Node.js is optional; it was used for JavaScript syntax checking, not to build
or run the app.

### 4.2 Configure the requested package source

We configured the default `uv` package index in
[pyproject.toml](../pyproject.toml):

```toml
[project]
name = "copilot-studio-mcp-app"
version = "0.1.0"
requires-python = ">=3.14"
dependencies = [
    "mcp[cli]>=1.26,<2",
]

[[tool.uv.index]]
name = "microsoft"
url = "https://packagefeedproxy.microsoft.io/pypi/simple/"
default = true
```

This uses the official MCP SDK's bundled FastMCP implementation:

```python
from mcp.server.fastmcp import FastMCP
```

It is not an implementation based on the separate `fastmcp` package. The
implementation session used MCP SDK 1.28.1; the lockfile is the authority for
the resolved dependency set.

### 4.3 Create and synchronize the virtual environment

Run:

```powershell
Set-Location 'C:\D\ToolDevelopment\CopilotStudioMCPApp'
uv venv .venv
uv sync --locked
```

For an existing environment, synchronization is sufficient:

```powershell
uv sync --locked
```

Optional activation:

```powershell
.\.venv\Scripts\Activate.ps1
```

Activation is not required when using `uv run` or the explicit interpreter:

```powershell
uv run --locked python server.py
# Alternative:
.\.venv\Scripts\python.exe server.py
```

**Expected result:** the Python server starts locally, normally on
`http://127.0.0.1:8000`.

Direct PyPI access had TLS problems during setup. We used the requested feed
rather than disabling certificate validation.

## 5. Implementing the FastMCP server

### 5.1 Read settings from environment variables

[server.py](../server.py) uses a typed `Settings` model with:

- `MCP_HOST`, defaulting to `127.0.0.1`.
- `MCP_PORT`, defaulting to `8000`, constrained to a valid port.
- `MCP_ALLOWED_HOSTS`.
- `MCP_ALLOWED_ORIGINS`.
- Optional local values from `.env`.

The local defaults allow loopback access only. Azure adds the exact deployed
hostname and HTTPS origin.

DNS rebinding protection remains enabled. We did not allow arbitrary hosts or
turn off the check to make remote calls work.

### 5.2 Define the category data and output models

The choices live on the server:

```python
Category = Literal["Food", "Drink", "Hobby"]
CHOICES = {
    "Food": ["Sushi", "Pizza", "Pasta"],
    "Drink": ["Coffee", "Tea", "Water"],
    "Hobby": ["Reading", "Gaming", "Travel"],
}
```

Two Pydantic output models describe the tool results:

- `FavoritesForm`: categories, category, favorite.
- `FavoriteSelection`: category, favorite, message.

Returning models gives the host structured content rather than relying on
extracting values from prose.

### 5.3 Configure transport

The final server configuration includes:

```python
stateless_http=True,
json_response=False,
```

and starts with:

```python
mcp.run(transport="streamable-http")
```

Important distinction:

- The transport is **Streamable HTTP**, at `/mcp`.
- `json_response=False` allows streamed `text/event-stream` responses to POST
  requests.
- This is **not** a migration to the older standalone SSE transport.

We originally used JSON responses. Streamed responses were retained after
successful real-host tests, although subsequent testing still showed
intermittent missing forms. This is a tested compatibility choice, not proof
that response framing was the only cause.

### 5.4 Register the HTML resource

The resource decorator specifies:

```python
UI_URI = "ui://favorites/form.html"
UI_MIME = "text/html;profile=mcp-app"
```

The resource reads [web/favorites.html](../web/favorites.html) as UTF-8.
Its UI metadata includes:

```json
{
  "ui": {
    "prefersBorder": false,
    "csp": {
      "connectDomains": [],
      "resourceDomains": []
    }
  }
}
```

Empty external-domain allowlists are possible because the UI is self-contained.
The host remains responsible for creating the actual sandbox.

### 5.5 Register `show_favorites`

This tool:

1. Has a user-facing title, **Show My Favorites form**.
2. Describes when the agent should call it.
3. Returns all categories and the Food / Sushi defaults.
4. Declares the UI resource in tool metadata:

```python
meta={"ui": {"resourceUri": UI_URI}}
```

In the MCP tool descriptor this becomes `_meta.ui.resourceUri`.
Without this association, the host may treat the output as ordinary tool data
rather than an app.

### 5.6 Register `save_favorite`

This tool:

1. Accepts a typed category and favorite string.
2. Checks that the favorite belongs to the category.
3. Raises an explicit validation error for invalid combinations.
4. Returns the selection and a message such as:
   `My favorite food is Pasta.`
5. Does not write a file or database record.

Its UI visibility metadata is:

```python
meta={"ui": {"visibility": ["app"]}}
```

This requests app-only access in compatible hosts. Seeing the tool in an
editor's permission list is not by itself evidence that the model can call it.

### 5.7 Add development routes

- `GET /health` returns `{"status": "ok"}`.
- `GET /preview` returns the local preview host HTML.

These are ordinary FastMCP custom routes. When hosted behind our Azure
Functions configuration, they are protected by function-key authentication too.

## 6. Implementing the HTML app

### 6.1 Build the visual form

[web/favorites.html](../web/favorites.html) contains:

1. Inline CSS with light/dark theme variables.
2. An original inline SVG robot.
3. A heading and short explanatory sentence.
4. A labeled Category `<select>`.
5. A labeled favorite `<select>`.
6. A Save button.
7. An accessible live status region.

The form starts disabled until the host handshake and tool result provide
valid data. This prevents submitting before initialization.

### 6.2 Handle dependent choices

When Category changes:

1. Look up that category's choices.
2. Replace the second dropdown's options.
3. Change the label to “Choose a food,” “Choose a drink,” or “Choose a hobby.”
4. Reset the status to the prompt to save.

Option values are assigned through DOM APIs rather than interpolated into
HTML strings.

### 6.3 Implement the MCP Apps bridge

The app implements the necessary JSON-RPC `postMessage` exchange directly.
It does not require a separate JavaScript package or frontend build.

The handshake uses:

1. `ui/initialize`.
2. MCP Apps protocol version `2026-01-26`.
3. `ui/notifications/initialized`.
4. Host notifications carrying the originating tool result.

Requests have unique IDs. Pending promises are tracked in a map, and matching
responses resolve or reject the appropriate request.

### 6.4 Validate message source

Incoming bridge messages are accepted only from the parent window:

```javascript
if (event.source !== window.parent) return;
```

Outgoing messages use `"*"` as the target origin because a host-managed sandbox
can have an opaque origin. That does not justify accepting arbitrary incoming
messages: the source check is still required.

### 6.5 Submit in two stages

The Save click handler:

1. Disables the fieldset.
2. Changes the button text to **Sharing...**.
3. Calls `tools/call` for `save_favorite`.
4. Rejects tool errors or inconsistent structured results.
5. Calls `ui/message` with the validated server message.
6. Shows success only after the host response.
7. Re-enables the fields when the operation finishes.

The chat request uses a content-block array:

```javascript
{
  role: "user",
  content: [{ type: "text", text: selection.message }]
}
```

It is not a plain string payload.

### 6.6 Accommodate sandbox restrictions

The Save button is:

```html
<button id="save" type="button">Save favorite</button>
```

We use a click handler rather than relying on native form submission because
a sandbox without `allow-forms` blocked the earlier submit-event approach.
No browser sandbox policy was weakened.

### 6.7 Handle slow operations honestly

The original request timeout was 15 seconds. Real host operations exceeded it,
so the final timeout is **120,000 ms per bridge request**.

This matters because validation and chat delivery are two sequential requests;
120 seconds is not a guaranteed maximum for the entire user interaction.

On timeout:

- The app says delivery is unconfirmed.
- It does not claim successful sharing.
- It does not automatically retry.
- The user should inspect chat before retrying, because a delayed message may
  already have been delivered.

The fieldset prevents repeated clicks while pending. This is not a server-side
idempotency or exactly-once delivery guarantee.

### 6.8 Support the host lifecycle

The app also handles:

- Host theme and style-variable changes.
- Size notifications using `ResizeObserver`.
- Ping requests.
- Resource teardown, including cancelling pending waits and disabling the UI.

The host ultimately controls the outer iframe size. We did not patch the
Copilot Studio DOM to force a larger frame.

## 7. Building and using the local preview

### 7.1 Why a preview host is necessary

Opening the app HTML directly does not supply an MCP Apps parent host.
The local preview supplies the handshake and tool proxy while using the real
Python endpoint.

[web/preview.html](../web/preview.html):

1. Initializes MCP over HTTP.
2. Lists tools.
3. Finds the UI resource linked from `show_favorites`.
4. Calls `show_favorites`.
5. Reads the HTML resource.
6. Loads it into an iframe with `sandbox="allow-scripts"`.
7. Proxies tool calls back to the real server.
8. Displays submitted messages in a local conversation panel.

The preview imposes a restrictive CSP. Its message panel is **not** Copilot
Studio and does not send anything to your real agent.

### 7.2 Start and check

In PowerShell:

```powershell
Set-Location 'C:\D\ToolDevelopment\CopilotStudioMCPApp'
uv run --locked python server.py
```

In another terminal:

```powershell
Invoke-RestMethod 'http://127.0.0.1:8000/health'
```

Expected response: an object with `status` equal to `ok`.

Open `http://127.0.0.1:8000/preview`.

Then:

1. Verify the initial Food / Sushi state.
2. Switch to Drink and verify Coffee, Tea, Water.
3. Select Tea.
4. Click Save.
5. Verify the local message `My favorite drink is Tea.`
6. Verify the green shared status.
7. Repeat for Hobby.

For a different port:

```powershell
$env:MCP_PORT = '8001'
uv run --locked python server.py
```

Use the matching port for the health check and preview. Stop the local server
with Ctrl+C when finished. The temporary server from our implementation tests
was stopped; the old shared local-browser tab may therefore no longer load.

### 7.3 Support streamed responses locally

After enabling streamed server replies, we updated the preview's RPC parser:

1. Examine the response `Content-Type`.
2. For JSON, parse the normal response envelope.
3. For `text/event-stream`, collect event `data:` content and parse envelopes.
4. Select the response matching the outgoing request ID.
5. Reject unsupported MIME types, missing matches, and JSON-RPC errors.

This keeps the local preview compatible with the final transport setting.

## 8. Automated and browser tests

### 8.1 Run the existing tests

```powershell
uv run --locked python -m unittest discover -s tests -v
uv run --locked python -m compileall -q server.py tests
```

The final protocol test run completed with:

```text
Ran 6 tests
OK
```

The integration tests use Starlette's HTTP test client against the actual
FastMCP ASGI application, not mocked tool functions.

### 8.2 What each test checks

| Test in [test_server.py](../tests/test_server.py)             | What it proves                                                               |
| ------------------------------------------------------------ | ---------------------------------------------------------------------------- |
| `test_tool_metadata_links_to_self_contained_html_resource` | Correct tool/resource association, app-only save metadata, MIME and CSP      |
| `test_show_form_returns_defaults_and_all_options`          | Correct structured defaults and choices                                      |
| `test_every_valid_choice_is_validated_without_persistence` | All nine valid combinations and unchanged fresh defaults                     |
| `test_invalid_submissions_return_explicit_tool_errors`     | Mismatched, unknown, missing, empty, and malicious-looking input is rejected |
| `test_mcp_rejects_untrusted_host_and_origin`               | Host/origin protection rejects unapproved callers                            |
| `test_local_preview_and_health_routes`                     | Health and sandbox-preview routes respond correctly                          |

The test helper was updated to parse streamed replies and require one matching
response ID.

### 8.3 Additional checks performed

During implementation we also checked:

- Python syntax using Pylance tooling and Python compilation.
- JavaScript syntax using Node's syntax checker on the HTML script bodies.
- Browser interaction across all nine choices in the local preview.
- Narrow/mobile layout and keyboard access.
- Theme updates.
- Explicit validation/delivery failure handling.
- Ignoring messages from an unexpected source.
- Actual Copilot Studio rendering and chat submission.

These checks do not replace one another. A passing HTTP test proves the server
contract, not that Copilot Studio actually created an iframe.

## 9. Azure resources and networking

### 9.1 Sign in to the intended Azure tenant

We used the embedded VS Code browser to open Azure Portal. You completed the
interactive sign-in and MFA yourself.

We also used a separate Azure CLI configuration because the machine's default
CLI session belonged to a different account/subscription.

For a future deployment, use an isolated configuration directory:

```powershell
$env:AZURE_CONFIG_DIR = Join-Path $env:LOCALAPPDATA 'CopilotFavoritesAzureCli'
az login --tenant '<azure-tenant-id>' --use-device-code
az account set --subscription '<azure-subscription-id>'
az account show --query '{subscription:name,id:id,tenantId:tenantId}' --output table
```

Use your approved tenant and subscription IDs. Do not copy credentials into commands or this
document. Verify the subscription before provisioning or deploying.

Environment variables do not carry over to a fresh terminal automatically.
Set `AZURE_CONFIG_DIR` again in any new deployment terminal.

### 9.2 Example deployment configuration

The following is a reusable example, not the original deployment inventory.
Choose resource names, region, capacity, and networking according to your
organization's requirements.

| Setting                 | Configured value                      |
| ----------------------- | ------------------------------------- |
| Resource group          | `YOUR-RESOURCE-GROUP`              |
| Region                  | Your approved Azure region         |
| Function App            | `YOUR-FUNCTION-APP`                 |
| Hosting plan type       | Flex Consumption                      |
| Python runtime          | 3.14                                  |
| Current instance memory | 2,048 MiB                             |
| Maximum instances       | 2                                     |
| Always-ready instances  | None                                  |
| Storage account         | `YOUR-STORAGE-ACCOUNT`              |
| Virtual network         | `YOUR-VIRTUAL-NETWORK`              |
| Blob private endpoint   | `YOUR-BLOB-PRIVATE-ENDPOINT`        |
| Private DNS zone        | `privatelink.blob.core.windows.net` |
| DNS VNet link           | `YOUR-DNS-VNET-LINK`                |
| Application Insights    | Not enabled                           |

The app initially used 512 MiB. We changed it to 2,048 MiB after your approval.

### 9.3 Resource creation sequence

Use Azure Portal or Azure CLI. The example provisioning sequence is:

1. **Confirm region, subscription, and charges.**
   - Use your approved Azure region.
   - Use Flex Consumption with Python 3.14.
   - Retain scale-to-zero and a maximum of two instances.
2. **Create the resource group.**
   - Group the Function App, storage, and networking resources together.
3. **Create the storage account.**
   - Preserve disabled public network access.
   - Disable shared-key access.
4. **Create a VNet and two subnets.**
   - One delegated subnet for Functions integration.
   - One separate subnet for the Blob private endpoint.
5. **Create and approve the Blob private endpoint.**
   - Target the storage account's Blob service.
6. **Create/link private DNS.**
   - Use `privatelink.blob.core.windows.net`.
   - Link the zone to the VNet so storage names resolve privately.
7. **Create the Function App and enable its system-assigned identity.**
8. **Configure VNet integration.**
9. **Grant the identity the required Blob data role at storage scope.**
10. **Configure identity-based host/deployment storage and MCP application settings.**
11. **Deploy application code with remote build.**

Do not treat this as permission to recreate the existing resources. For a new
deployment, check current regional/runtime availability and portal controls.

### 9.4 Example network layout

Use your organization's approved, non-overlapping address ranges for the VNet
and its subnets. The diagram deliberately omits live network ranges.

```mermaid
flowchart TB
    C[Copilot Studio] -->|Public HTTPS with function key| F[Function App]
    F -->|VNet integration| S[functions subnet]
    subgraph V["YOUR-VIRTUAL-NETWORK: approved address space"]
        S["Functions integration subnet: approved range"]
        E["Private endpoints subnet: approved range"]
        D[Private DNS VNet link]
        S --> E
    end
    E --> P[Blob private endpoint]
    P --> B[Storage Blob service]
    D -. Private name resolution .-> P
```

The Functions subnet was delegated to `Microsoft.App/environments`.

**Important:** private Blob networking does not make the MCP endpoint private.
The MCP HTTPS endpoint remains publicly reachable but requires a function key.
Storage is the service with public networking disabled in this design.

### 9.5 Why we added private networking

Storage public networking was disabled. Instead of weakening that restriction,
we asked for and received approval for private networking and its recurring
charges.

Grant the app's managed identity only the storage permissions required by your
Functions hosting configuration, scoped to the intended storage account.
Review the current Azure Functions identity-based storage requirements and
remove redundant role assignments.

Private endpoints can cost money even while Functions scales to zero.

## 10. Azure Functions configuration

### 10.1 Custom-handler configuration

We added [host.json](../host.json):

```json
{
  "version": "2.0",
  "configurationProfile": "mcp-custom-handler",
  "customHandler": {
    "description": {
      "defaultExecutablePath": "python",
      "arguments": ["server.py"]
    },
    "http": {
      "defaultAuthorizationLevel": "function"
    },
    "port": "8000"
  }
}
```

This uses the Azure Functions **self-hosted MCP custom-handler preview**.
It retains the existing FastMCP server instead of rewriting the tools as
Functions MCP triggers.

`defaultAuthorizationLevel: function` protects proxied routes with a Functions
key, including health and preview.

### 10.2 Application settings

In Azure Portal, open the Function App's environment/application settings.
Example settings (replace all `YOUR-...` placeholders before deployment):

| Name                                    | Value / purpose                                           |
| --------------------------------------- | --------------------------------------------------------- |
| `AzureWebJobsFeatureFlags`            | `EnableMcpCustomHandlerPreview`                         |
| `AzureWebJobsStorage__blobServiceUri` | `https://YOUR-STORAGE-ACCOUNT.blob.core.windows.net`    |
| `AzureWebJobsStorage__credential`     | `managedidentity`                                       |
| `PYTHONPATH`                          | `/home/site/wwwroot/.python_packages/lib/site-packages` |
| `PIP_INDEX_URL`                       | `https://packagefeedproxy.microsoft.io/pypi/simple/`    |
| `MCP_HOST`                            | `0.0.0.0`                                               |
| `MCP_PORT`                            | `8000`                                                  |
| `MCP_ALLOWED_HOSTS`                   | JSON array of approved loopback and exact public hosts    |
| `MCP_ALLOWED_ORIGINS`                 | JSON array of approved loopback and HTTPS origins         |

The host list includes the deployed hostname and its `:443` form. Keep the
existing loopbacks as applicable:

```json
["127.0.0.1:*","localhost:*","[::1]:*","YOUR-FUNCTION-APP.azurewebsites.net","YOUR-FUNCTION-APP.azurewebsites.net:443"]
```

The origin list includes:

```json
["http://127.0.0.1:*","http://localhost:*","http://[::1]:*","https://YOUR-FUNCTION-APP.azurewebsites.net"]
```

The deployment removed the connection-string `AzureWebJobsStorage` setting in
favor of the identity-based settings. Do not add a storage key or connection
string back into source code.

### 10.3 Current scale configuration

The approved memory adjustment was made with:

```powershell
az functionapp scale config set `
  --resource-group 'YOUR-RESOURCE-GROUP' `
  --name 'YOUR-FUNCTION-APP' `
  --instance-memory 2048
```

Verify:

```powershell
az functionapp scale config show `
  --resource-group 'YOUR-RESOURCE-GROUP' `
  --name 'YOUR-FUNCTION-APP' `
  --output json
```

Our final verification showed:

```json
{
  "alwaysReady": [],
  "instanceMemoryMB": 2048,
  "maximumInstanceCount": 2,
  "triggers": null
}
```

This increases allocated-memory billing compared with 512 MiB. It does not
enable always-ready instances.

## 11. Packaging and deployment

### 11.1 Export the locked dependencies

From the project directory:

```powershell
uv export --locked --no-dev --no-hashes --no-emit-project `
  --format requirements-txt --output-file requirements.txt
```

The requested package feed is configured in Azure through `PIP_INDEX_URL`.
We did not depend on embedding feed options in the exported requirements.

### 11.2 Create a clean deployment package

Only these runtime files need to be uploaded:

```text
server.py
host.json
requirements.txt
web\
  favorites.html
  preview.html
```

The ZIP root must contain `server.py` and `host.json` directly, not one extra
parent directory.

A repeatable PowerShell packaging example:

```powershell
Set-Location 'C:\D\ToolDevelopment\CopilotStudioMCPApp'
$buildId = [Guid]::NewGuid().ToString('N')
$stage = Join-Path $env:TEMP "favorites-mcp-stage-$buildId"
$zip = Join-Path $env:TEMP "favorites-mcp-$buildId.zip"

New-Item -ItemType Directory -Path $stage | Out-Null
New-Item -ItemType Directory -Path (Join-Path $stage 'web') | Out-Null
Copy-Item -LiteralPath '.\server.py','.\host.json','.\requirements.txt' `
  -Destination $stage
Copy-Item -LiteralPath '.\web\favorites.html','.\web\preview.html' `
  -Destination (Join-Path $stage 'web')

Get-ChildItem -LiteralPath $stage -Recurse
Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $zip
```

Unique temporary directories avoid accidentally nesting `web\web` when
reusing an existing staging folder.

Do not upload:

- `.venv`.
- `.env`.
- Login/configuration caches.
- Keys or tokens.
- Temporary diagnostic wrappers.
- Test logs or staging archives.
- These documentation screenshots.

Manual ZIP creation does not automatically honor `.funcignore`; the explicit
allowlist above is what keeps the package clean.

### 11.3 Deploy with remote build

After confirming the intended isolated Azure CLI account:

```powershell
az functionapp deployment source config-zip `
  --resource-group 'YOUR-RESOURCE-GROUP' `
  --name 'YOUR-FUNCTION-APP' `
  --src $zip `
  --build-remote true `
  --timeout 1200 `
  --output json
```

Remote build installs dependencies for Azure's Linux Python environment.
Wait for the deployment result and health checks; an initial HTTP 202 only
means deployment was accepted, not completed.

The final clean deployment reported **Deployment was successful.**

### 11.4 Verify the deployed endpoint

Endpoint:

```text
https://YOUR-FUNCTION-APP.azurewebsites.net/mcp
```

We checked:

1. Unauthenticated protected requests return HTTP 401.
2. A request using an approved non-master function key succeeds.
3. MCP initialization works.
4. `tools/list` contains the expected UI metadata.
5. `resources/read` returns the correct MIME and HTML.
6. Deployed HTML contains the 120-second request timeout.
7. Tool replies use streamed response framing.
8. Valid selections pass and invalid combinations fail.
9. The temporary `/mcp-diagnostics` route returns 404.
10. The approved memory/scale settings remain configured.

Authenticated MCP clients must accept both response types:

```http
Accept: application/json, text/event-stream
x-functions-key: <enter-secret-securely>
```

The function key used for these tests was kept in process memory, not printed
or written into a project file.

### 11.5 Clean up deployment-only files and login

After successful verification:

1. Delete only the exact temporary ZIP and staging directory you created.
2. Remove temporary diagnostics.
3. Stop temporary local servers.
4. Sign out the isolated CLI profile:

```powershell
az logout
```

Ensure `AZURE_CONFIG_DIR` still points to the isolated profile first. Do not
sign out or modify another user's/default CLI session accidentally.

Our temporary diagnostic/deployment staging files were removed and the
isolated Azure CLI account was signed out.

## 12. Connecting Copilot Studio

### 12.1 Open the correct agent and environment

Open [Copilot Studio](https://copilotstudio.microsoft.com/) and select your
approved environment and agent. No production environment or agent IDs are
included in this example.

Confirm:

- Agent: your intended test agent.
- Environment: your approved development or test environment.
- The signed-in account has access to that environment and agent.

We switched from the Azure administrative session to the intended Copilot
Studio account. Azure resource administration and Copilot Studio access were
separate sign-in contexts.

### 12.2 Create the custom MCP server connection

In the agent's Build experience:

1. Open **Tools**.
2. Choose **Add tool**.
3. Choose the option to add a **Model Context Protocol (MCP)** server.
4. Enter the name **My Favorites**.
5. Use a description explaining that it opens an interactive form for favorite
   food, drinks, and hobbies.
6. Enter the deployed `/mcp` URL.
7. Select API-key authentication.
8. Choose a header-based key.
9. Enter header name **`x-functions-key`**.
10. Create/select an approved connection to your Function App.

Exact labels can differ between Copilot Studio releases. The required values
are the server URL, header name, connection, and available tools.

### 12.3 Obtain the key securely

In Azure Portal:

1. Open your Function App (`YOUR-FUNCTION-APP`).
2. Open **Functions > App keys**.
3. Copy an approved **non-master** host/function key.
4. Paste it directly into the Copilot Studio connection's secret field.
5. Do not paste it into chat, Markdown, screenshots, source code, or a URL.

Do not use the administrative `_master` key.

We intentionally did not include a screenshot of the App keys page.

### 12.4 Attach and review tools

The server exposes:

- **Show My Favorites form** (`show_favorites`).
- **Validate favorite selection** (`save_favorite`).

Review the connection and permissions, attach the MCP server to the agent, and
save.

During setup, the tool editor showed:

```text
We couldn't load this tool's contract. Try again.
```

A full page reload cleared that warning. A “Connected” label alone was not
sufficient evidence that the Preview session had the tools.

### 12.5 Choose an approved authentication mode

Choose **End user account** or **Shared account** according to your
organization's access policy and the connector's capabilities.

If you select **Shared account**, users of the agent use the configured
connection rather than supplying their own function key. Obtain approval
before enabling this mode.

This is an access-control decision, not just a rendering setting. Review it
before publishing or sharing the agent more broadly.

## 13. Agent instructions

### 13.1 Preserve existing behavior

When adding Favorites to an existing agent, preserve its unrelated behavior:

- Existing workflow instructions and message gates.
- Existing skills.
- Existing workflow tools.
- Knowledge sources.
- Existing channels.

Append a Favorites-specific instruction rather than replacing the existing
instruction text.

### 13.2 Favorites instruction used

```text
For requests to choose, save, or share a favorite food, drink, or hobby, use
the My Favorites MCP server and call show_favorites (Show favorites) to render
its interactive form. Let the user select and press Save favorite in the form.
Do not substitute a text-only form. When the app shares the selected favorite
in the conversation, acknowledge it briefly. Favorites requests are unrelated
to other workflows. A message stating an already selected favorite, such as
"My favorite drink is Tea.", is a completed submission, not a request to open a
form: acknowledge it without calling show_favorites or any other tool. Reopen
the form only when the user explicitly asks to open it or change a choice.
After calling show_favorites, give only a brief loading notice: "The form is
loading below; the first load may take up to two minutes." Do not claim the
form has rendered, and do not list the form options in text. Wait for the app
submission before acknowledging a favorite.
```

The actual observed loading times and intermittent failures mean “up to two
minutes” is a loading notice, not a reliability guarantee.

### 13.3 Save, but do not publish unintentionally

We saved the draft and started new Preview conversations after configuration
changes.

We did **not** click Publish. The existing Published badge refers to the
previously published version and does not mean these draft changes were
released.

## 14. Real Preview acceptance test

### 14.1 Open a fresh test conversation

1. Go to the agent's **Preview** tab.
2. Wait until the chat is ready.
3. Choose **New chat** when you need a clean conversation.
4. Type:

   ```text
   Open the My Favorites form.
   ```
5. Click **Send**.
6. Verify the message actually appears in chat.

In one automated attempt, text remained in the composer rather than sending.
We checked the page and clicked Send explicitly instead of assuming Enter had
submitted it.

### 14.2 Verify the actual app, not just the tool

Look for:

- A real sandboxed iframe.
- The **My Favorites** heading inside it.
- The Category dropdown.
- The dependent favorite dropdown.
- The Save button.

These are insufficient on their own:

- The agent saying “the form is open.”
- A successful tool result.
- An “Applications” container with no iframe.
- A reasoning/loading indicator disappearing.

### 14.3 Submit and check all layers

For the final clean build, we verified:

1. The form rendered after a full Studio page reload.
2. Food / Pasta was selected.
3. Save entered the disabled Sharing state.
4. Chat received `My favorite food is Pasta.`
5. The app displayed `Shared with your agent: Pasta (Food).`
6. The agent replied that the favorite food was Pasta.

Earlier streamed-mode tests also verified Pizza and Travel submissions.
The Pizza interaction took about **52 seconds** to confirm, demonstrating why
the old 15-second timeout was incorrect.

### 14.4 Browser-testing details that mattered

The real app is nested inside two iframes. Automated tests used the equivalent
of:

```javascript
page.frameLocator("iframe").frameLocator("iframe")
```

We brought the embedded browser page to the foreground before interaction.
Background tabs sometimes delayed animation frames and element-stability
checks.

A Playwright wait with a custom timeout must put options in the appropriate
argument position, for example:

```javascript
await page.waitForFunction(
  () => /* condition */,
  null,
  { timeout: 90000 }
);
```

These were test-harness issues. Fixing them did not prove that the app's
intermittent rendering problem was resolved.

## 15. Troubleshooting work and fixes

### 15.1 The initial agent did not see the form tool

**Observed:** Preview said it had no form tool.

**Actions taken:**

1. Inspected the attached MCP connection and tool editor.
2. Confirmed the correct account/environment.
3. Reloaded the editor to clear the contract warning.
4. Changed authentication mode only after your approval.
5. Added Favorites-specific instructions.
6. Saved and started fresh Preview conversations.

**Outcome:** the agent began invoking `show_favorites`.

### 15.2 Tool success did not consistently create an iframe

**Observed:** some requests completed the tool but left an empty Applications
area, with no form iframe.

**Evidence gathered:**

- Direct remote `tools/list`, `resources/list`, and `resources/read`.
- Resource MIME, metadata, CSP, and HTML checks.
- Browser response events associated with the MCP UI resource.
- Temporary boundary tracing of method, path, status, and timing.

The temporary trace showed successful `resources/read` handling, including
very short in-process execution for a measured request. Some end-to-end host
operations still took around a minute.

This means the investigation did not establish that the server omitted the
resource. It also did not prove the internal Copilot host failure mechanism.

The diagnostic route was authenticated, later removed, and verified to return
404. We did not leave a public diagnostics endpoint deployed.

### 15.3 Standard log streaming was unavailable

We tried the Azure log-streaming surfaces. The SCM and Functions admin
log-stream endpoints returned 404, and the portal stream remained blank.

We used temporary, narrowly scoped protocol tracing instead. We did not
disable authentication to obtain logs. Application Insights was not enabled,
so no Application Insights trace history was available.

### 15.4 Memory was close to the initial allocation

**Observed:** memory metrics were roughly 475-481 MiB against a 512 MiB
allocation.

**Action:** explained the billing impact, obtained your approval, and raised
instance memory to 2,048 MiB while retaining:

- Maximum two instances.
- No always-ready instances.
- Scale-to-zero behavior.

**Uncertainty:** we did not prove an out-of-memory crash or restart caused the
missing forms. The memory change should not be described as a confirmed root
cause fix.

### 15.5 Valid saves were falsely timing out

**Observed:** a real favorite reached chat while the form reported an
acknowledgement timeout. Later, Pizza confirmed successfully after about
52 seconds.

**Confirmed issue:** the old 15-second app timeout was too short.

**Fix:** increase each request timeout to 120 seconds, retain explicit failure
messages, and do not add automatic retries.

This is the most directly established application-level defect from the
investigation.

### 15.6 Streamed replies improved observed compatibility

**Experiment:**

1. Test standard streamed Streamable HTTP replies.
2. Verify two fresh chats created the actual form.
3. Verify real submissions and acknowledgements.
4. Persist `json_response=False` in the source.
5. Update local preview and test parsers.
6. Replace temporary compatibility packaging with a clean source deployment.

**Measured behavior:** two initial streamed tests rendered in roughly 72-84
seconds; one encountered a transient platform error before an agent retry.

**Important qualification:** after the clean deployment, another fresh chat
still had no iframe after 150 seconds. A full Studio reload then recovered the
form and the Pasta submission succeeded.

Therefore:

- Streamed mode is the final tested configuration.
- A reload is a tested recovery action.
- Neither is a proven permanent solution to all rendering failures.

### 15.7 Avoid duplicate-submission assumptions

Travel appeared twice in one conversation. The evidence did not establish
exactly why. No automatic app retry was added.

If a request times out, inspect chat before clicking Save again. This demo
does not implement durable idempotency keys or exactly-once delivery.

## 16. Current limitations and operating checklist

### 16.1 What is complete

- [X] Python project and virtual environment.
- [X] Requested Microsoft Python package source.
- [X] FastMCP tools and HTML UI resource.
- [X] Self-contained, category-dependent form.
- [X] Local preview and six passing protocol tests.
- [X] Azure Functions deployment and function-key boundary.
- [X] Managed-identity storage and private Blob networking.
- [X] Copilot Studio MCP connection and saved draft instructions.
- [X] Actual rendered form and confirmed submissions.
- [X] Clean final source deployment.
- [X] Temporary diagnostics removed.
- [X] Local temporary server stopped and isolated Azure CLI signed out.

### 16.2 What is not complete or not promised

- [ ] Reliable rendering on every fresh Preview conversation.
- [ ] Elimination of host-side latency or transient platform errors.
- [ ] Publication of the draft agent changes.
- [ ] Database persistence or a durable user profile.
- [ ] Exactly-once delivery.
- [ ] Production monitoring, load testing, or production-readiness certification.

### 16.3 If you do not see the form

1. Confirm you are using a supported MCP Apps experience.
2. Open the correct agent and environment.
3. Confirm the MCP connection is available and the draft is saved.
4. Start a fresh Preview conversation.
5. Explicitly request the My Favorites form.
6. Allow for the observed slow initial load.
7. Inspect whether an actual iframe appears.
8. If it does not, fully reload Copilot Studio and retry once in a new chat.
9. If still missing, collect the time, conversation/request identifiers, tool
   result, and whether a UI resource/iframe was present for further diagnosis.
10. Do not interpret text claiming the app is open as proof.

Do not repeatedly submit a favorite to troubleshoot a missing acknowledgement;
you could create duplicate conversation messages.

### 16.4 Channel and release considerations

The documentation referenced during implementation describes MCP Apps support
in Microsoft Copilot and Copilot Studio Preview, not ordinary Teams or web chat.
Verify current product support before choosing a production channel.

Before publishing:

1. Resolve or explicitly accept the intermittent-rendering limitation.
2. Review connection permissions, any shared-account access, and key rotation.
3. Review existing workflows for unintended interactions.
4. Decide whether production monitoring is required.
5. Review storage/private-endpoint and Functions costs.
6. Publish only after explicit release approval.

## 17. References

- [Use MCP apps in Copilot Studio](https://learn.microsoft.com/en-us/microsoft-copilot-studio/agents-experience/mcp-apps)
- [Add an MCP server to an agent](https://learn.microsoft.com/en-us/microsoft-copilot-studio/agents-experience/tools-add-mcp-server)
- [MCP Python SDK](https://github.com/modelcontextprotocol/python-sdk)
- [MCP Apps specification used for the bridge](https://github.com/modelcontextprotocol/ext-apps/blob/main/specification/2026-01-26/apps.mdx)
- [uv documentation](https://docs.astral.sh/uv/)
- [Your supplied video reference](https://www.youtube.com/watch?v=-2dULkbqbKU)

The implementation was verified against the written specification and runtime
tests. The supplied video's contents were not available as a usable transcript,
so this guide does not claim to reproduce steps from that video.
