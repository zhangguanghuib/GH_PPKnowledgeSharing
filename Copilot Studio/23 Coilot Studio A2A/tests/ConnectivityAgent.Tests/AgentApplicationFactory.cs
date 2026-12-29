using Azure.Core;
using ConnectivityAgent;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using System.ClientModel.Primitives;
using System.Collections.Concurrent;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ConnectivityAgent.Tests;

public sealed class AgentApplicationFactory : WebApplicationFactory<Program>
{
    public const string Tenant = "11111111-2222-3333-4444-555555555555";
    public const string Audience = "aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee";
    public const string Issuer = $"https://login.microsoftonline.com/{Tenant}/v2.0";
    public const string Origin = "https://agent.example.test";
    private readonly RSA _rsa = RSA.Create(2048);
    public StubResponsesHandler Model { get; } = new();
    public int TimeoutSeconds { get; init; } = 60;

    protected override IHost CreateHost(IHostBuilder builder)
    {
        // Host configuration is available during minimal-host CreateBuilder, before fail-fast validation.
        builder.ConfigureHostConfiguration(config => config.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Agent:TenantId"] = Tenant,
            ["Agent:Audience"] = Audience,
            ["Agent:PublicUrl"] = Origin,
            ["Agent:ModelEndpoint"] = "https://model.example.test/openai/v1/",
            ["Agent:ExecutionTimeoutSeconds"] = TimeoutSeconds.ToString()
        }));
        return base.CreateHost(builder);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Production");
        builder.ConfigureServices(services =>
        {
            // Keep the real JwtBearer handler, signature/issuer/audience/lifetime validation and scope policy.
            // Only replace online OIDC key discovery with an ephemeral, local test signing key.
            services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, options =>
            {
                var configuration = new OpenIdConnectConfiguration { Issuer = Issuer };
                configuration.SigningKeys.Add(new RsaSecurityKey(_rsa) { KeyId = "local-test" });
                options.ConfigurationManager = new StaticConfigurationManager<OpenIdConnectConfiguration>(configuration);
            });
            services.RemoveAll<TokenCredential>();
            services.AddSingleton<TokenCredential>(new StubCredential());
            services.RemoveAll<PipelineTransport>();
            services.AddSingleton<PipelineTransport>(new HttpClientPipelineTransport(new HttpClient(Model)));
        });
    }

    public string Token(string? scope = "access_as_user", string? audience = null, string? issuer = null,
        bool expired = false, string? tenant = null, bool wrongKey = false, bool rolesOnly = false)
    {
        var claims = new List<Claim>
        {
            new("tid", tenant ?? Tenant), new("sub", "test-user"), new("oid", "test-user")
        };
        if (scope is not null) claims.Add(new("scp", scope));
        if (rolesOnly) claims.Add(new("roles", "access_as_user"));
        using var other = wrongKey ? RSA.Create(2048) : null;
        var key = new RsaSecurityKey(other ?? _rsa) { KeyId = "local-test" };
        var token = new JwtSecurityToken(issuer ?? Issuer, audience ?? Audience, claims,
            notBefore: DateTime.UtcNow.AddMinutes(-10),
            expires: DateTime.UtcNow.AddMinutes(expired ? -5 : 5),
            signingCredentials: new SigningCredentials(key, SecurityAlgorithms.RsaSha256));
        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing) _rsa.Dispose();
    }
}

public sealed class StubCredential : TokenCredential
{
    public override AccessToken GetToken(TokenRequestContext requestContext, CancellationToken cancellationToken)
        => new("fake-local-model-token", DateTimeOffset.UtcNow.AddHours(1));
    public override ValueTask<AccessToken> GetTokenAsync(TokenRequestContext requestContext, CancellationToken cancellationToken)
        => ValueTask.FromResult(GetToken(requestContext, cancellationToken));
}

public sealed class StubResponsesHandler : HttpMessageHandler
{
    public ConcurrentQueue<(Uri Uri, string Body)> Requests { get; } = new();
    public bool DelayUntilCancelled { get; set; }
    public HttpStatusCode ResponseStatus { get; set; } = HttpStatusCode.OK;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Requests.Enqueue((request.RequestUri!, await request.Content!.ReadAsStringAsync(cancellationToken)));
        if (DelayUntilCancelled) await Task.Delay(Timeout.Infinite, cancellationToken);
        const string response = """
            {
              "id":"resp_local_test","object":"response","created_at":1797248000,
              "status":"completed","model":"gpt-chat-latest",
              "output":[{"type":"message","id":"msg_test","status":"completed","role":"assistant",
                "content":[{"type":"output_text","text":"Local SDK response.","annotations":[]}]}],
              "usage":{"input_tokens":8,"output_tokens":4,"total_tokens":12}
            }
            """;
        return new HttpResponseMessage(ResponseStatus)
        {
            Content = new StringContent(ResponseStatus == HttpStatusCode.OK ? response :
                """{"error":{"message":"Sensitive upstream diagnostic must not escape","type":"server_error"}}""",
                Encoding.UTF8, "application/json")
        };
    }
}
