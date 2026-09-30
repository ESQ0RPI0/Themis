using Microsoft.Extensions.AI;
using System.Runtime.CompilerServices;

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
    public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> chatMessages,
        ChatOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var response = await GetResponseAsync(chatMessages, options, cancellationToken).ConfigureAwait(false);
        foreach (var update in response.ToChatResponseUpdates())
            yield return update;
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
