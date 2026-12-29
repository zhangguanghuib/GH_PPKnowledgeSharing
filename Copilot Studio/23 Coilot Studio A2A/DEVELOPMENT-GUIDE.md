# Build, deploy, connect, and test an Agent Framework A2A agent

This is the step-by-step reproduction guide for the C# agent in this workspace.
It covers the application, Azure hosting, Microsoft Entra authentication,
Copilot Studio connection, and tests.

**Implementation baseline: December 14, 2026.**

> Important: the Copilot Studio environment used in this implementation
> explicitly required **A2A 0.3** and rejected A2A 1.0. This guide deliberately
> reproduces the working **0.3.0 protocol** implementation, not whatever version
> happens to be returned by an unpinned "latest" package today.

## Contents

1. [What you will build](#1-what-you-will-build)
2. [Prerequisites, permissions, and costs](#2-prerequisites-permissions-and-costs)
3. [Record your configuration](#3-record-your-configuration)
4. [Create the C# solution](#4-create-the-c-solution)
5. [Implement the agent](#5-implement-the-agent)
6. [Create the two Entra app registrations](#6-create-the-two-entra-app-registrations)
7. [Build and test locally](#7-build-and-test-locally)
8. [Provision Azure App Service and model permissions](#8-provision-azure-app-service-and-model-permissions)
9. [Configure, publish, and deploy](#9-configure-publish-and-deploy)
10. [Verify the live A2A endpoint](#10-verify-the-live-a2a-endpoint)
11. [Connect from Copilot Studio](#11-connect-from-copilot-studio)
12. [Verify Copilot Studio actually calls the external agent](#12-verify-copilot-studio-actually-calls-the-external-agent)
13. [Troubleshooting](#13-troubleshooting)
14. [Repeat deployments and operational checks](#14-repeat-deployments-and-operational-checks)
15. [Acceptance checklist and implementation status](#15-acceptance-checklist-and-implementation-status)
16. [References](#16-references)

## 1. What you will build

### 1.1 Architecture

```text
User
  |
  v
Copilot Studio parent agent
  |
  | Connected A2A agent / connector connection
  | Authorization: Bearer <delegated Entra token>
  v
Azure App Service: ASP.NET Core / Microsoft Agent Framework
  |
  | Validate JWT signature, issuer, audience, tenant, lifetime, scope
  | Handle official A2A 0.3 JSON-RPC message/send
  | Create a fresh, unpersisted agent session
  v
OpenAI Responses client
  |
  | App Service system-assigned managed identity
  | Cognitive Services OpenAI User on the model resource
  v
Existing Azure AI model deployment: gpt-chat-latest
```

There are **two separate authentication boundaries**:

| Boundary | Caller identity | Credential/token |
|---|---|---|
| Copilot Studio -> A2A application | Signed-in user through the connector app registration | Delegated API access token with `access_as_user` |
| A2A application -> model | App Service system-assigned managed identity | Azure AI token obtained by `ManagedIdentityCredential` |

The connector client secret is used by the platform's OAuth connection. It is
**not** the model credential and is **not** an App Service application setting.

### 1.2 Implemented scope

- General-purpose, concise, plain-text Q&A.
- Official Microsoft Agent Framework agent and official A2A host/SDK.
- A2A 0.3.0 over JSON-RPC.
- OAuth authorization-code connection from Copilot Studio.
- No tools, database, file processing, or retained conversation sessions.
- Model requests use `store: false`, no background responses, and zero retries.
- Default limits: 60 seconds, 512 output tokens, and 32,768 request-body bytes.
- Public discovery and health, but authenticated execution.

This is a connectivity-test application, not a fully hardened, multi-tenant,
production agent platform. Do not assume it implements streaming, persistent
tasks, push notifications, rate limiting, a chat website, or a full audit system.
`store: false` is not a guarantee of provider-wide zero retention.

### 1.3 URLs and protocol contract

| Purpose | Relative URL | Authentication |
|---|---|---|
| Liveness | `GET /health` | Anonymous |
| Root Agent Card | `GET /.well-known/agent-card.json` | Anonymous |
| Endpoint-scoped Agent Card | `GET /a2a/.well-known/agent-card.json` | Anonymous |
| A2A execution | `POST /a2a` | Entra bearer token |
| Execution alias | `POST /a2a/jsonrpc` | Entra bearer token |

Enter the **execution endpoint**, ending in `/a2a`, in Copilot Studio.
Do not enter `/health`, the card URL, or the Azure model endpoint.

The three version numbers below are unrelated:

| Value | Meaning |
|---|---|
| `jsonrpc: "2.0"` | JSON-RPC envelope version |
| `protocolVersion: "0.3.0"` | A2A protocol version |
| Agent Card `version: "1.0.0"` | Our application's own version |

The real A2A 0.3 request uses `message/send`, `role: "user"`, and `kind` fields.
Changing only a v1 card's advertised version does **not** implement v0.3.

## 2. Prerequisites, permissions, and costs

### 2.1 Tools

Install these on your development computer:

1. .NET SDK **10.0.405**, or a later patch in the same SDK feature band accepted
   by the supplied SDK pin.
2. .NET/ASP.NET Core runtime **10.0.16 or later .NET 10 patch**.
3. PowerShell **7.3 or later** for the commands in this guide.
4. Azure CLI.
5. VS Code or another C# editor.
6. A normal Microsoft Edge or Chrome browser for OAuth consent.

Open PowerShell and check:

```powershell
dotnet --list-sdks
dotnet --list-runtimes
az version
$PSVersionTable.PSVersion
```

The project targets `net10.0`. Installing an unrelated newer SDK alone does not
satisfy an SDK pin for 10.0.405.

### 2.2 Permissions and service prerequisites

You need:

- Permission to create/manage an App Service plan and web app in the selected
  Azure subscription.
- Permission to assign Azure roles on the existing model resource, such as
  Role Based Access Control Administrator, User Access Administrator, or Owner
  at the relevant scope. Subscription Contributor alone cannot assign roles.
- Permission to create Entra app registrations and service principals.
- Permission to grant the required delegated consent, or access to an admin
  who can grant it under your tenant's policies.
- An existing Azure AI resource with a usable deployment and sufficient quota.
- Network access from App Service to the model endpoint. A role assignment
  does not bypass a private endpoint or resource firewall.
- Access to a Copilot Studio environment where connected A2A agents are
  available and allowed by environment policies.
- Permission to edit the parent agent and create/use the connector connection.

For the simplest reproduction, use the same Entra tenant for the Azure API,
connector app, and the user signing in to the connection. The implementation is
single-tenant. A different tenant requires deliberate guest access or a
separately designed multi-tenant authentication configuration; do not simply
replace the authority with `common`.

### 2.3 Costs and region

The original deployment used a new **Linux B1 App Service plan in West US 3**.
Its planning estimate was approximately USD 13-15/month for hosting, excluding
model usage, Copilot Studio charges, taxes, and any extra services. Check
current Azure pricing before creating resources; this is not a price guarantee.

East US 2 and East US hosting attempts encountered effective quota of zero.
West US 3 succeeded. The existing model remained in East US 2.
Cross-region hosting can affect latency, data-residency review, and cost.
Do not automatically move to another region without checking these constraints.

## 3. Record your configuration

### 3.1 Values for your deployment

The values below are placeholders, not an existing deployment. Create your own
registrations/resources and substitute their values throughout this guide.
Keep actual identifiers and deployment records local; do not commit them.

| Setting | Value to supply |
|---|---|
| Subscription | `<subscription-id>` |
| Entra tenant | `<tenant-id>` |
| Resource group | `rg-a2a-connectivity-test` |
| App Service plan | `asp-a2a-connectivity-test` |
| Web app | `<web-app-name>` |
| Hosting region | `westus3` |
| Public origin | `https://<web-app-name>.azurewebsites.net` |
| API app client ID | `<api-client-id>` |
| Connector app client ID | `<connector-client-id>` |
| Scope name | `access_as_user` |
| Full API scope | `api://<api-client-id>/access_as_user` |
| Model resource group | `<model-resource-group>` |
| Model resource | `<model-account>` |
| Model deployment | `gpt-chat-latest` |
| Model OpenAI base | `https://<model-account>.services.ai.azure.com/openai/v1/` |
| Actual inference endpoint | `https://<model-account>.services.ai.azure.com/openai/v1/responses` |

Open your parent agent in [Copilot Studio](https://copilotstudio.microsoft.com/)
and select your own environment and agent.

### 3.2 Use an isolated Azure CLI profile

This avoids changing the Azure CLI sign-in used by other projects. Run this
in **every new terminal** used for the Azure commands:

```powershell
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true

$env:AZURE_CONFIG_DIR = Join-Path $env:LOCALAPPDATA 'A2AConnectivityAzureCli'
New-Item -ItemType Directory -Path $env:AZURE_CONFIG_DIR -Force | Out-Null

$subscription = '<subscription-id>'
$tenant = '<tenant-id>'

az login --tenant $tenant
az account set --subscription $subscription
az account show --query '{subscription:id,tenant:tenantId}' --output json
```

Stop if either displayed identifier is wrong.

The isolated profile contains cached authentication material. Keep it private,
outside source control, and do not attach it to bug reports.

For the remaining Azure examples, initialize these variables in the same
PowerShell session:

```powershell
$group = 'rg-a2a-connectivity-test'
$region = 'westus3'
$planName = 'asp-a2a-connectivity-test'
$appName = '<web-app-name>'
$base = "https://$appName.azurewebsites.net"

$modelGroup = '<model-resource-group>'
$modelAccount = '<model-account>'
$modelDeployment = 'gpt-chat-latest'
$modelBase = "https://$modelAccount.services.ai.azure.com/openai/v1/"
```

For a new deployment, choose a **globally unique** `$appName`. Only select an
existing web app if you intend to update it.

## 4. Create the C# solution

### 4.1 Choose a new directory or use this workspace

If using this workspace, the source already exists: read the following file
listings and continue with Entra setup/build. Do not scaffold over it.

To reproduce in an empty directory:

```powershell
New-Item -ItemType Directory -Path 'C:\Dev\ConnectivityA2A' | Out-Null
Set-Location 'C:\Dev\ConnectivityA2A'
```

Create `global.json` with:

```json
{
  "sdk": {
    "version": "10.0.405",
    "rollForward": "latestPatch"
  }
}
```

Then scaffold the application:

```powershell
dotnet --version
dotnet new sln --name ConnectivityAgent --format slnx
dotnet new web --name ConnectivityAgent --output '.\src\ConnectivityAgent' --framework net10.0 --no-restore
dotnet sln '.\ConnectivityAgent.slnx' add '.\src\ConnectivityAgent\ConnectivityAgent.csproj'
New-Item -ItemType Directory -Path '.\.azure' -Force | Out-Null
```

### 4.2 Pin the dependency versions

Create `Directory.Build.props` at the solution root:

```xml
<Project>
  <PropertyGroup>
    <RestorePackagesWithLockFile>true</RestorePackagesWithLockFile>
    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
  </PropertyGroup>
</Project>
```

Create `Directory.Packages.props` at the solution root:

```xml
<Project>
  <PropertyGroup>
    <ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally>
    <CentralPackageTransitivePinningEnabled>true</CentralPackageTransitivePinningEnabled>
  </PropertyGroup>
  <ItemGroup>
    <PackageVersion Include="Azure.Identity" Version="1.21.0" />
    <PackageVersion Include="Microsoft.Agents.AI.Hosting.A2A.AspNetCore" Version="1.2.0-preview.260421.1" />
    <PackageVersion Include="Microsoft.Agents.AI.OpenAI" Version="1.28.0" />
    <PackageVersion Include="Microsoft.AspNetCore.Authentication.JwtBearer" Version="10.0.16" />
    <PackageVersion Include="Microsoft.AspNetCore.Mvc.Testing" Version="10.0.16" />
    <PackageVersion Include="Microsoft.Bcl.Cryptography" Version="10.0.16" />
    <PackageVersion Include="OpenTelemetry.Api" Version="1.15.3" />
    <PackageVersion Include="coverlet.collector" Version="6.0.4" />
    <PackageVersion Include="Microsoft.NET.Test.Sdk" Version="17.14.1" />
    <PackageVersion Include="xunit" Version="2.9.3" />
    <PackageVersion Include="xunit.runner.visualstudio" Version="3.1.4" />
  </ItemGroup>
</Project>
```

The intentionally older hosting package resolves official `A2A` and
`A2A.AspNetCore` **0.3.4-preview**. The Responses provider remains on Agent
Framework **1.28.0**. This mixed version pairing was exercised by the local
integration tests and live inference; it is not a recommendation to combine
arbitrary old/new versions.

`Microsoft.Bcl.Cryptography` and `OpenTelemetry.Api` are security patch pins.
Do not remove them merely to make the package list shorter, or suppress
vulnerability warnings to make restore pass.

Create `NuGet.Config`:

```xml
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <clear />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
  </packageSources>
</configuration>
```

### 4.3 Set the application project

Replace the generated application project with the contents below.
Canonical file:
[ConnectivityAgent.csproj](./src/ConnectivityAgent/ConnectivityAgent.csproj).

```xml
<Project Sdk="Microsoft.NET.Sdk.Web">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <RuntimeFrameworkVersion>10.0.16</RuntimeFrameworkVersion>
    <RollForward>LatestPatch</RollForward>
    <RuntimeIdentifiers>linux-x64</RuntimeIdentifiers>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Azure.Identity" />
    <PackageReference Include="Microsoft.Agents.AI.Hosting.A2A.AspNetCore" />
    <PackageReference Include="Microsoft.Agents.AI.OpenAI" />
    <PackageReference Include="Microsoft.AspNetCore.Authentication.JwtBearer" />
    <PackageReference Include="Microsoft.Bcl.Cryptography" />
  </ItemGroup>
</Project>
```

Versions are in the central file, so individual references do not specify
`Version`. The pinned runtime is framework-dependent, not bundled in the zip.
The host must provide a compatible patched .NET 10 runtime.

## 5. Implement the agent

Create the following six C# files under the application directory, replacing
the template's `Program.cs`. All files use the `ConnectivityAgent` namespace
where applicable.

### 5.1 Settings and validation

Canonical file: [AgentSettings.cs](./src/ConnectivityAgent/AgentSettings.cs).

```csharp
namespace ConnectivityAgent;

public sealed class AgentSettings
{
    public const string Name = "connectivity-agent";
    public const string ExecutionPolicy = "DelegatedAgentExecution";
    public const string RpcPath = "/a2a";
    public const string RpcAliasPath = "/a2a/jsonrpc";
    public const string ScopedCardPath = "/a2a/.well-known/agent-card.json";
    public const string ProtocolVersion = "0.3.0";

    public string TenantId { get; set; } = "";
    public string Audience { get; set; } = "";
    public string RequiredScope { get; set; } = "access_as_user";
    public string PublicUrl { get; set; } = "";
    public string ModelEndpoint { get; set; } = "";
    public string ModelDeployment { get; set; } = "gpt-chat-latest";
    public int ExecutionTimeoutSeconds { get; set; } = 60;
    public int MaxOutputTokens { get; set; } = 512;
    public int MaxRequestBodyBytes { get; set; } = 32768;

    public string Authority => $"https://login.microsoftonline.com/{TenantId}/v2.0";
    public string OAuthScope => $"{(Audience.Contains("://", StringComparison.Ordinal) ? Audience.TrimEnd('/') : $"api://{Audience}")}/{RequiredScope}";

    public void Validate(bool development)
    {
        if (!Guid.TryParse(TenantId, out _) || string.IsNullOrWhiteSpace(Audience))
            throw new InvalidOperationException("Agent:TenantId (GUID) and Agent:Audience are required.");
        if (string.IsNullOrWhiteSpace(RequiredScope) || RequiredScope.Any(char.IsWhiteSpace) ||
            RequiredScope.Contains('/'))
            throw new InvalidOperationException("Agent:RequiredScope must be a single delegated scope name.");
        if (!Uri.TryCreate(PublicUrl, UriKind.Absolute, out var publicUri) ||
            !(publicUri.Scheme == "https" || development && publicUri.IsLoopback && publicUri.Scheme == "http") ||
            publicUri.AbsolutePath != "/" || publicUri.Query != "" || publicUri.Fragment != "" ||
            publicUri.UserInfo != "")
            throw new InvalidOperationException("Agent:PublicUrl must be an HTTPS origin (HTTP loopback allowed in Development).");
        if (!Uri.TryCreate(ModelEndpoint, UriKind.Absolute, out var modelUri) ||
            modelUri.Scheme != "https" || !modelUri.AbsolutePath.EndsWith("/openai/v1/", StringComparison.Ordinal) ||
            modelUri.Query != "" || modelUri.Fragment != "" || modelUri.UserInfo != "")
            throw new InvalidOperationException("Agent:ModelEndpoint must be a trusted HTTPS OpenAI base ending /openai/v1/.");
        if (string.IsNullOrWhiteSpace(ModelDeployment))
            throw new InvalidOperationException("Agent:ModelDeployment is required.");
        if (ExecutionTimeoutSeconds is < 1 or > 120 || MaxOutputTokens is < 1 or > 4096 ||
            MaxRequestBodyBytes is < 1024 or > 65536)
            throw new InvalidOperationException("Agent limits: timeout 1..120 seconds, tokens 1..4096, body 1024..65536 bytes.");
    }
}
```

`PublicUrl` must be the origin only, without `/a2a`. The card factory appends
the execution path. `ModelEndpoint` must end in `/openai/v1/`, not `/responses`.
The validation checks the URL structure; it does not implement a host allowlist.
Treat configuration write access as privileged.

### 5.2 Advertise an authentic v0.3 Agent Card

Canonical file: [AgentCardFactory.cs](./src/ConnectivityAgent/AgentCardFactory.cs).

```csharp
using A2A;

namespace ConnectivityAgent;

public static class AgentCardFactory
{
    public static AgentCard Create(AgentSettings settings) => new()
    {
        Name = "Connectivity Q&A Agent",
        Description = "Stateless text-only general Q&A for authenticated A2A connectivity testing.",
        Version = "1.0.0",
        DefaultInputModes = ["text/plain"],
        DefaultOutputModes = ["text/plain"],
        Capabilities = new AgentCapabilities { Streaming = false, PushNotifications = false },
        Url = settings.PublicUrl.TrimEnd('/') + AgentSettings.RpcPath,
        ProtocolVersion = AgentSettings.ProtocolVersion,
        PreferredTransport = AgentTransport.JsonRpc,
        SecuritySchemes = new Dictionary<string, SecurityScheme>
        {
            ["entra"] = new OAuth2SecurityScheme(new OAuthFlows
            {
                AuthorizationCode = new AuthorizationCodeOAuthFlow(
                    new Uri($"https://login.microsoftonline.com/{settings.TenantId}/oauth2/v2.0/authorize"),
                    new Uri($"https://login.microsoftonline.com/{settings.TenantId}/oauth2/v2.0/token"),
                    new Dictionary<string, string> { [settings.OAuthScope] = "Execute text Q&A as the signed-in user." })
            })
        },
        Security =
        [
            new Dictionary<string, string[]> { ["entra"] = [settings.OAuthScope] }
        ],
        Skills =
        [
            new AgentSkill
            {
                Id = "general-qa",
                Name = "General Q&A",
                Description = "Answer a short text question without tools or retained conversation state.",
                Tags = ["question-answering", "connectivity"],
                Examples = ["What is a shipping container?"]
            }
        ]
    };
}
```

The card describes how to authenticate; it does not enforce authentication.
JWT validation and authorization are implemented in `Program.cs`.

### 5.3 Create the Responses-backed Agent Framework agent

Canonical file: [ModelAgentFactory.cs](./src/ConnectivityAgent/ModelAgentFactory.cs).

```csharp
using Azure.Core;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using OpenAI.Responses;
using System.ClientModel.Primitives;

namespace ConnectivityAgent;

#pragma warning disable OPENAI001, MAAI001
public static class ModelAgentFactory
{
    public static AIAgent Create(AgentSettings settings, TokenCredential credential, PipelineTransport transport)
    {
        var responses = new ResponsesClient(
            new BearerTokenPolicy(credential, "https://cognitiveservices.azure.com/.default"),
            new ResponsesClientOptions
            {
                Endpoint = new Uri(settings.ModelEndpoint),
                NetworkTimeout = TimeSpan.FromSeconds(settings.ExecutionTimeoutSeconds),
                RetryPolicy = new ClientRetryPolicy(maxRetries: 0),
                Transport = transport
            });
        var client = responses.AsIChatClientWithStoredOutputDisabled(settings.ModelDeployment, includeReasoningEncryptedContent: false);
        return new TextOnlyChatClient(client, settings).AsAIAgent(new ChatClientAgentOptions
        {
            Name = AgentSettings.Name,
            Description = "Stateless text-only Q&A connectivity test.",
            ChatOptions = new ChatOptions
            {
                Instructions = "You are a helpful general-purpose Q&A assistant. Respond concisely in plain text. " +
                               "You have no tools, storage, files, or memory of previous requests.",
                MaxOutputTokens = settings.MaxOutputTokens,
                AllowBackgroundResponses = false,
                Tools = []
            }
        });
    }
}
#pragma warning restore OPENAI001, MAAI001
```

Key points:

- `ResponsesClient` appends `responses` to the configured OpenAI base.
- The model deployment name is not necessarily the underlying model family.
- `BearerTokenPolicy` gets a model access token using the configured credential.
- `AsIChatClientWithStoredOutputDisabled` disables stored Responses output.
- `AsAIAgent` is the actual Agent Framework agent composition.
- The experimental diagnostics are suppressed only around the relevant code.

### 5.4 Enforce the text-only, bounded model boundary

Canonical file: [TextOnlyChatClient.cs](./src/ConnectivityAgent/TextOnlyChatClient.cs).

```csharp
using Microsoft.Extensions.AI;
using System.Runtime.CompilerServices;

namespace ConnectivityAgent;

internal sealed class TextOnlyChatClient(IChatClient innerClient, AgentSettings settings)
    : DelegatingChatClient(innerClient)
{
    public override async Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        var input = messages.ToList();
        if (input.SelectMany(m => m.Contents).Any(c => c is not TextContent))
            throw new InvalidOperationException("Only plain text input is supported.");
        options = options?.Clone() ?? new();
        options.MaxOutputTokens = settings.MaxOutputTokens;
        options.AllowBackgroundResponses = false;
        options.Tools = [];
        options.ConversationId = null;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(settings.ExecutionTimeoutSeconds));
        try
        {
            return await base.GetResponseAsync(input, options, timeout.Token);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception)
        {
            throw new InvalidOperationException("Model execution failed. Check identity, deployment and service availability.");
        }
    }

    public override async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var response = await GetResponseAsync(messages, options, cancellationToken);
        foreach (var update in response.ToChatResponseUpdates()) yield return update;
    }
}
```

The official host consumes agent updates even for non-streaming requests.
This override converts one bounded model response into internal updates; it
does not advertise external A2A streaming support.

Upstream errors are surfaced as sanitized failures, not successful fallback
answers. Detailed provider errors are intentionally not sent to callers.
The current application is not a full observability implementation; diagnose
with HTTP status, platform health, safe metadata, permissions, and controlled
tests rather than enabling sensitive request/response logging.

### 5.5 Bound incoming request bodies

Canonical file:
[ExecutionLimitsMiddleware.cs](./src/ConnectivityAgent/ExecutionLimitsMiddleware.cs).

```csharp
using Microsoft.AspNetCore.Http.Features;

namespace ConnectivityAgent;

public sealed class ExecutionLimitsMiddleware(RequestDelegate next, AgentSettings settings)
{
    public async Task InvokeAsync(HttpContext context)
    {
        if (!context.Request.Path.StartsWithSegments("/a2a"))
        {
            await next(context);
            return;
        }

        var feature = context.Features.Get<IHttpMaxRequestBodySizeFeature>();
        if (feature is { IsReadOnly: false })
            feature.MaxRequestBodySize = settings.MaxRequestBodyBytes;

        try
        {
            if (context.Request.ContentLength > settings.MaxRequestBodyBytes)
                throw new BadHttpRequestException("Request body exceeds limit.", StatusCodes.Status413PayloadTooLarge);
            using var buffer = new MemoryStream();
            var bytes = new byte[4096];
            while (true)
            {
                int count = await context.Request.Body.ReadAsync(
                    bytes.AsMemory(0, Math.Min(bytes.Length, settings.MaxRequestBodyBytes + 1 - (int)buffer.Length)),
                    context.RequestAborted);
                if (count == 0) break;
                await buffer.WriteAsync(bytes.AsMemory(0, count), context.RequestAborted);
                if (buffer.Length > settings.MaxRequestBodyBytes)
                    throw new BadHttpRequestException("Request body exceeds limit.", StatusCodes.Status413PayloadTooLarge);
            }
            buffer.Position = 0;
            var original = context.Request.Body;
            context.Request.Body = buffer;
            try { await next(context); }
            finally { context.Request.Body = original; }
        }
        catch (BadHttpRequestException ex) when (!context.Response.HasStarted)
        {
            context.Response.StatusCode = ex.StatusCode;
            await context.Response.WriteAsJsonAsync(new
            {
                error = new { code = "invalid_request", message = "Invalid request or request body exceeds configured limit." }
            });
        }
    }
}
```

The middleware buffers at most the configured limit plus one byte, including
chunked requests. It is placed after authorization so anonymous execution
requests are rejected before this application-level buffering.

### 5.6 Wire authentication, the agent, and official SDK routes

Canonical file: [Program.cs](./src/ConnectivityAgent/Program.cs).

```csharp
using A2A;
using A2A.AspNetCore;
using Azure.Core;
using Azure.Identity;
using ConnectivityAgent;
using Microsoft.Agents.AI;
using Microsoft.Agents.AI.Hosting;
using Microsoft.Agents.AI.Hosting.A2A;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.Timeouts;
using Microsoft.IdentityModel.Tokens;
using System.ClientModel.Primitives;

var builder = WebApplication.CreateBuilder(args);
var settings = builder.Configuration.GetSection("Agent").Get<AgentSettings>() ?? new();
settings.Validate(builder.Environment.IsDevelopment());
builder.Services.AddSingleton(settings);
builder.WebHost.ConfigureKestrel(options =>
{
    options.Limits.MaxRequestBodySize = settings.MaxRequestBodyBytes;
    options.Limits.RequestHeadersTimeout = TimeSpan.FromSeconds(15);
});
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(options =>
{
    options.Authority = settings.Authority;
    options.Audience = settings.Audience;
    options.MapInboundClaims = false;
    options.IncludeErrorDetails = false;
    options.RequireHttpsMetadata = true;
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true,
        ValidIssuer = settings.Authority,
        ValidateAudience = true,
        ValidAudience = settings.Audience,
        ValidateLifetime = true,
        RequireExpirationTime = true,
        RequireSignedTokens = true,
        ValidateIssuerSigningKey = true,
        ValidAlgorithms = [SecurityAlgorithms.RsaSha256],
        ClockSkew = TimeSpan.FromSeconds(30)
    };
});
var executionPolicy = new AuthorizationPolicyBuilder(JwtBearerDefaults.AuthenticationScheme)
    .RequireAuthenticatedUser()
    .RequireClaim("tid", settings.TenantId)
    .RequireAssertion(context => context.User.FindAll("scp")
        .SelectMany(c => c.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        .Contains(settings.RequiredScope, StringComparer.Ordinal))
    .Build();
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy(AgentSettings.ExecutionPolicy, executionPolicy);
    options.FallbackPolicy = executionPolicy;
});
builder.Services.AddRequestTimeouts(options => options.AddPolicy("Execution", new RequestTimeoutPolicy
{
    Timeout = TimeSpan.FromSeconds(settings.ExecutionTimeoutSeconds),
    TimeoutStatusCode = StatusCodes.Status504GatewayTimeout,
    WriteTimeoutResponse = context => context.Response.WriteAsJsonAsync(new
    {
        error = new { code = "execution_timeout", message = "Agent execution timed out." }
    })
}));
builder.Services.AddSingleton<TokenCredential>(_ => builder.Environment.IsDevelopment()
    ? new DefaultAzureCredential(new DefaultAzureCredentialOptions { TenantId = settings.TenantId })
    : new ManagedIdentityCredential(ManagedIdentityId.SystemAssigned));
builder.Services.AddSingleton<PipelineTransport>(_ => new HttpClientPipelineTransport());
builder.Services.AddKeyedSingleton<AIAgent>(AgentSettings.Name, (sp, _) =>
    ModelAgentFactory.Create(settings, sp.GetRequiredService<TokenCredential>(), sp.GetRequiredService<PipelineTransport>()));

var app = builder.Build();
app.UseRouting();
app.UseRequestTimeouts();
app.UseAuthentication();
app.UseAuthorization();
app.UseMiddleware<ExecutionLimitsMiddleware>();
app.MapGet("/health", () => Results.Ok(new { status = "ok" })).AllowAnonymous();
#pragma warning disable MEAI001
var taskManager = app.Services.GetRequiredKeyedService<AIAgent>(AgentSettings.Name).MapA2A(
    AgentCardFactory.Create(settings),
    loggerFactory: app.Services.GetRequiredService<ILoggerFactory>(),
    agentSessionStore: new NoopAgentSessionStore(),
    runMode: AgentRunMode.DisallowBackground);
#pragma warning restore MEAI001
app.MapWellKnownAgentCard(taskManager, AgentSettings.RpcPath).AllowAnonymous();
app.MapGroup(AgentSettings.RpcPath).MapWellKnownAgentCard(taskManager, AgentSettings.RpcPath).AllowAnonymous();
A2ARouteBuilderExtensions.MapA2A(app, taskManager, AgentSettings.RpcPath)
    .RequireAuthorization(AgentSettings.ExecutionPolicy).WithRequestTimeout("Execution");
A2ARouteBuilderExtensions.MapA2A(app, taskManager, AgentSettings.RpcAliasPath)
    .RequireAuthorization(AgentSettings.ExecutionPolicy).WithRequestTimeout("Execution");
app.Run();

public partial class Program;
```

Why these details matter:

1. JWT metadata comes from the tenant-specific v2 authority.
2. The API audience is the **API app's client-ID GUID**, not the connector ID.
3. `scp` is split on spaces and checked for an exact, case-sensitive scope.
   An app-only `roles` claim does not satisfy this delegated-user policy.
4. Production uses managed identity only, with no model-key fallback.
5. `NoopAgentSessionStore` does not recover previous sessions from `contextId`.
6. `DisallowBackground` keeps this example synchronous.
7. Both SDK execution routes require authorization and a request timeout.
8. In this v0.3 SDK, `MapWellKnownAgentCard` maps the well-known route.
   The route group is needed for the additional `/a2a/.well-known/...` URL.
   Mapping the root helper twice creates an ambiguous root route.
9. The public partial `Program` class enables `WebApplicationFactory<Program>`
   integration tests.

### 5.7 Configure application defaults

Replace [appsettings.json](./src/ConnectivityAgent/appsettings.json) with:

```json
{
  "Logging": {
    "LogLevel": {
      "Default": "Warning",
      "Microsoft.AspNetCore": "Warning",
      "Microsoft.Agents": "None",
      "Microsoft.Extensions.AI": "None"
    }
  },
  "AllowedHosts": "*",
  "Agent": {
    "TenantId": "",
    "Audience": "",
    "RequiredScope": "access_as_user",
    "PublicUrl": "",
    "ModelEndpoint": "",
    "ModelDeployment": "gpt-chat-latest",
    "ExecutionTimeoutSeconds": 60,
    "MaxOutputTokens": 512,
    "MaxRequestBodyBytes": 32768
  }
}
```

Use your tenant for a separate implementation. Empty audience/public origin
are intentional: startup fails until these required values are supplied.

Environment variables such as `Agent__Audience` override the nested settings.
No client secret, model key, or access token belongs in either settings file.

## 6. Create the two Entra app registrations

Skip creation if you are reusing the existing deployment. Inspect the existing
registrations and reuse their IDs instead of creating duplicates.

### 6.1 Register the A2A API

In [Azure portal](https://portal.azure.com):

1. Switch to the correct directory.
2. Open **Microsoft Entra ID -> App registrations -> New registration**.
3. Name: `a2a-connectivity-test-api`.
4. Supported account types: **Accounts in this organizational directory only**.
5. Leave redirect URI empty for this API registration.
6. Select **Register**.
7. Copy its **Application (client) ID**. This is `$apiClientId`.
8. Under **Expose an API**, set Application ID URI to `api://<apiClientId>`.
9. Add a scope:
   - Scope name: `access_as_user`.
   - Who can consent: choose the option permitted by your tenant; the original
     registration used a user-consentable scope.
   - Admin consent display name: `Invoke the A2A connectivity test agent`.
   - Admin consent description: `Allow authenticated delegated access to the test agent.`
   - If user consent is enabled, supply equivalent user-facing text.
   - State: **Enabled**.
10. Under **Manifest**, ensure the existing `api` object contains
    `"requestedAccessTokenVersion": 2`. Preserve its other properties and scopes.
    Save the manifest.

Do not replace the entire manifest with a fragment. The v2 token setting is
important: this application validates the tenant's v2 issuer and API GUID
audience.

Record:

```powershell
# Existing deployment values; replace for a new registration.
$apiClientId = '<api-client-id>'
$scope = "api://$apiClientId/access_as_user"
```

### 6.2 Allow the Azure CLI client for direct delegated verification

This step supports the `az account get-access-token` test later. It does not
give the CLI user model permissions or make anonymous A2A execution possible.

1. Open the **API registration -> Expose an API**.
2. Under **Authorized client applications**, select **Add a client application**.
3. Client ID: `04b07795-8ddb-461a-bbee-02f9e1bf7b46`
   (Microsoft Azure CLI).
4. Select `access_as_user`.
5. Save.

This preauthorizes that first-party client for this scope. Follow your tenant's
approval requirements; an organization can instead use its own approved test
client, but the CLI token example then needs to be adapted.

### 6.3 Register the Copilot Studio connector client

1. Create a second single-tenant app registration.
2. Name: `a2a-connectivity-test-connector`.
3. Copy its **Application (client) ID** as `$connectorClientId`.
4. Open **API permissions -> Add a permission -> My APIs**.
5. Select the API registration created above.
6. Choose **Delegated permissions -> access_as_user -> Add permissions**.
7. Grant admin consent if required by tenant policy. Confirm the permission is
   granted before testing the connection.
8. Under **Certificates & secrets -> Client secrets -> New client secret**:
   - Use a clear description and an organization-approved short lifetime.
   - Store the secret **Value** immediately in an approved password vault.
   - The secret **ID** is not the secret value.
   - Do not put the value in this guide, source, chat, shell history, or logs.

Record only the non-secret client ID:

```powershell
$connectorClientId = '<connector-client-id>'
```

Do not use the API registration's ID as the connector's client ID.
Do not enable public-client flows to work around a confidential-client error.

The connector's **Web redirect URI** is generated by Power Platform. You will
register its exact value after creating the connector in section 11.
Do not guess it or copy a callback from another environment.

## 7. Build and test locally

### 7.1 Restore and build

From the solution root:

```powershell
dotnet restore '.\ConnectivityAgent.slnx'
dotnet build '.\ConnectivityAgent.slnx' -c Release --no-restore
```

The first restore generates package lock files. Keep them with the source.
For subsequent reproducible restores:

```powershell
dotnet restore '.\ConnectivityAgent.slnx' --locked-mode
```

For a new project with no locks, omit `--locked-mode` for the first restore.
After an intentional package graph change, regenerate locks with
`--force-evaluate`, review the changes, and confirm a locked restore. Do not use
that switch to hide an unexplained dependency mismatch.

### 7.2 Reproduce the offline integration suite

The guide and this workspace form the reproduction kit. Full test source is
provided in the linked files below rather than duplicated here.

If recreating in a new directory:

```powershell
dotnet new xunit --name ConnectivityAgent.Tests `
    --output '.\tests\ConnectivityAgent.Tests' --framework net10.0 --no-restore
dotnet sln '.\ConnectivityAgent.slnx' add '.\tests\ConnectivityAgent.Tests\ConnectivityAgent.Tests.csproj'
```

Then:

1. Replace the generated test project with
   [ConnectivityAgent.Tests.csproj](./tests/ConnectivityAgent.Tests/ConnectivityAgent.Tests.csproj).
   This removes template-specific versions in favor of the central versions.
2. Remove only the generated template test, normally `UnitTest1.cs`, if present.
3. Copy
   [AgentApplicationFactory.cs](./tests/ConnectivityAgent.Tests/AgentApplicationFactory.cs)
   and [EndpointTests.cs](./tests/ConnectivityAgent.Tests/EndpointTests.cs)
   into the new test project directory.
4. Do not copy test `bin` or `obj` directories.
5. Restore again, then run:

```powershell
dotnet restore '.\ConnectivityAgent.slnx'
dotnet test '.\tests\ConnectivityAgent.Tests\ConnectivityAgent.Tests.csproj' `
    -c Release --no-restore
```

This is xUnit v2 on **VSTest**, not Microsoft.Testing.Platform. The baseline
passed **28 test cases**.

The fixture keeps the real JWT validation handler and real A2A/Responses SDKs.
It substitutes local OIDC signing metadata, a test token credential, and a fake
model HTTP transport. It does **not** require Azure login or make paid calls.

Tests cover:

- Both anonymous discovery routes and the v0.3 card shape.
- Anonymous execution 401; missing/wrong delegated scope 403.
- Wrong JWT signature, issuer, audience, expiration, and tenant.
- Both official SDK route round trips.
- Actual `message/send` JSON and v0.3 message results.
- Responses URL, deployment name, 512-token limit, and `store: false`.
- No previous response ID, retained session, or tools.
- Oversized input, non-text rejection, sanitized model errors, and deadlines.
- Explicit authorization on every mapped execution endpoint.

### 7.3 Run the real application locally

In a development terminal, with your isolated Azure CLI profile active:

```powershell
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:Agent__TenantId = $tenant
$env:Agent__Audience = $apiClientId
$env:Agent__PublicUrl = 'http://localhost:5000'
$env:Agent__ModelEndpoint = $modelBase
$env:Agent__ModelDeployment = $modelDeployment

dotnet run --project '.\src\ConnectivityAgent\ConnectivityAgent.csproj' `
    --no-launch-profile -- --urls 'http://localhost:5000'
```

`DefaultAzureCredential` is used in Development. Ensure your intended local
identity has **Cognitive Services OpenAI User** on the model resource if you
want a live local model call. It may select an earlier available credential
instead of Azure CLI if other development credentials are configured.
Do not print credential objects or tokens to diagnose this.

In a second terminal:

```powershell
Invoke-RestMethod 'http://localhost:5000/health'
Invoke-RestMethod 'http://localhost:5000/a2a/.well-known/agent-card.json'

$r = Invoke-WebRequest 'http://localhost:5000/a2a' -Method Post `
    -ContentType 'application/json' -Body '{}' -SkipHttpErrorCheck
[int]$r.StatusCode
```

Expected: health `ok`, card protocol `0.3.0`, and anonymous execution `401`.
None of these checks calls the model.

For authenticated local execution, use section 10's delegated token/request
example with `$base = 'http://localhost:5000'` in the test terminal.

Copilot Studio cannot reach your computer's `localhost`. This walkthrough
uses the Azure deployment rather than a public development tunnel.

## 8. Provision Azure App Service and model permissions

> These steps create billable resources. If you are updating the existing
> deployment, inspect/reuse it instead of blindly rerunning resource creation.

### 8.1 Check the model resource and deployment

Using the Azure CLI session/variables initialized in section 3:

```powershell
az cognitiveservices account show --subscription $subscription `
    --resource-group $modelGroup --name $modelAccount `
    --query '{name:name,location:location,id:id}' --output json

az cognitiveservices account deployment list --subscription $subscription `
    --resource-group $modelGroup --name $modelAccount `
    --query '[].{deployment:name,model:properties.model.name}' --output table
```

Confirm the deployment is exactly `gpt-chat-latest` or replace the configuration
with your own Responses-compatible deployment. Do not substitute an API key
when the intended managed identity has not been configured.

### 8.2 Create hosting

```powershell
az group create --subscription $subscription --name $group `
    --location 'eastus2' --tags 'purpose=a2a-connectivity-test' --output none

az appservice plan create --subscription $subscription `
    --resource-group $group --name $planName `
    --location $region --sku B1 --is-linux --output none

az webapp create --subscription $subscription --resource-group $group `
    --plan $planName --name $appName --runtime 'DOTNETCORE:10.0' `
    --https-only true --assign-identity --output none

az webapp config set --subscription $subscription --resource-group $group `
    --name $appName --always-on true --min-tls-version '1.2' `
    --ftps-state Disabled --output none
```

The resource group's location stores its metadata; it does not force the plan
into the same region. The actual plan/web app are in `$region`.

If creation fails for quota, stop and inspect quota in the intended region.
After approval, select a region/SKU with available capacity. Do not silently
attach the application to someone else's existing plan.

### 8.3 Grant the web app access to the existing model resource

```powershell
$principalId = az webapp identity show --subscription $subscription `
    --resource-group $group --name $appName `
    --query principalId --output tsv

$modelScope = az cognitiveservices account show --subscription $subscription `
    --resource-group $modelGroup --name $modelAccount `
    --query id --output tsv

az role assignment create --subscription $subscription `
    --assignee-object-id $principalId `
    --assignee-principal-type ServicePrincipal `
    --role 'Cognitive Services OpenAI User' `
    --scope $modelScope --output none
```

Allow time for role propagation before inference. Use the model account scope,
not the entire subscription, unless broader access is explicitly required.

For a local live test, a role can also be assigned to an approved development
user at the same scope. The App Service role does not automatically grant the
local developer this access.

### 8.4 Portal equivalent

If preferring the portal:

1. Create a Linux Web App with the .NET 10 runtime and a new B1 plan.
2. Open **Web App -> Identity -> System assigned -> On -> Save**.
3. Open the **existing model resource -> Access control (IAM)**.
4. Add **Cognitive Services OpenAI User**.
5. Choose **Managed identity -> App Service** and select the new web app.
6. Review and assign.
7. In Web App settings, require HTTPS and use TLS 1.2 or higher.

## 9. Configure, publish, and deploy

### 9.1 Application settings

```powershell
az webapp config appsettings set --subscription $subscription `
    --resource-group $group --name $appName --settings `
    "Agent__TenantId=$tenant" `
    "Agent__Audience=$apiClientId" `
    "Agent__PublicUrl=$base" `
    'Agent__RequiredScope=access_as_user' `
    "Agent__ModelEndpoint=$modelBase" `
    "Agent__ModelDeployment=$modelDeployment" `
    'Agent__ExecutionTimeoutSeconds=60' `
    'Agent__MaxOutputTokens=512' `
    'Agent__MaxRequestBodyBytes=32768' `
    'ASPNETCORE_ENVIRONMENT=Production' `
    --output none

az webapp config set --subscription $subscription --resource-group $group `
    --name $appName --startup-file 'dotnet ConnectivityAgent.dll' --output none
```

In the portal these settings are under the web app's environment
variables/application settings; the startup command is under stack/general
configuration. Labels can vary by portal version.

### 9.2 Platform authentication and CORS

The application itself validates bearer tokens. Keep the public health and
card URLs anonymous at the App Service ingress:

- Do not configure App Service Authentication to redirect every anonymous
  request to a sign-in page.
- If platform Authentication is enabled, configure its unauthenticated behavior
  to allow requests through to the application, or deliberately design
  equivalent exclusions. Do not disable the application's JWT checks.
- Ensure any network access restriction permits the required discovery and
  connector callers.

Allow the exact browser origin used for discovery:

```powershell
az webapp cors add --subscription $subscription --resource-group $group `
    --name $appName `
    --allowed-origins 'https://copilotstudio.preview.microsoft.com' --output none
```

If using `https://copilotstudio.microsoft.com`, add that exact origin as well.
Do not use `*` as a shortcut. CORS is not authentication; server-side clients
still need valid bearer tokens.

### 9.3 Publish into a fresh output directory

Use a fresh directory, particularly after changing protocol package versions.
Publishing over an older output directory can leave unrelated old assemblies
in the zip.

```powershell
dotnet restore '.\ConnectivityAgent.slnx' --locked-mode

$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$publishPath = Join-Path $PWD ".azure\publish-$stamp"
$zipPath = Join-Path $PWD ".azure\connectivity-agent-$stamp.zip"

dotnet publish '.\src\ConnectivityAgent\ConnectivityAgent.csproj' `
    -c Release -r linux-x64 --self-contained false `
    -p:UseAppHost=false --no-restore -o $publishPath

if (-not (Test-Path (Join-Path $publishPath 'ConnectivityAgent.dll'))) {
    throw 'Publish did not produce the application DLL.'
}

Compress-Archive -Path (Join-Path $publishPath '*') -DestinationPath $zipPath
```

The zip root must contain `ConnectivityAgent.dll`, its dependencies, and
runtime configuration, not an outer `publish-...` directory.
This is a framework-dependent Linux x64 package.

### 9.4 Deploy

```powershell
az webapp deploy --subscription $subscription --resource-group $group `
    --name $appName --src-path $zipPath --type zip `
    --track-status false --output none
```

The original CLI deployment status polling could appear stuck on "Starting
site" even when the app was healthy. `--track-status false` avoids that wait,
but **CLI success alone does not prove that the new build is serving traffic**.
Proceed with readiness and model verification.

### 9.5 Existing automation scripts

This workspace also contains:

| Script/file | Purpose |
|---|---|
| [provision.ps1](./.azure/provision.ps1) | Create registrations, hosting, identity, and model role assignment |
| [deploy.ps1](./.azure/deploy.ps1) | Apply non-secret settings, configure CORS/startup, zip, and deploy |
| [verify.ps1](./.azure/verify.ps1) | Check live discovery/CORS/401 and make one authenticated model request |
| `.azure/deployment.json` (local, ignored) | Deployment IDs generated during provisioning |
| `.azure/verification.json` (local, ignored) | Last saved direct verification result |

For initial provisioning, supply your own values:

```powershell
& '.\.azure\provision.ps1' -SubscriptionId $subscription -TenantId $tenant `
    -WebAppName $appName -ModelResourceGroup $modelGroup -ModelAccountName $modelAccount `
    -Region $region -AzureConfigDirectory $env:AZURE_CONFIG_DIR
```

After publishing to the script's expected `.azure\publish` directory:

```powershell
& '.\.azure\deploy.ps1' -ModelEndpoint $modelBase -AzureConfigDirectory $env:AZURE_CONFIG_DIR
& '.\.azure\verify.ps1' -AzureConfigDirectory $env:AZURE_CONFIG_DIR
```

The deploy script does not use `$publishPath` from the timestamped manual
example; it expects `.azure\publish`. Use one path consistently.

The provisioning script accepts subscription, tenant, web app and model resource
identifiers explicitly. Review its example resource-group, plan and registration
names before use. It writes ignored local deployment state and can resume portions
of an initial provisioning run, but it is not a general infrastructure
reconciliation engine. Do not rerun it just to publish a code change.

For a newly recreated project, you may copy those three scripts from this
workspace if needed. If using the deploy/verify scripts, supply a corresponding
local `deployment.json` with your own IDs. Keep this state, planning records,
verification output, deployment ZIPs and CLI profiles out of Git. Ignore rules
do not sanitize existing commits; review the intended branch history before
pushing, and do not force-add ignored files.

## 10. Verify the live A2A endpoint

Run these checks before opening the Copilot Studio connection wizard.
Anonymous probes do not incur model usage; the authenticated test does.

### 10.1 Health and version readiness

```powershell
Invoke-RestMethod "$base/health"
$card = Invoke-RestMethod "$base/a2a/.well-known/agent-card.json"
$card | Select-Object name, protocolVersion, preferredTransport, url
```

Expected:

```text
status: ok
protocolVersion: 0.3.0
preferredTransport: JSONRPC
url: https://<your-app>.azurewebsites.net/a2a
```

Check the root card too:

```powershell
$rootCard = Invoke-RestMethod "$base/.well-known/agent-card.json"
if ($rootCard.protocolVersion -ne '0.3.0' -or
    $card.protocolVersion -ne '0.3.0' -or
    $card.preferredTransport -ne 'JSONRPC' -or
    $card.url -ne "$base/a2a") {
    throw 'The expected A2A 0.3 deployment is not ready.'
}
```

If a previous v1 card still appears immediately after deployment, wait briefly
and probe again. Do not change only the card JSON to make this check pass.
Health `ok` proves process liveness, not identity/model readiness.

### 10.2 Verify browser discovery CORS

```powershell
$r = Invoke-WebRequest "$base/a2a/.well-known/agent-card.json" `
    -Headers @{ Origin = 'https://copilotstudio.preview.microsoft.com' }
$r.Headers['Access-Control-Allow-Origin']
```

Expected: `https://copilotstudio.preview.microsoft.com`.
Use the actual Studio origin if testing a different host.

### 10.3 Confirm anonymous execution is rejected

```powershell
foreach ($path in @('/a2a', '/a2a/jsonrpc')) {
    $r = Invoke-WebRequest "$base$path" -Method Post `
        -ContentType 'application/json' -Body '{}' -SkipHttpErrorCheck
    if ([int]$r.StatusCode -ne 401) {
        throw "Expected anonymous 401 at $path, got $([int]$r.StatusCode)."
    }
}
```

Do not change authentication to `None` in order to bypass a failing OAuth setup.

### 10.4 Make a real authenticated v0.3 model request

Use a signed-in Azure CLI user in the API tenant. Section 6.2 must have been
completed, or another approved delegated test-client flow must be used.

The following captures the token only in process memory. Do not run it under
a transcript, echo `$token`, or paste a token into an online JWT decoder.

```powershell
$token = az account get-access-token --subscription $subscription `
    --scope $scope --query accessToken --output tsv
if (-not $token) { throw 'No delegated access token was obtained.' }

try {
    $requestId = [guid]::NewGuid().ToString()
    $request = @{
        jsonrpc = '2.0'
        id = $requestId
        method = 'message/send'
        params = @{
            message = @{
                kind = 'message'
                messageId = [guid]::NewGuid().ToString()
                role = 'user'
                parts = @(
                    @{
                        kind = 'text'
                        text = 'Reply with the single word CONNECTED.'
                    }
                )
            }
        }
    } | ConvertTo-Json -Depth 10

    $reply = Invoke-RestMethod "$base/a2a" -Method Post `
        -Headers @{ Authorization = "Bearer $token" } `
        -ContentType 'application/json' -Body $request -TimeoutSec 90

    if ($reply.error) {
        throw "A2A returned JSON-RPC error code $($reply.error.code)."
    }
    $answer = ($reply.result.parts | ForEach-Object { $_.text }) -join ''
    if ($reply.id -ne $requestId -or $reply.result.kind -ne 'message' -or
        $reply.result.role -ne 'agent' -or $answer.Trim() -ne 'CONNECTED') {
        throw 'A2A response did not match the expected v0.3 model result.'
    }
    'PASS: authenticated A2A 0.3 model response was CONNECTED.'
}
finally {
    $token = $null
}
```

The expected response structure is:

```json
{
  "jsonrpc": "2.0",
  "id": "<same request ID>",
  "result": {
    "kind": "message",
    "messageId": "<server-generated message ID>",
    "role": "agent",
    "parts": [
      { "kind": "text", "text": "CONNECTED" }
    ]
  }
}
```

Additional SDK fields can be present. HTTP 200 alone is insufficient:
JSON-RPC failures can appear in an `error` object in a successful HTTP response.

Successful inference in Production verifies that the application can use the
App Service managed identity to call the model. It does not prove that Copilot
Studio has connected or routed a conversation.

## 11. Connect from Copilot Studio

### 11.1 Open the correct parent agent

1. Open Copilot Studio in **normal Edge or Chrome**, not VS Code's integrated
   browser.
2. Sign in with an identity that can edit the parent agent.
3. Select the correct environment.
4. Open the parent agent.
5. Open **Agents -> Add agent**.
6. Depending on the UI version, select:
   - **Connect to an external agent -> Agent2Agent**, or
   - **A2A agent** directly.

Do not confuse an A2A connected agent with a tool, MCP server, Fabric Data Agent,
or an agent connected through Microsoft 365 Agents SDK.

### 11.2 Enter endpoint and metadata

For this deployment:

```text
https://<web-app-name>.azurewebsites.net/a2a
```

Wait for discovery to finish **before editing the remaining fields**.
The form may populate/reset metadata and authentication choices when the
card request completes.

Use:

| Field | Value |
|---|---|
| Name | `ConnectivityQAAgent` |
| Description | `Use this external agent for general text Q&A and A2A connectivity tests. Delegate requests explicitly asking for ConnectivityQAAgent or an external connectivity test.` |
| Authentication | `OAuth 2.0` |
| OAuth type | `Manual` |

The card's display name is `Connectivity Q&A Agent`; use the compact name above
if connector-name validation rejects spaces or `&`.

The observed UI fetched:

```text
<entered endpoint>/.well-known/agent-card.json
```

Some documentation/UI versions mention `agent.json` instead. This implemented
service exposes the two `agent-card.json` routes listed in section 1.
Do not assume it implements an `agent.json` alias.

### 11.3 Configure Manual OAuth

| Field | Your deployment value |
|---|---|
| Client ID | `<connector-client-id>` |
| Client secret | The connector registration's current secret **Value**, entered directly into the browser |
| Authorization URL | `https://login.microsoftonline.com/<tenant-id>/oauth2/v2.0/authorize` |
| Token URL template | `https://login.microsoftonline.com/<tenant-id>/oauth2/v2.0/token` |
| Refresh URL | `https://login.microsoftonline.com/<tenant-id>/oauth2/v2.0/token` |
| Scopes | `api://<api-client-id>/access_as_user offline_access` |
| Redirect URL | Generated by Power Platform after saving/creating the connector |

Use spaces between scopes. The API's short scope name in application
configuration remains `access_as_user`; the OAuth request uses the full
`api://.../access_as_user` scope URI.

Select **Create** or **Save**, depending on the UI.
This saves the connector definition; it does not necessarily mean a connected
agent has already been added to the parent agent.

### 11.4 Register the generated callback URI

OAuth requires an exact match between the connector's callback and the
connector client's Entra registration.

1. Copy the generated **Redirect URL** from connector configuration. If needed,
   open the existing custom connector's **Security** settings in the same Power
   Platform environment.
2. In Azure portal, open **App registrations -> a2a-connectivity-test-connector**.
3. Select **Authentication**.
4. Add a **Web** platform if none exists.
5. Add the exact generated redirect URI under that Web platform.
6. Preserve any valid redirect URIs used by existing connections.
7. Save.
8. Close an earlier failed authorization window and start a fresh connection
   sign-in. Allow a few minutes for a just-saved registration to propagate.

A callback has this general shape:

```text
https://global.consent.azure-apim.net/redirect/<generated-connector-callback>
```

The placeholder is **not a usable callback**.
Do not generate your own callback from the connector's display name.
Use the current connector's generated URL or the exact URI stated in its
`AADSTS50011` error. Do not decode/rewrite the `-5f`/`-20` segments.

Keep any recorded callback in your ignored local deployment state. The current
connector Security page and Entra registration are authoritative for callbacks.

Optional CLI inspection, without exposing credentials:

```powershell
az ad app show --id $connectorClientId `
    --query '{appId:appId,redirectUris:web.redirectUris}' --output json
```

Confirm that the current generated URI is present before proceeding.

### 11.5 Create the connection, then add the connected agent

1. Back in the A2A wizard, select **Connection -> Create new connection** if
   there is no usable connection.
2. Supply an optional connection display name.
3. Select **Create**.
4. In the authorization window, sign in with a user in the intended API tenant.
5. Review and complete consent, subject to your organization's requirements.
6. Back in Studio, select the successful connection.
7. Select **Add and configure**.
8. Save any connected-agent configuration changes.
9. Confirm the external agent appears in the parent agent's **Agents** list
   and is enabled.

If a connector already exists, reuse it. Recreating it can generate another
callback URL and restart the redirect-registration problem.

For the existing project, the user confirmed that the A2A agent was added.
That confirms the setup milestone, not a successful routed model response.

### 11.6 If the consent pop-up is blocked

1. In a normal browser, allow **pop-ups and redirects** for the exact Studio
   origin you are using.
2. Close the failed connection dialog, refresh Studio, and start again.
3. VS Code's integrated browser blocks these pop-ups; changing normal Edge
   settings does not change the integrated browser's behavior.
4. If normal Edge already allows pop-ups, check third-party-cookie/storage
   restrictions and tracking prevention for the relevant sites.
5. Prefer narrow site exceptions over disabling browser privacy protections
   globally. If needed, test in a clean browser profile without extensions.
6. If a browser setting is locked by enterprise policy, contact the
   administrator; do not attempt to bypass it.

The UI's pop-up message alone does not prove which browser/privacy setting
caused it. Once an Entra error page opens, investigate its actual error code
instead of continuing to change pop-up settings.

## 12. Verify Copilot Studio actually calls the external agent

### 12.1 Connectivity test

1. Open the parent's **Test your agent** pane.
2. Start a **new test session** so the test uses the saved configuration.
3. Submit:

   > Use ConnectivityQAAgent to perform a connectivity test. Ask it to reply
   > with only CONNECTED.

4. Inspect the **activity map**, execution steps, or connected-agent invocation
   details available in that UI version.
5. Confirm all of the following:
   - The parent selected the external A2A connected agent.
   - Its invocation completed without a connection/auth/protocol error.
   - The external-agent result contains `CONNECTED`.
   - A final answer is returned to the user.

**The word CONNECTED in the final chat alone is not evidence of A2A execution.**
The parent model could produce that word without calling anything.
The parent can also paraphrase an external response, so inspect the external
invocation's result, not only the final phrasing.

No publishing is required for the authoring test pane. Publishing to a channel
is a separate step, with its own connection and end-user authentication checks.

### 12.2 Functional Q&A test

Submit:

> Ask ConnectivityQAAgent: What is the difference between authentication and
> authorization? Answer in two sentences.

Again verify an actual external invocation. An answer to a general question
does not by itself identify which model/agent produced it.

### 12.3 If the parent answers directly

1. Confirm the connected agent is saved and enabled.
2. Confirm the parent is configured for the orchestration mode that supports
   invoking connected agents in your environment.
3. Give the connected agent a clear delegation description such as section
   11.2's example.
4. Explicitly name the connected agent in the test prompt.
5. If necessary for this test agent, add a parent instruction:

   > For requests explicitly asking for ConnectivityQAAgent or an A2A
   > connectivity test, delegate to the ConnectivityQAAgent connected agent
   > rather than answering directly.

6. Save, start a new test session, and inspect invocation details again.

Do not infer a transport failure when the orchestrator never selected the
external agent.

### 12.4 Negative and state tests

| Test | Expected behavior |
|---|---|
| Anonymous direct POST | HTTP 401 |
| Valid token without delegated scope | HTTP 403, covered by offline tests |
| Non-text A2A data/file input | Rejected; not sent to model |
| Oversized request | HTTP 413 |
| Model exceeds execution deadline | Bounded A2A failure or HTTP 504 |
| Same `contextId` across direct requests | No server-retained prior conversation |

The parent may include conversation context in a new request or metadata.
Therefore a Copilot conversation that appears to "remember" a fact does not
prove that this server persisted it. The offline test verifies the actual
second Responses request contains neither the first unique prompt nor a
`previous_response_id`.

### 12.5 Safe test evidence

Record:

- Time and environment/parent agent used.
- Connected-agent name and invocation status.
- HTTP/A2A error code if any.
- Whether the invocation result contained `CONNECTED`.
- A screenshot of non-sensitive execution status if needed.

Do not record bearer tokens, secrets, full OAuth callback query strings,
confidential prompts, or provider response bodies in shared logs.
An OAuth redirect URI's fixed base/path is safe configuration; a complete
authorization callback URL can include a sensitive authorization code.

## 13. Troubleshooting

| Symptom | Likely layer | Check / corrective action |
|---|---|---|
| "A2A protocol v1 is not supported; use v0.3" | Protocol compatibility | Verify native v0.3 host/SDK and real `message/send`; redeploy, then inspect the live card |
| JSON-RPC `-32601` for `message/send` | Wrong server protocol/method | A v1 host may expect a different method; card relabeling is not a fix |
| `AADSTS50011` | Entra callback configuration | Add the exact requested callback as a Web redirect on the **connector** registration |
| `AADSTS7000215` / invalid client secret | Connector OAuth credential | Use secret **Value**, not secret ID; confirm it belongs to the connector app and has not expired |
| Consent/admin approval required | Entra policy/API permission | Check delegated API permission and required administrator approval |
| Pop-up blocked | Browser/embedded consent | Use normal Edge/Chrome; check site-specific pop-up and privacy settings |
| Discovery name resets unexpectedly | Card fetch completed late | Wait for discovery, then reapply compact name and Manual OAuth settings |
| Connector name rejected | Connector naming rules | Use `ConnectivityQAAgent`, without spaces or `&` |
| Anonymous discovery returns 401 or login HTML | Ingress/auth routing | Keep only health/card routes anonymous; check App Service platform Authentication |
| Browser card fetch fails but PowerShell works | Browser/CORS/network | Check exact allowed Studio origin, DNS, extensions, and the browser's network failure |
| `ERR_NAME_NOT_RESOLVED` | DNS | Confirm hostname, retry, and investigate DNS; it is not an OAuth secret error |
| A2A HTTP 401 | Inbound JWT | Check API audience, v2 issuer, token expiry/signature, and token acquisition |
| A2A HTTP 403 | Inbound authorization | Check tenant and exact `scp` word `access_as_user`; app-only roles are not enough |
| Model error after A2A authorization succeeds | Outbound inference | Check managed identity, model resource role, propagation, deployment, network, and quota |
| HTTP 413 | Body bound | Inspect request size/history; do not make limits unbounded |
| Timeout / HTTP 504 | Deadline | Check latency and model health; app timeout range is 1-120 seconds and upstream timeouts may be shorter |
| CLI deploy succeeds but card still looks old | Deployment readiness | Wait for restart and probe the live card, rather than trusting CLI completion alone |
| App Service 502/503 or startup failure | Hosting/runtime | Check stack, patched runtime, startup command, root-level DLL in zip, and required settings |
| Local run says identity unavailable | Local environment | Use Development for approved local credential flow; Production intentionally requires managed identity |
| NuGet restore fails after changing host version | Dependency locks/feeds | Review central versions, intentionally reevaluate locks, then confirm locked restore |
| Parent answers but no A2A activity exists | Orchestration | Improve connected-agent metadata/instructions and verify it is enabled |

### 13.1 Distinguish inbound 403 from model-side 403

There are two different permission systems:

- A2A API authorization: JWT issuer/audience/tenant/scope.
- Azure AI authorization: managed identity and Azure role on the model account.

Granting a model role does not repair a wrong inbound token. Changing a
connector scope does not grant the web app model access.

### 13.2 Never fix these problems by weakening security

Do not:

- Turn off JWT signature, audience, or issuer validation.
- Make `/a2a` anonymous because the card itself is public.
- Replace managed identity with a hard-coded model key.
- Use a wildcard redirect URI or replace all existing callbacks blindly.
- Put the connector secret in application settings or a Markdown file.
- Modify `window.open` or browser internals to bypass consent restrictions.
- Enable verbose SDK/HTTP body logging with real credentials/prompts.

If a secret is exposed, revoke it on the connector registration, create a
replacement, and update the connector Security settings. Do not delete the
only valid credential before planning the connection update, unless immediate
revocation is necessary for incident containment.

## 14. Repeat deployments and operational checks

For normal code changes:

1. Edit the existing source.
2. Run the focused offline test suite.
3. Restore in locked mode if the package graph did not change.
4. Publish to a fresh, owned output directory.
5. Zip and deploy the contents.
6. Check actual live card/health/anonymous 401.
7. Run one short authenticated direct model test.
8. Run one Copilot Studio test and verify external-agent invocation.

You do **not** need to recreate the app registrations, secret, plan, or
connector on each deployment. Keeping the same app URL and API identity
preserves the connection configuration.

If changing the app hostname, API audience, tenant, delegated scope, or
connector client, review the card, App Service settings, Entra permissions,
OAuth settings, callbacks, and saved connections as one coordinated change.

Monitor:

- Hosting/model quota and cost.
- Model deployment availability.
- Connector secret expiration and planned rotation.
- .NET runtime servicing and dependency security advisories.
- Preview A2A/Agent Framework/Copilot Studio compatibility.

Do not upgrade the hosting package blindly: retest the real Studio-compatible
protocol and JSON shapes after any dependency change.

Keep logs free of sensitive data. This sample's default logs are deliberately
restricted. Additional safe telemetry, throttling, operational alerting,
resiliency, and production governance need a separate design.

To stop further work on the test deployment, review costs and dependencies
with the resource owner. Stopping a web app does not necessarily stop App
Service plan charges. Do not delete the shared existing model resource or
unrelated resources as test cleanup.

## 15. Acceptance checklist and implementation status

### 15.1 Reproduction checklist

- [ ] Correct Azure tenant/subscription selected in the intended CLI profile.
- [ ] Existing model deployment confirmed.
- [ ] Native A2A v0.3 hosting package and security patch pins restored.
- [ ] API registration exposes delegated `access_as_user` and issues v2 tokens.
- [ ] Connector registration has API delegated permission and a valid secret.
- [ ] CLI test client is preauthorized if using the CLI delegated-token test.
- [ ] Local build succeeds and all 28 baseline tests pass.
- [ ] Linux App Service has the expected runtime, startup command, and settings.
- [ ] System identity has inference permissions at the model resource scope.
- [ ] HTTPS and exact-origin discovery CORS are configured.
- [ ] Root and scoped cards advertise `0.3.0` and the correct execution URL.
- [ ] Anonymous execution returns 401.
- [ ] Authenticated `message/send` returns an agent message containing `CONNECTED`.
- [ ] Current connector callback is registered exactly as a Web redirect URI.
- [ ] Copilot Studio connection is authenticated and external agent added.
- [ ] Studio test evidence shows an actual successful external-agent invocation.

### 15.2 What was actually verified in this implementation

| Milestone | Evidence/status at guide preparation |
|---|---|
| Local offline suite | 28 tests passed after migration to native v0.3 |
| Locked restore and Linux publish | Succeeded |
| Azure deployment | Deployed to the existing web app in West US 3 |
| Live v0.3 discovery and preview-origin CORS | Passed |
| Live anonymous execution | Rejected with HTTP 401 |
| Live authenticated model invocation | Returned `CONNECTED` |
| Saved direct-verification timestamp | `2026-12-14T14:32:41.6522793Z` |
| Copilot Studio external agent added | Confirmed by the user |
| Actual Copilot Studio routed conversation | Not independently verified in the session; follow section 12 |

The saved [verification.json](./.azure/verification.json) records direct endpoint
checks and intentionally says Studio delegation is not yet verified. It is not
a continuous health monitor and must not be interpreted as evidence that a
later deployment or a Studio conversation succeeded.

## 16. References

- [Microsoft Agent Framework overview](https://learn.microsoft.com/en-us/agent-framework/overview/?pivots=programming-language-csharp)
- [A2A 0.3.0 specification](https://a2a-protocol.org/v0.3.0/specification/)
- [A2A current documentation](https://a2a-protocol.org/latest/)
  (use the pinned version for reproducing this implementation)
- [Connect to an A2A agent from Copilot Studio](https://learn.microsoft.com/en-us/microsoft-copilot-studio/add-agent-agent-to-agent)
- [Entra redirect URI mismatch: AADSTS50011](https://aka.ms/redirectUriMismatchError)
- [Power Automate embedded cookie/pop-up troubleshooting](https://learn.microsoft.com/en-us/troubleshoot/power-platform/power-automate/flow-creation/widget-cookies-pop-up-error)
- [VS Code integrated browser navigation limitations](https://code.visualstudio.com/docs/debugtest/integrated-browser#navigation)
- [Azure App Service managed identities](https://learn.microsoft.com/en-us/azure/app-service/overview-managed-identity)
- [Configure an App Service application](https://learn.microsoft.com/en-us/azure/app-service/configure-common)
- [Application source](./src/ConnectivityAgent/)
- [Offline tests](./tests/ConnectivityAgent.Tests/)
- [Short operational README](./README.md)
