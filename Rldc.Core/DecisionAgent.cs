using Rldc.Common;
namespace Rldc.Core;
public sealed class DecisionAgent
{
    private readonly IDecisionInferenceProvider _provider;
    public DecisionAgent(string model, IDecisionInferenceProvider provider)
    {
        Model = string.IsNullOrWhiteSpace(model) ? throw new ArgumentException("A model is required.", nameof(model)) : model;
        _provider = provider ?? throw new ArgumentNullException(nameof(provider));
    }
    public string Model { get; }
    public Task<DecisionResponse> PredictAsync(DecisionRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return _provider.InferAsync(request, Model, cancellationToken);
    }
}
