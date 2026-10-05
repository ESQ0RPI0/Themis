using Microsoft.Extensions.AI;

namespace Rldc.Maf;

/// <summary>Abstracts chat response generation for the Rldc MAF adapter.</summary>
public interface IRldcMafProvider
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
}
