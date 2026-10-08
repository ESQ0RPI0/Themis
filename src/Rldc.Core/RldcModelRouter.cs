using Rldc.Core.Interfaces;

namespace Rldc.Core;

/// <summary>Resolves model identifiers to inference providers.</summary>
internal sealed class RldcModelRouter : IModelRouter
{
    private readonly IReadOnlyDictionary<string, IInferenceProvider> _providers;
    private readonly IInferenceProvider _fallback;

    /// <summary>Creates a router with named providers and a fallback.</summary>
    /// <param name="providers">Provider mappings keyed by model identifier.</param>
    /// <param name="fallback">Provider used when no mapping exists.</param>
    public RldcModelRouter(IEnumerable<KeyValuePair<string, IInferenceProvider>> providers, IInferenceProvider fallback)
    {
        ArgumentNullException.ThrowIfNull(providers);
        _providers = providers.ToDictionary(x => x.Key, x => x.Value, StringComparer.OrdinalIgnoreCase);
        _fallback = fallback ?? throw new ArgumentNullException(nameof(fallback));
    }

    /// <summary>Resolves a model identifier to a provider.</summary>
    /// <param name="model">Model identifier to resolve.</param>
    /// <returns>The mapped provider or the fallback provider.</returns>
    public IInferenceProvider Resolve(string model)
    {
        var modelKey = model ?? throw new ArgumentNullException(nameof(model));
        return _providers.TryGetValue(modelKey, out var provider)
            ? provider
            : _fallback;
    }
}
