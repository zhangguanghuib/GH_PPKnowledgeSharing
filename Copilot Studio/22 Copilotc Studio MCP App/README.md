# Copilot Studio MCP App - My Favorites

A Python FastMCP server that renders the supplied **My Favorites** form inside
an MCP Apps-compatible conversation. The interface follows the reference
layout, with an original inline SVG robot instead of the screenshot's mascot.

For the detailed implementation history, setup, Azure deployment, Copilot Studio
connection, troubleshooting, and real screenshots, see the
[step-by-step implementation guide](./docs/IMPLEMENTATION-GUIDE.md).

## What it does

- Category-dependent choices: **Food** (Sushi, Pizza, Pasta), **Drink** (Coffee,
  Tea, Water), **Hobby** (Reading, Gaming, Travel).
- Opens with Food / Sushi selected.
- **Save favorite** validates the selection through the MCP server, then sends
  a user message to the current conversation, for example:
  `My favorite food is Sushi.`
- Shows success only after the host acknowledges the conversation message.
  Failures and unconfirmed delivery are displayed explicitly.
- No database, files, browser storage, user identifiers, or shared mutable
  favorite state. Conversation retention is controlled by the Copilot host.

## Setup (Windows PowerShell)

Prerequisites: Python 3.14+ and [uv](https://docs.astral.sh/uv/).
The project uses the SDK's `mcp.server.fastmcp.FastMCP` implementation, pinned
to the stable SDK 1.x API via `mcp[cli]>=1.26,<2` and the checked-in lockfile.

```powershell
uv venv .venv
uv sync --locked
.\.venv\Scripts\Activate.ps1
python server.py
```

Activation is optional: `.\.venv\Scripts\python.exe server.py` also works.
Dependencies resolve through the default Microsoft package source configured
in [pyproject.toml](./pyproject.toml):
`https://packagefeedproxy.microsoft.io/pypi/simple/`.

- MCP endpoint: `http://127.0.0.1:8000/mcp` (Streamable HTTP).
  POST replies use `text/event-stream` framing for tested Copilot Studio
  compatibility; this is not the legacy standalone SSE transport.
- Local interactive preview: `http://127.0.0.1:8000/preview`.
- Health check: `http://127.0.0.1:8000/health`.

The preview uses a sandboxed iframe, performs the MCP Apps handshake, retrieves
the HTML through `resources/read`, and calls the real `save_favorite` tool.
Its conversation panel is a **local test only**, not an actual Copilot agent.
The HTML has no external script, font, stylesheet, or image dependencies.
Node.js and a frontend build are not required.

## Connect to Copilot Studio

Copilot Studio cannot reach your local `127.0.0.1` address. Run the server behind
an organization-approved HTTPS reverse proxy or development tunnel.
For example, if Microsoft Dev Tunnels CLI is already installed and approved:

```powershell
devtunnel user login
devtunnel host -p 8000 --allow-anonymous
```

`--allow-anonymous` exposes this demo publicly. Use it only for temporary,
approved development testing with non-sensitive data; stop the tunnel afterward.
This sample has **no authentication**. Add production authentication and TLS at
your hosting boundary before using real users or sensitive information.

Copy [.env.example](./.env.example) to `.env`. Add the exact hostname and HTTPS
origin reported by your tunnel to the existing lists, for example:

```dotenv
MCP_ALLOWED_HOSTS=["127.0.0.1:*","localhost:*","[::1]:*","YOUR-TUNNEL.devtunnels.ms"]
MCP_ALLOWED_ORIGINS=["http://127.0.0.1:*","http://localhost:*","http://[::1]:*","https://YOUR-TUNNEL.devtunnels.ms"]
```

Replace the example hostname with the actual one. Restart the Python server
after changing `.env`. Keep DNS rebinding protection enabled. You normally do
not need to change `MCP_HOST` for a tunnel targeting the local port.

In the Copilot Studio experience described by the linked documentation:

1. Open your agent, then **Build > Tools > Add tool**.
2. Select **Add > Model Context Protocol (MCP)**.
3. Use name **My Favorites** and description:
   **Show an interactive form when a user wants to choose or share favorite
   food, drinks, or hobbies.**
4. Set the server URL to `https://YOUR-TUNNEL.devtunnels.ms/mcp`.
5. Select the authentication required by your hosting setup. For this
   unauthenticated development demo only, choose **None**.
6. Connect, review the tools, and save. `save_favorite` is app-only metadata;
   compatible hosts hide it from the model while allowing the form to call it.
7. Add these agent instructions:

   ```text
   When the user asks to choose or share a favorite, or asks for the
   My Favorites form, call show_favorites to display the interactive app.
   Do not substitute a text questionnaire for the app. Wait for the user
   to press Save favorite. When a message such as "My favorite food is
   Sushi." arrives, acknowledge the choice; do not reopen the form unless
   the user asks to change it. Favorites are shared in this conversation,
   not stored in a persistent profile.
   ```

8. In **Preview**, say **"Show me the My Favorites form."** Verify the form
   appears, choose an option, and press **Save favorite**. Confirm that the
   agent receives and acknowledges the selected choice.

An ordinary chat message does not automatically render an app: the agent must
invoke `show_favorites`. To open it at the start of every conversation, configure
your agent's conversation-start orchestration to invoke that tool.

## MCP Apps implementation

- `show_favorites` declares
  `_meta.ui.resourceUri = "ui://favorites/form.html"`.
- `resources/read` returns HTML with MIME type `text/html;profile=mcp-app`
  and empty CSP external-domain allowlists.
- The self-contained HTML implements the small JSON-RPC `postMessage` protocol
  directly: `ui/initialize`, `ui/notifications/initialized`, originating tool
  result, `tools/call`, `ui/message`, theme changes, and size notifications.
  Inbound messages are accepted only from the parent iframe.
- `save_favorite` checks category membership server-side. It is intentionally
  stateless; the app's separate `ui/message` delivers the selection to chat.
  If delivery times out, check the conversation before retrying to avoid
  duplicating a message that the host may already have accepted.
- App requests allow 120 seconds for remote host operations. Save remains
  disabled while a request is pending; there are no automatic submission retries.

## Azure Functions deployment

### Example deployment configuration

Deployment identifiers are placeholders. Replace them with your own approved
values; this document does not identify a live deployment.

- Function App: `YOUR-FUNCTION-APP`
- Resource group: `YOUR-RESOURCE-GROUP`
- Region / plan: your approved region / Flex Consumption, Python 3.14, 2,048 MiB,
  at most 2 instances, no always-ready instances.
- MCP endpoint: `https://YOUR-FUNCTION-APP.azurewebsites.net/mcp`
- Authentication: `x-functions-key` header using a non-administrative host key.
- Storage: `YOUR-STORAGE-ACCOUNT`, public network and shared-key access disabled;
  system-assigned managed identity, VNet integration, and private Blob endpoint.
- Application Insights is not enabled for this demo.

The deployed endpoint was verified for unauthenticated HTTP 401 responses,
authenticated health checks, MCP initialization, tool metadata, HTML resource
MIME/CSP, all nine valid choices, and invalid-selection errors.

### Copilot Studio integration status

Open [Copilot Studio](https://copilotstudio.microsoft.com/) and select your
approved environment and agent. Create a connection to your Function App.
Choose an authentication mode according to your access policy. If you choose
**Shared account**, users of the agent use the configured function-key
connection. Review that access before publishing or sharing.

Favorites-specific instructions were appended without changing the existing
workflow rules, tools, skills, knowledge, or channels. The changes are
saved as a **draft**; the agent was not republished.

Observed in the embedded VS Code browser:

- With streamed Streamable HTTP replies, the actual sandboxed form rendered
  in two fresh Preview conversations. Earlier JSON-response attempts sometimes
  completed the tool without displaying an app iframe.
- Food / Pizza and Hobby / Travel submissions displayed confirmed success,
  reached the conversation, and received agent acknowledgements. Pizza took
  52 seconds, exceeding the previous 15-second app request timeout; the timeout
  is now 120 seconds.
- Initial rendering still took roughly 72-84 seconds in these tests. One
  attempt encountered a transient platform error before an agent retry.
  These changes do not eliminate host latency or guarantee every platform
  request succeeds. A successful tool result alone does not prove rendering.
- After deploying the clean source build, another fresh Preview conversation
  completed the tool but still had no app iframe after 150 seconds. The
  authenticated deployed resource and streamed tool responses passed direct
  checks. Repeat rendering is therefore still intermittent and unresolved;
  the two earlier successful conversations do not establish reliability.
- A subsequent full Copilot Studio page reload and explicit form request
  successfully rendered the final clean build. Reloading is a tested recovery
  step, not a proven permanent fix. Food / Pasta then displayed
  **Shared with your agent**, reached chat, and received an acknowledgement.
- Completed favorite statements were acknowledged without reopening the form.

During setup, the tool editor temporarily showed
**We couldn't load this tool's contract. Try again.** A full page reload cleared
that warning. Save the agent and start a fresh Preview conversation after
changing its tools or instructions.

Open your Function App in [Azure Portal](https://portal.azure.com/).
Retrieve the key under **App keys** and configure it in the Copilot Studio MCP
connection. No function key is stored in this repository.

### Hosting configuration

The app also includes [host.json](./host.json) for the Azure Functions
**self-hosted MCP custom-handler preview**, hosted on **Flex Consumption**.
It preserves the FastMCP server and its `/mcp` endpoint rather than replacing
tools with Functions MCP triggers.

- Python runtime: **3.14**; handler port: **8000**.
- `host.json` requires **function-key authentication** for proxied routes.
- [requirements.txt](./requirements.txt) is generated from the uv lockfile for
  the Linux remote build:

  ```powershell
  uv export --locked --no-dev --no-hashes --no-emit-project --format requirements-txt --output-file requirements.txt
  ```

- Required Azure application settings:
  - `AzureWebJobsFeatureFlags=EnableMcpCustomHandlerPreview`
  - `PYTHONPATH=/home/site/wwwroot/.python_packages/lib/site-packages`
  - `PIP_INDEX_URL=https://packagefeedproxy.microsoft.io/pypi/simple/`
  - `MCP_HOST=0.0.0.0` and `MCP_PORT=8000`
  - `MCP_ALLOWED_HOSTS`: JSON list containing the app's exact hostname plus
    the existing loopback hosts.
  - `MCP_ALLOWED_ORIGINS`: JSON list containing the app's HTTPS origin plus
    the existing loopback origins.
- Use managed identity for host and deployment storage. With identity-based
  host storage, set `AzureWebJobsStorage__blobServiceUri` to the Blob service
  URI and `AzureWebJobsStorage__credential=managedidentity`; do not also set
  a connection-string `AzureWebJobsStorage` value. Grant the app identity the
  appropriate Blob data role on its storage account.
- If storage public access is disabled, use Function App VNet integration and
  a Blob private endpoint with linked `privatelink.blob.core.windows.net` DNS.
  Private endpoints have recurring charges even when the app is idle.
- Publish only `server.py`, `host.json`, `requirements.txt`, and `web/`; never
  upload `.venv`, `.env`, login caches, or credentials.

The hosted MCP URL is `https://<function-app-hostname>/mcp`. In Copilot Studio,
configure API-key authentication with header name **`x-functions-key`**. Obtain
a host key from **Azure Portal > Function App > App keys**; do not use or share
the administrative `_master` key. Store the key in the Copilot connection, not
in source code or the server URL.

The hosted preview and health routes are protected too. For a local interactive
preview, continue using `python server.py` without Azure Functions. To run the
Functions host locally, install current Azure Functions Core Tools and use
`func start` with appropriate local settings as described in Microsoft's guide.

## Tests

```powershell
uv run --locked python -m unittest discover -s tests -v
uv run --locked python -m compileall -q server.py tests
```

Tests exercise the actual HTTP JSON-RPC interface: initialization, metadata,
resource MIME/CSP, all nine valid selections, invalid input errors, stateless
behavior, and host/origin protections.

For an interactive check, open `/preview`, change each category, save a choice,
and verify the local conversation panel and success status. Check a narrow
mobile width and keyboard navigation. To validate actual host integration,
repeat in Copilot Studio; local preview is not a substitute for that final test.

## Limitations and troubleshooting

- Per Microsoft's documentation, MCP Apps are supported in **Microsoft Copilot
  and Copilot Studio preview chat**, **not Teams or web chat**.
- Tool output without UI: check the channel, `_meta.ui.resourceUri`, resource
  availability, and exact MIME type. Refresh the server connection after changing
  tools or metadata.
- HTTP 421 / 403 from `/mcp`: verify the exact public hostname / origin in `.env`
  and restart. Do not disable transport security to fix this.
- Form remains disabled: inspect the host's UI initialization and originating
  tool result. Use `/preview` to separate server errors from host integration.
- Message delivery errors are not treated as successful saves. Check connection
  permissions and the host's `ui/message` support.

## References

- [Use MCP apps in Copilot Studio](https://learn.microsoft.com/en-us/microsoft-copilot-studio/agents-experience/mcp-apps)
- [Add an MCP server to an agent](https://learn.microsoft.com/en-us/microsoft-copilot-studio/agents-experience/tools-add-mcp-server)
- [MCP Apps specification](https://github.com/modelcontextprotocol/ext-apps/blob/main/specification/2026-01-26/apps.mdx)
- [User-provided video](https://www.youtube.com/watch?v=-2dULkbqbKU)
  (implementation verified against the written specification; video content
  was not available as a usable transcript).
