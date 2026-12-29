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
