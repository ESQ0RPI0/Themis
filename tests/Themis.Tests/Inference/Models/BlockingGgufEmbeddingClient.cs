using Themis.Inference.Gguf.Runtime;

namespace Themis.Tests;

/// <summary>Pauses an embedding request so provider disposal can be tested during inference.</summary>
internal sealed class BlockingGgufEmbeddingClient : IGgufEmbeddingClient
{
    private readonly TaskCompletionSource _requestStarted =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _releaseRequest =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Gets a task that completes when inference reaches the embedding client.</summary>
    public Task RequestStarted => _requestStarted.Task;

    /// <summary>Releases the pending embedding request.</summary>
    public void ReleaseRequest() => _releaseRequest.TrySetResult();

    /// <inheritdoc />
    public async Task<IReadOnlyList<IReadOnlyList<float[]>>> GetEmbeddingsAsync(
        IReadOnlyList<IReadOnlyList<int>> tokenSequences,
        CancellationToken cancellationToken)
    {
        _requestStarted.TrySetResult();
        await _releaseRequest.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
        return [new float[][] { [0f] }];
    }
}
