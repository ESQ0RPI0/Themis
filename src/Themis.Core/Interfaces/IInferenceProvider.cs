using Themis.Common.Requests;
using Themis.Common.Responses;

namespace Themis.Core.Interfaces;

/// <summary>Provides conversational inference for routed requests.</summary>
public interface IInferenceProvider
{
    /// <summary>Gets the optional features supported by this provider.</summary>
    InferenceProviderCapabilities Capabilities => InferenceProviderCapabilities.None;

    /// <summary>Completes a conversational inference request.</summary>
    /// <param name="request">Inference request to complete.</param>
    /// <param name="cancellationToken">Token used to cancel inference.</param>
    /// <returns>The generated inference response.</returns>
    Task<InferenceResponse> CompleteAsync(InferenceRequest request, CancellationToken cancellationToken = default);

    /// <summary>Streams partial updates for a conversational inference request.</summary>
    /// <param name="request">Inference request to complete.</param>
    /// <param name="cancellationToken">Token used to cancel inference.</param>
    /// <returns>Partial and final response updates.</returns>
    /// <exception cref="NotSupportedException">The provider does not implement streaming.</exception>
    IAsyncEnumerable<InferenceResponseUpdate> StreamAsync(
        InferenceRequest request,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException(
            $"Inference provider '{GetType().Name}' does not support streaming.");
}
