namespace Rldc.Core;
public sealed class ModelRouter : IModelRouter
{
    private readonly IReadOnlyDictionary<string,IInferenceProvider> _providers; private readonly IInferenceProvider _fallback;
    public ModelRouter(IEnumerable<KeyValuePair<string,IInferenceProvider>> providers,IInferenceProvider fallback){ArgumentNullException.ThrowIfNull(providers);_providers=providers.ToDictionary(x=>x.Key,x=>x.Value,StringComparer.OrdinalIgnoreCase);_fallback=fallback??throw new ArgumentNullException(nameof(fallback));}
    public IInferenceProvider Resolve(string model)=>_providers.TryGetValue(model??throw new ArgumentNullException(nameof(model)),out var provider)?provider:_fallback;
}
