using Themis.Common.Requests;
using Themis.Common.Responses;
using Themis.Core;

namespace Themis.Maf;

/// <summary>Runs typed decision inference using one configured model route.</summary>
/// <param name="router">Router used to execute decision inference.</param>
/// <param name="model">Model identifier pinned to this agent.</param>
public sealed class ThemisMafDecisionAgent(
    ThemisDecisionRouter router,
    string model) : IThemisDecisionAgent
{
    private readonly ThemisDecisionRouter _router = router ?? throw new ArgumentNullException(nameof(router));

    /// <summary>Gets the model identifier pinned to this agent.</summary>
    public string Model { get; } = string.IsNullOrWhiteSpace(model)
        ? throw new ArgumentException("A model is required.", nameof(model))
        : model;

    /// <inheritdoc />
    public Task<DecisionResponse> RunAsync(
        DecisionRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return _router.PredictAsync(request with { Model = Model }, cancellationToken);
    }
}
