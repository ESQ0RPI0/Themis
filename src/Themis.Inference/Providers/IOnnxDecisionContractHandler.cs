using Microsoft.ML.OnnxRuntime;
using Themis.Common.Requests;
using Themis.Common.Responses;

namespace Themis.Inference.Providers;

/// <summary>Builds inputs, executes, and maps outputs for one ONNX decision model contract.</summary>
/// <remarks>The provider owns each created handler and disposes it after active inferences finish.</remarks>
public interface IOnnxDecisionContractHandler : IDisposable
{
    /// <summary>Gets model-specific free-dimension overrides for session creation.</summary>
    IReadOnlyDictionary<string, long> FreeDimensionOverrides { get; }

    /// <summary>Runs a request using the initialized session and shared session runner.</summary>
    /// <param name="request">Decision request to evaluate.</param>
    /// <param name="session">Initialized ONNX session.</param>
    /// <param name="sessionRunner">Shared runner that preserves execution-provider policies.</param>
    /// <param name="cancellationToken">Token used to cancel inference.</param>
    /// <returns>The typed decision response produced by the model.</returns>
    Task<DecisionResponse> InferAsync(
        DecisionRequest request,
        InferenceSession session,
        IOnnxInferenceSessionRunner sessionRunner,
        CancellationToken cancellationToken);
}
