using Microsoft.Extensions.AI;

namespace Rldc.Maf;

/// <summary>Adapts Rldc conversational inference to the standard chat-client contract.</summary>
internal sealed class RldcMafChatClient(IRldcMafProvider provider) : IChatClient
{
    private readonly IRldcMafProvider _provider = provider ?? throw new ArgumentNullException(nameof(provider));

    /// <inheritdoc />
    public Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> chatMessages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(chatMessages);
        return _provider.GetResponseAsync(chatMessages, options, cancellationToken);
    }

    /// <inheritdoc />
    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> chatMessages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(chatMessages);
        return _provider.GetStreamingResponseAsync(chatMessages, options, cancellationToken);
    }

    /// <inheritdoc />
    public object? GetService(Type serviceType, object? serviceKey = null)
    {
        ArgumentNullException.ThrowIfNull(serviceType);
        return serviceType == typeof(IRldcMafProvider) ? _provider : null;
    }

    /// <inheritdoc />
    public void Dispose()
    {
    }
}
