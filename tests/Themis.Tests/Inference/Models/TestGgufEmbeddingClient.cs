using Themis.Inference.Gguf.Runtime;

namespace Themis.Tests;

/// <summary>Supplies one fixed embedding sequence for GGUF extension-point tests.</summary>
internal sealed class TestGgufEmbeddingClient : IGgufEmbeddingClient
{
    /// <summary>Gets the number of embedding requests received.</summary>
    public int RequestCount { get; private set; }

    /// <inheritdoc />
    public Task<IReadOnlyList<IReadOnlyList<float[]>>> GetEmbeddingsAsync(
        IReadOnlyList<IReadOnlyList<int>> tokenSequences,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        RequestCount++;
        return Task.FromResult<IReadOnlyList<IReadOnlyList<float[]>>>(
            new IReadOnlyList<float[]>[] { new float[][] { [0f] } });
    }
}
