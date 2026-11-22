using Microsoft.ML.OnnxRuntime;
using Themis.Common.Requests;
using Themis.Common.Responses;
using Themis.Inference.Providers;

namespace Themis.Tests.Inference;

/// <summary>Tracks disposal for the failed-construction ownership regression test.</summary>
internal sealed class DisposalTrackingOnnxDecisionContractHandler(Action onDispose)
    : IOnnxDecisionContractHandler
{
    /// <inheritdoc />
    public IReadOnlyDictionary<string, long> FreeDimensionOverrides { get; } =
        new Dictionary<string, long>(StringComparer.Ordinal);

    /// <inheritdoc />
    public void Dispose() => onDispose();

    /// <inheritdoc />
    public Task<DecisionResponse> InferAsync(
        DecisionRequest request,
        InferenceSession session,
        IOnnxInferenceSessionRunner sessionRunner,
        CancellationToken cancellationToken) =>
        throw new NotSupportedException("This handler is used only to test constructor cleanup.");
}
