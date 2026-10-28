using Themis.Common.Requests;
using Themis.Common.Responses;

namespace Themis.Core.Interfaces;

/// <summary>Provides structured decision inference for routed requests.</summary>
public interface IDecisionInferenceProvider
{
    /// <summary>Generates structured decision answers for a request.</summary>
    /// <param name="request">Decision request containing state, typed questions, and optional extras.</param>
    /// <param name="model">Model identifier used for inference.</param>
    /// <param name="cancellationToken">Token used to cancel inference.</param>
    /// <returns>The generated decision response.</returns>
    Task<DecisionResponse> InferAsync(DecisionRequest request, string model, CancellationToken cancellationToken = default);

    /// <summary>Provides the prediction alias for decision inference.</summary>
    /// <param name="request">Decision request containing state, typed questions, and optional extras.</param>
    /// <param name="model">Model identifier used for inference.</param>
    /// <param name="cancellationToken">Token used to cancel inference.</param>
    /// <returns>The generated decision response.</returns>
    Task<DecisionResponse> PredictAsync(DecisionRequest request, string model, CancellationToken cancellationToken = default) =>
        InferAsync(request, model, cancellationToken);
}
