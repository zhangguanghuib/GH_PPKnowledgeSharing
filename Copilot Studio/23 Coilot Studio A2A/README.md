# Connectivity Q&A Agent

For the detailed manual walkthrough, see the [development guide](./DEVELOPMENT-GUIDE.md).

## Azure deployment

Deploy to your own Azure resources, for example
`https://<web-app-name>.azurewebsites.net` on a Linux B1 plan.
Choose a region after checking quota, data residency and model availability.

Local infrastructure and identity metadata are written to `.azure/deployment.json`
and excluded from Git along with planning records, verification output and ZIPs.
Reusable provisioning, deployment and live verification scripts are in
`.azure/provision.ps1`, `.azure/deploy.ps1` and `.azure/verify.ps1`.
Run these scripts with PowerShell 7. The optional `AzureConfigDirectory`
parameter selects an isolated Azure CLI sign-in. Provisioning changes Azure
resources; verification makes one short, billable model call.

Provisioning requires `SubscriptionId`, `TenantId`, `WebAppName`,
`ModelResourceGroup` and `ModelAccountName`. Deployment requires `ModelEndpoint`
(your trusted HTTPS OpenAI base ending `/openai/v1/`). Supply these explicitly;
the scripts no longer target a particular subscription or model account.

Before pushing, review the staged diff and Git history. Ignore rules do not
remove files from existing commits. Do not force-add local deployment records,
publish archives, CLI profiles, credentials or test logs. Share only sanitized
source and examples; enter credentials directly in the target platform.

App Service CORS allows the exact Copilot Studio preview origin for browser
discovery. Agent execution still requires the configured Entra audience and
delegated scope. Copilot Studio connection and actual delegated execution must
be verified independently; a successful direct A2A request does not prove that
integration.

Minimal .NET 10 ASP.NET Core application using the **official Microsoft Agent
Framework A2A host** and official A2A SDK. Text-only, no tools, no database,
no persistent sessions, no provider-side stored responses. Infrastructure is
managed separately; this project does not provision Azure resources.

## Paths and protocol

| Purpose | Path |
|---|---|
| Application | `src/ConnectivityAgent/ConnectivityAgent.csproj` |
| Integration tests | `tests/ConnectivityAgent.Tests/ConnectivityAgent.Tests.csproj` |
| Anonymous liveness (not model readiness) | `GET /health` |
| Anonymous v0.3 discovery card | `GET /.well-known/agent-card.json` |
| Anonymous endpoint-scoped v0.3 discovery card | `GET /a2a/.well-known/agent-card.json` |
| JSON-RPC binding (enter this endpoint in Studio) | `POST /a2a` |
| JSON-RPC route alias | `POST /a2a/jsonrpc` |
| Release Linux publish directory | `.azure/publish/` |

**Supported protocol: A2A 0.3.0** over JSON-RPC. The card uses
`url`, `preferredTransport: "JSONRPC"` and `protocolVersion: "0.3.0"`.
The real SDK handler accepts `message/send` with v0.3 `kind` fields.
Both execution paths are tested using the official v0.3 SDK client.
JSON-RPC 2.0 is the envelope version, not the A2A version.
There is no hand-written protocol adapter or metadata-only version relabeling.
External streaming, push notifications, persisted tasks and extended cards
are not supported/advertised. The SDK maps additional task/stream operations;
**every mapped route is protected**, even unsupported operations.

### Copilot Studio compatibility

The target Copilot Studio form explicitly rejected the previous v1 card and
requires v0.3. This build switches to the official v0.3 host and SDK:

| Hosting package | Native SDK dependency |
|---|---|
| `Microsoft.Agents.AI.Hosting.A2A.AspNetCore` **`1.2.0-preview.260421.1`** | `Microsoft.Agents.AI.Hosting.A2A` same version; `A2A` and `A2A.AspNetCore` **`0.3.4-preview`** |

The Responses provider remains on Agent Framework 1.28.0. Local integration
tests exercise the combined assemblies through real SDK requests, including
Responses output and stateless sessions. OpenTelemetry.Api is transitively
pinned to patched 1.15.3 rather than the older host's vulnerable dependency.

Enter `https://<web-app-name>.azurewebsites.net/a2a` in Studio.
Discovery is served at `<endpoint>/.well-known/agent-card.json` and at the root.
Use `ConnectivityQAAgent` if the generated connector name rejects spaces.
Entra OAuth configuration and the existing endpoint URL remain unchanged.
Re-run `.azure/verify.ps1` after deployment for live protocol/model checks;
its saved result distinguishes direct verification from Studio delegation.

After deployment, the operator must configure manual Entra OAuth in Copilot
Studio, use its generated redirect URI, consent/sign in, save the connected
agent, and verify one routed conversation. Enter any client secret directly
in the platform, never in source, shell arguments/logs, or chat. Neither that
interactive setup nor live model inference is part of the offline test suite.

## Configuration

Set environment variables (double underscores map to .NET configuration):

| Variable | Default / requirement |
|---|---|
| `Agent__TenantId` | **Required**; your tenant GUID |
| `Agent__Audience` | **Required**; API app's actual JWT `aud`, normally its client-ID GUID |
| `Agent__RequiredScope` | `access_as_user` (single, case-sensitive delegated scope name) |
| `Agent__PublicUrl` | **Required**; public HTTPS origin, no path/query; used in discovery |
| `Agent__ModelEndpoint` | **Required**; `https://<model-account>.services.ai.azure.com/openai/v1/` |
| `Agent__ModelDeployment` | `gpt-chat-latest` |
| `Agent__ExecutionTimeoutSeconds` | `60`; valid range 1–120 |
| `Agent__MaxOutputTokens` | `512`; valid range 1–4096 |
| `Agent__MaxRequestBodyBytes` | `32768`; valid range 1024–65536 |
| `ASPNETCORE_ENVIRONMENT` | `Production` in Azure; `Development` locally |
| `ASPNETCORE_URLS` | Local example: `http://localhost:5000` |

`ModelEndpoint` is the OpenAI **base**, not the full Responses path. The
official SDK appends `responses`, yielding
`https://<model-account>.services.ai.azure.com/openai/v1/responses`.
Only trusted HTTPS model endpoints ending `/openai/v1/` are accepted.
Treat configuration write access as privileged.

An API app-ID GUID produces the advertised OAuth scope
`api://<Agent__Audience>/access_as_user`. If an app uses a different application
ID URI, align its audience and scope configuration/card deliberately; don't
assume an arbitrary custom app-ID URI equals a v2 JWT audience. The standard
supported setup is app-ID URI `api://<client-ID>` and **v2 access tokens**
(`requestedAccessTokenVersion: 2` on the API registration).

JWT validation checks RS256 signature via Entra OIDC keys, tenant-specific v2
issuer, audience, expiry and `tid`. A space-delimited `scp` must contain the
exact delegated scope. App-only `roles` do not substitute for delegated scope.
Anonymous/invalid tokens receive 401; valid tokens without scope receive 403.
A fallback policy plus explicit policies protects all execution endpoints.
Only health and the root/endpoint-scoped discovery cards are anonymous.

The Azure system-assigned managed identity needs inference permissions on
the existing model account (for example **Cognitive Services OpenAI User**).
The provider credential is **ManagedIdentityCredential** in Production,
**DefaultAzureCredential** in Development (including the current Azure CLI
identity). Token scope is `https://cognitiveservices.azure.com/.default`.
No model keys or inbound OAuth client secrets are needed by this application.

Requests are bounded for both Content-Length and chunked bodies. Model calls
have a cancellation deadline, network timeout, **zero retries**, bounded
output tokens, no tools/background execution, and explicit `store:false`.
Each request gets an unpersisted Agent Framework session; reusing `contextId`
does not recover previous messages. Upstream error details are sanitized;
the official SDK generates A2A protocol errors. Request-body oversize errors
use HTTP 413; the ASP.NET request timeout can produce HTTP 504, while an SDK-
caught model timeout produces an A2A error. Both are bounded. Prompts and
tokens are not logged. Do not enable sensitive SDK/HTTP body diagnostics.
`store:false` is not a guarantee of provider-wide zero-retention policy.

## Build, test and run

Prerequisites: .NET SDK 10.0.405 (or later patch of that feature band) and
ASP.NET Core/.NET runtime **10.0.16 or later .NET 10 patch**. Package versions
are pinned in `Directory.Packages.props` and lock files.

```shell
dotnet restore ConnectivityAgent.slnx --locked-mode
dotnet build ConnectivityAgent.slnx -c Release --no-restore
dotnet test ConnectivityAgent.slnx -c Release --no-restore
```

The checked-in NuGet configuration uses public nuget.org, not machine-specific feeds.

Set the required variables above, then:

```shell
az login --tenant <tenant-id>
dotnet run --project src/ConnectivityAgent --no-launch-profile -- --urls http://localhost:5000
```

For local HTTP, use `ASPNETCORE_ENVIRONMENT=Development` and
`Agent__PublicUrl=http://localhost:5000`. Authentication remains required.
`curl http://localhost:5000/health` and
`curl http://localhost:5000/.well-known/agent-card.json` do not call the model.
Anonymous `POST /a2a` and `POST /a2a/jsonrpc` return 401.

The focused tests keep the real JWT handler and official SDK bindings, replace
only OIDC discovery with an ephemeral test RSA key and model transport with a
local fake. They cover discovery, 401/403, signature/issuer/audience/expiry,
scope boundaries, both JSON-RPC route round trips, actual Responses URL/model/token
limit/`store:false`, no tools, body limits, no session retention, text-only
input, sanitized failures, zero retries and deadlines. **No paid calls.**

## Publish and deploy (operator-owned infrastructure)

```shell
dotnet publish src/ConnectivityAgent/ConnectivityAgent.csproj -c Release -r linux-x64 --self-contained false -p:UseAppHost=false -o .azure/publish
```

Publish is framework dependent: App Service must have patched .NET 10 runtime.
Configure its startup command as:

```shell
dotnet ConnectivityAgent.dll
```

Zip the **contents** of `.azure/publish` at archive root, not the directory
itself, then deploy to the operator-created app:

```shell
az webapp deploy --resource-group <resource-group> --name <app-name> --src-path <zip-path> --type zip
```

Keep HTTPS-only enabled at App Service. Configure App Service ingress/platform
authentication to permit anonymous health/card requests so this application's
JWT policy can protect execution; do not use a platform-only login redirect
in place of bearer-token validation. No authentication bypass is implemented.
After deploying this updated build, verify the new endpoint-scoped card,
`/a2a` execution/401, and actual Studio delegation separately. Earlier operator-
reported v1 model success does not verify the new route deployment or Studio
acceptance. No Studio end-to-end verification is claimed.

### Verified package versions

| Package | Resolved |
|---|---|
| `Microsoft.Agents.AI.Hosting.A2A.AspNetCore` (and core A2A hosting) | `1.2.0-preview.260421.1` |
| `Microsoft.Agents.AI.OpenAI` / Agent Framework core | `1.28.0` |
| `A2A` / `A2A.AspNetCore` | `0.3.4-preview` |
| `OpenTelemetry.Api` (explicit security patch) | `1.15.3` |
| `OpenAI` | `2.14.0` |
| `Microsoft.Extensions.AI.OpenAI` | `10.11.0` |
| `Azure.Identity` | `1.21.0` |
| `System.ClientModel` | `1.16.0` |
| `Microsoft.AspNetCore.Authentication.JwtBearer` / test host | `10.0.16` |
| `Microsoft.Bcl.Cryptography` (explicit security patch) | `10.0.16` |

The official Responses API types and stateless helper are marked experimental
by their packages; diagnostics `OPENAI001`/`MAAI001` are suppressed narrowly
in the model composition file only. The v0.3 host's `MEAI001` run-mode
diagnostic is suppressed around its explicit background-execution policy.
Other warnings remain errors.
