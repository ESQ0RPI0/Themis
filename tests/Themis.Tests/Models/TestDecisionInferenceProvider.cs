using Themis.Common.Requests;
using Themis.Common.Responses;
using Themis.Core.Interfaces;

namespace Themis.Tests.Models;

/// <summary>Provides decision inference through the deterministic test implementation.</summary>
internal sealed class TestDecisionInferenceProvider : IDecisionInferenceProvider
{
    private readonly TestDeterministicProvider _provider = new();

    public Task<DecisionResponse> InferAsync(
        DecisionRequest request,
        string model,
        CancellationToken cancellationToken = default) =>
        _provider.InferAsync(request, model, cancellationToken);
}
