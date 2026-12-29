using Azure.Core;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using OpenAI.Responses;
using System.ClientModel.Primitives;

namespace ConnectivityAgent;

#pragma warning disable OPENAI001, MAAI001 // Official Responses client and stateless helper remain experimental.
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
#pragma warning restore OPENAI001, MAAI001
}
