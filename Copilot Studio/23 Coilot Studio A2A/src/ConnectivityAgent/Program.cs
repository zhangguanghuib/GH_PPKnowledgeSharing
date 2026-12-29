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
// System-assigned managed identity only outside Development. No key fallback.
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
// Buffer only after authorization; covers every binding and chunked requests on TestServer/IIS.
app.UseMiddleware<ExecutionLimitsMiddleware>();
app.MapGet("/health", () => Results.Ok(new { status = "ok" })).AllowAnonymous();
#pragma warning disable MEAI001 // The official v0.3 host requires its experimental run-mode policy.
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
