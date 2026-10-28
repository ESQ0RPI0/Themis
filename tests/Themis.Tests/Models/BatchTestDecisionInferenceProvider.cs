using Themis.Common.Requests;
using Themis.Common.Responses;
using Themis.Core.Interfaces;

namespace Themis.Tests.Models;

/// <summary>Exercises bounded decision batches and shared-provider initialization failures.</summary>
internal sealed class BatchTestDecisionInferenceProvider(
    Func<DecisionRequest, string, CancellationToken, Task<DecisionResponse>> infer,
    Exception? preparationError = null) :
    IDecisionInferenceProvider,
    IDecisionInferenceBatchInitializer
{
    private readonly Func<DecisionRequest, string, CancellationToken, Task<DecisionResponse>> _infer =
        infer ?? throw new ArgumentNullException(nameof(infer));

    /// <summary>Gets the number of batch-preparation calls observed by the provider.</summary>
    public int PreparationCount { get; private set; }

    /// <inheritdoc />
    public Task<DecisionResponse> InferAsync(
        DecisionRequest request,
        string model,
        CancellationToken cancellationToken = default) =>
        _infer(request, model, cancellationToken);

    /// <inheritdoc />
    public Task PrepareBatchAsync(
        IReadOnlyList<string> models,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(models);
        cancellationToken.ThrowIfCancellationRequested();
        PreparationCount++;
        if (preparationError is not null)
            throw preparationError;
        return Task.CompletedTask;
    }
}
