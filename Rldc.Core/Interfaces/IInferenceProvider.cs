using Rldc.Common.Requests;
using Rldc.Common.Responses;

namespace Rldc.Core.Interfaces;

/// <summary>Provides conversational inference for routed requests.</summary>
public interface IInferenceProvider
{
    /// <summary>Completes a conversational inference request.</summary>
    /// <param name="request">Inference request to complete.</param>
    /// <param name="cancellationToken">Token used to cancel inference.</param>
    /// <returns>The generated inference response.</returns>
    Task<InferenceResponse> CompleteAsync(InferenceRequest request, CancellationToken cancellationToken = default);
}
