using Rldc.Common.Requests;
using Rldc.Common.Responses;
using Rldc.Core.Interfaces;

namespace Rldc.Tests.Models;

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
