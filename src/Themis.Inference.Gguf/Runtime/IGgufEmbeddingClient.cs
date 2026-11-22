namespace Themis.Inference.Gguf.Runtime;

/// <summary>Retrieves token embeddings from a GGUF-compatible backbone runtime.</summary>
/// <remarks>The service container or caller owns this client; the provider does not dispose injected clients.</remarks>
public interface IGgufEmbeddingClient
{
    /// <summary>Embeds all token sequences in one runtime request.</summary>
    /// <param name="tokenSequences">Token IDs grouped by decision question.</param>
    /// <param name="cancellationToken">Token used to cancel the runtime request.</param>
    /// <returns>Embedding vectors grouped by question and token position.</returns>
    Task<IReadOnlyList<IReadOnlyList<float[]>>> GetEmbeddingsAsync(
        IReadOnlyList<IReadOnlyList<int>> tokenSequences,
        CancellationToken cancellationToken);
}
