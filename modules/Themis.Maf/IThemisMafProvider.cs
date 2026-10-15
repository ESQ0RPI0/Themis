using System.Runtime.CompilerServices;
using Microsoft.Extensions.AI;

namespace Themis.Maf;

/// <summary>Abstracts chat response generation for the Themis MAF adapter.</summary>
public interface IThemisMafProvider
{
    /// <summary>Generates a chat response.</summary>
    /// <param name="messages">Messages to complete.</param>
    /// <param name="options">Chat options.</param>
    /// <param name="cancellationToken">Token used to cancel the operation.</param>
    /// <returns>The generated chat response.</returns>
    Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options,
        CancellationToken cancellationToken = default);

    /// <summary>Streams response updates, defaulting to buffered updates for existing implementations.</summary>
    /// <param name="messages">Messages to complete.</param>
    /// <param name="options">Chat options.</param>
    /// <param name="cancellationToken">Token used to cancel the operation.</param>
    /// <returns>Response updates.</returns>
    async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var response = await GetResponseAsync(messages, options, cancellationToken).ConfigureAwait(false);
        foreach (var update in response.ToChatResponseUpdates())
            yield return update;
    }
}
