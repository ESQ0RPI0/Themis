using Rldc.Common;
using Rldc.Common.Requests;
using Rldc.Common.Responses;
using Rldc.Core.Interfaces;
namespace Rldc.Core;

/// <summary>Provides deterministic responses for local execution and tests.</summary>
public sealed class DeterministicFakeProvider : IInferenceProvider, IDecisionInferenceProvider
{
    /// <summary>Completes an inference request with deterministic text.</summary>
    /// <param name="request">Request to complete.</param>
    /// <param name="cancellationToken">Token used to cancel the operation.</param>
    /// <returns>A deterministic inference response.</returns>
    public Task<InferenceResponse> CompleteAsync(InferenceRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();
        ContractValidator.Validate(request.Options);
        var prompt = request.Messages.LastOrDefault()?.Content ?? string.Empty;
        var text = $"[{request.Model}] {prompt}".Trim();
        return Task.FromResult(new InferenceResponse(text, request.Model, 1, new(prompt.Length, text.Length)));
    }

    /// <summary>Delegates structured decisions to the deterministic provider.</summary>
    /// <param name="request">Decision request to evaluate.</param>
    /// <param name="model">Model identifier recorded in the response.</param>
    /// <param name="cancellationToken">Token used to cancel inference.</param>
    /// <returns>A deterministic decision response.</returns>
    public Task<DecisionResponse> InferAsync(DecisionRequest request, string model, CancellationToken cancellationToken = default)
    {
        return new DeterministicDecisionInferenceProvider().InferAsync(request, model, cancellationToken);
    }
}
