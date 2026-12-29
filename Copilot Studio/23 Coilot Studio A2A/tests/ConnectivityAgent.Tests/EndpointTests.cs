using A2A;
using ConnectivityAgent;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Xunit.Abstractions;

namespace ConnectivityAgent.Tests;

public sealed class EndpointTests : IClassFixture<AgentApplicationFactory>
{
    private readonly AgentApplicationFactory _factory;
    private readonly ITestOutputHelper _output;
    public EndpointTests(AgentApplicationFactory factory, ITestOutputHelper output)
        => (_factory, _output) = (factory, output);

    [Fact]
    public void ModelEndpointMustBeSuppliedExplicitly()
    {
        var settings = new AgentSettings
        {
            TenantId = AgentApplicationFactory.Tenant,
            Audience = AgentApplicationFactory.Audience,
            PublicUrl = AgentApplicationFactory.Origin
        };

        var error = Assert.Throws<InvalidOperationException>(() => settings.Validate(development: false));
        Assert.Contains("Agent:ModelEndpoint", error.Message);
    }

    [Theory]
    [InlineData("/.well-known/agent-card.json")]
    [InlineData("/a2a/.well-known/agent-card.json")]
    public async Task DiscoveryAndHealthAreAnonymousAndCardMatchesV03(string cardPath)
    {
        using var http = _factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await http.GetAsync("/health")).StatusCode);
        using var card = JsonDocument.Parse(await http.GetStringAsync(cardPath));
        Assert.Equal("0.3.0", card.RootElement.GetProperty("protocolVersion").GetString());
        Assert.Equal(AgentApplicationFactory.Origin + AgentSettings.RpcPath, card.RootElement.GetProperty("url").GetString());
        Assert.Equal("JSONRPC", card.RootElement.GetProperty("preferredTransport").GetString());
        Assert.False(card.RootElement.TryGetProperty("supportedInterfaces", out _));
        Assert.False(card.RootElement.GetProperty("capabilities").GetProperty("streaming").GetBoolean());
        Assert.True(card.RootElement.TryGetProperty("securitySchemes", out _));
        Assert.True(card.RootElement.TryGetProperty("security", out _));
        var oauth = card.RootElement.GetProperty("securitySchemes").GetProperty("entra")
            .GetProperty("flows").GetProperty("authorizationCode");
        Assert.False(oauth.TryGetProperty("pkceRequired", out var pkce) && pkce.GetBoolean());
    }

    [Theory]
    [InlineData("/a2a")]
    [InlineData("/a2a/jsonrpc")]
    public async Task ExecutionWithoutTokenIs401(string path)
    {
        using var http = _factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await http.PostAsync(path, Json("{}"))).StatusCode);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("unrelated", false)]
    [InlineData("not_access_as_user", false)]
    [InlineData("ACCESS_AS_USER", false)]
    [InlineData(null, true)]
    public async Task DelegatedScopeIsRequiredOnBothBindings(string? scope, bool rolesOnly)
    {
        using var http = Authorized(_factory.Token(scope: scope, rolesOnly: rolesOnly));
        foreach (var path in new[] { "/a2a", "/a2a/jsonrpc" })
            Assert.Equal(HttpStatusCode.Forbidden, (await http.PostAsync(path, Json("{}"))).StatusCode);
    }

    [Theory]
    [InlineData("audience")]
    [InlineData("issuer")]
    [InlineData("expired")]
    [InlineData("signature")]
    public async Task InvalidJwtIs401OnBothBindings(string invalid)
    {
        using var http = Authorized(_factory.Token(
            audience: invalid == "audience" ? "wrong" : null,
            issuer: invalid == "issuer" ? "https://wrong.example" : null,
            expired: invalid == "expired", wrongKey: invalid == "signature"));
        foreach (var path in new[] { "/a2a", "/a2a/jsonrpc" })
            Assert.Equal(HttpStatusCode.Unauthorized, (await http.PostAsync(path, Json("{}"))).StatusCode);
    }

    [Fact]
    public async Task WrongTenantClaimIsForbidden()
    {
        using var http = Authorized(_factory.Token(tenant: Guid.NewGuid().ToString()));
        Assert.Equal(HttpStatusCode.Forbidden, (await http.PostAsync("/a2a/jsonrpc", Json("{}"))).StatusCode);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RealSdkBindingsReachResponsesWithBoundedStatelessRequest(bool jsonRpc)
    {
        using var http = Authorized(_factory.Token(scope: "unrelated access_as_user"));
        var client = Client(http, jsonRpc);
        var response = await client.SendMessageAsync(new MessageSendParams
        {
            Message = new AgentMessage
            {
                Role = MessageRole.User,
                MessageId = Guid.NewGuid().ToString(),
                Parts = [new TextPart { Text = "Say hello." }]
            }
        });
        var message = Assert.IsType<AgentMessage>(response);
        Assert.Contains(message.Parts.OfType<TextPart>(), p => p.Text == "Local SDK response.");
        Assert.True(_factory.Model.Requests.TryPeek(out var sent));
        Assert.Equal("https://model.example.test/openai/v1/responses", sent.Uri.AbsoluteUri);
        using var body = JsonDocument.Parse(sent.Body);
        Assert.Equal("gpt-chat-latest", body.RootElement.GetProperty("model").GetString());
        Assert.Equal(512, body.RootElement.GetProperty("max_output_tokens").GetInt32());
        Assert.False(body.RootElement.GetProperty("store").GetBoolean());
        Assert.False(body.RootElement.TryGetProperty("previous_response_id", out _));
        if (body.RootElement.TryGetProperty("tools", out var tools)) Assert.Equal(0, tools.GetArrayLength());
    }

    [Theory]
    [InlineData("/a2a")]
    [InlineData("/a2a/jsonrpc")]
    public async Task OversizeBodiesAre413(string path)
    {
        using var http = Authorized(_factory.Token());
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge,
            (await http.PostAsync(path, Json(new string('x', 32769)))).StatusCode);
    }

    [Fact]
    public void EverySdkExecutionEndpointCarriesExplicitAuthorization()
    {
        _ = _factory.CreateClient();
        var endpoints = _factory.Services.GetRequiredService<EndpointDataSource>()
            .Endpoints.OfType<RouteEndpoint>().ToArray();
        var execution = endpoints.Where(e => e.RoutePattern.RawText!.StartsWith("/a2a", StringComparison.Ordinal) &&
            e.RoutePattern.RawText != AgentSettings.ScopedCardPath).ToArray();
        Assert.NotEmpty(execution);
        foreach (var endpoint in execution)
        {
            _output.WriteLine($"{string.Join(",", endpoint.Metadata.GetMetadata<Microsoft.AspNetCore.Routing.HttpMethodMetadata>()?.HttpMethods ?? [])} {endpoint.RoutePattern.RawText}");
            Assert.Null(endpoint.Metadata.GetMetadata<IAllowAnonymous>());
            Assert.Contains(endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>(),
                a => a.Policy == AgentSettings.ExecutionPolicy);
        }
        Assert.All(endpoints.Where(e => e.Metadata.GetMetadata<IAllowAnonymous>() is not null),
            e => Assert.Contains(e.RoutePattern.RawText, new[] { "/health", "/.well-known/agent-card.json", AgentSettings.ScopedCardPath }));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NonTextIsRejectedBeforeModel(bool jsonRpc)
    {
        using var factory = new AgentApplicationFactory();
        using var http = factory.CreateClient();
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", factory.Token());
        var client = Client(http, jsonRpc);
        await Assert.ThrowsAsync<A2AException>(() => client.SendMessageAsync(new MessageSendParams
        {
            Message = new AgentMessage
            {
                Role = MessageRole.User,
                MessageId = Guid.NewGuid().ToString(),
                Parts = [new DataPart { Data = new Dictionary<string, JsonElement> { ["unsupported"] = JsonSerializer.SerializeToElement(true) } }]
            }
        }));
        Assert.Empty(factory.Model.Requests);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ModelFailuresAreSanitizedAndNotRetried(bool jsonRpc)
    {
        using var factory = new AgentApplicationFactory();
        factory.Model.ResponseStatus = HttpStatusCode.InternalServerError;
        using var http = factory.CreateClient();
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", factory.Token());
        var client = Client(http, jsonRpc);
        var exception = await Assert.ThrowsAsync<A2AException>(() => client.SendMessageAsync(TextRequest("Hello")));
        Assert.DoesNotContain("Sensitive upstream", exception.ToString(), StringComparison.OrdinalIgnoreCase);
        Assert.Single(factory.Model.Requests);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ModelExecutionTimeoutIsBounded(bool jsonRpc)
    {
        using var factory = new AgentApplicationFactory { TimeoutSeconds = 1 };
        factory.Model.DelayUntilCancelled = true;
        using var http = factory.CreateClient();
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", factory.Token());
        http.Timeout = TimeSpan.FromSeconds(10);
        var client = Client(http, jsonRpc);
        var start = System.Diagnostics.Stopwatch.StartNew();
        await Assert.ThrowsAsync<A2AException>(() => client.SendMessageAsync(TextRequest("Hello")));
        Assert.InRange(start.Elapsed, TimeSpan.FromMilliseconds(500), TimeSpan.FromSeconds(8));
        Assert.Single(factory.Model.Requests);
    }

    [Fact]
    public async Task ReusedContextDoesNotRetainPriorPromptOrProviderResponseId()
    {
        using var factory = new AgentApplicationFactory();
        using var http = factory.CreateClient();
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", factory.Token());
        var client = Client(http, false);
        var first = TextRequest("FIRST_UNIQUE_SENTINEL");
        first.Message.ContextId = "shared-test-context";
        await client.SendMessageAsync(first);
        var second = TextRequest("SECOND_UNIQUE_SENTINEL");
        second.Message.ContextId = "shared-test-context";
        await client.SendMessageAsync(second);
        var requests = factory.Model.Requests.ToArray();
        Assert.Equal(2, requests.Length);
        Assert.DoesNotContain("FIRST_UNIQUE_SENTINEL", requests[1].Body);
        Assert.DoesNotContain("previous_response_id", requests[1].Body);
    }

    [Theory]
    [InlineData("/a2a")]
    [InlineData("/a2a/jsonrpc")]
    public async Task CopilotStudioV03MessageSendReachesModel(string path)
    {
        using var factory = new AgentApplicationFactory();
        using var http = factory.CreateClient();
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", factory.Token());
        using var response = await http.PostAsync(path, Json("""
            {"jsonrpc":"2.0","id":"legacy-probe","method":"message/send","params":{
              "message":{"kind":"message","messageId":"legacy-test","role":"user",
                "parts":[{"kind":"text","text":"Hello"}]}}}
            """));
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.False(body.RootElement.TryGetProperty("error", out _), body.RootElement.ToString());
        var result = body.RootElement.GetProperty("result");
        Assert.Equal("message", result.GetProperty("kind").GetString());
        Assert.Equal("agent", result.GetProperty("role").GetString());
        Assert.Equal("Local SDK response.", result.GetProperty("parts")[0].GetProperty("text").GetString());
        Assert.Single(factory.Model.Requests);
    }

    private static A2AClient Client(HttpClient http, bool alias) => new(
        new Uri(AgentApplicationFactory.Origin + (alias ? AgentSettings.RpcAliasPath : AgentSettings.RpcPath)), http);
    private static MessageSendParams TextRequest(string text) => new()
    {
        Message = new AgentMessage
        {
            Role = MessageRole.User,
            MessageId = Guid.NewGuid().ToString(),
            Parts = [new TextPart { Text = text }]
        }
    };
    private HttpClient Authorized(string token)
    {
        var http = _factory.CreateClient();
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return http;
    }
    private static StringContent Json(string body) => new(body, Encoding.UTF8, "application/json");
}
