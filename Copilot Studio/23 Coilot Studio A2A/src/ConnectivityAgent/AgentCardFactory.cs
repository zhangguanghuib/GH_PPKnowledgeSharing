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
