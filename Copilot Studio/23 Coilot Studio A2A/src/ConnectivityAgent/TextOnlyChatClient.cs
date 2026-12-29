using Microsoft.Extensions.AI;
using System.Runtime.CompilerServices;

namespace ConnectivityAgent;

// Model boundary validation supplements the A2A server's official media-type validation.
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
            // Do not expose upstream payloads, credential diagnostics, or exception messages to callers.
            throw new InvalidOperationException("Model execution failed. Check identity, deployment and service availability.");
        }
    }

    public override async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        // The official A2A handler consumes agent updates even for non-streaming SendMessage.
        // Buffer the bounded Responses result; external A2A streaming remains disabled by ServerOptions.
        var response = await GetResponseAsync(messages, options, cancellationToken);
        foreach (var update in response.ToChatResponseUpdates()) yield return update;
    }
}
