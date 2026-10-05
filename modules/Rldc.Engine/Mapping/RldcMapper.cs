using Rldc.Common;
using Rldc.Common.Attributes;
using Rldc.Engine.Interfaces;

namespace Rldc.Engine.Mapping;

/// <summary>Executes registered mappings for a specific input type.</summary>
/// <typeparam name="TInput">Input model type.</typeparam>
/// <param name="registry">Store containing input-type mapping profiles.</param>
/// <param name="inspector">Inspector used to apply mapping attributes.</param>
internal sealed class RldcMapper<TInput>(
    RldcMappingRegistry registry,
    MappingAttributeInspector inspector) : IRldcMapper<TInput>
{
    private readonly RldcMappingRegistry _registry = registry ?? throw new ArgumentNullException(nameof(registry));
    private readonly MappingAttributeInspector _inspector = inspector ?? throw new ArgumentNullException(nameof(inspector));

    /// <inheritdoc />
    public RldcMapperBuilder<TInput> CreateMap(string key) =>
        new(_registry, key, _inspector);

    /// <inheritdoc />
    public IEnumerable<RldcMappedDecision<TInput>> MapOne(
        TInput input,
        IServiceProvider serviceProvider,
        string? key = null,
        IReadOnlyList<DecisionAnswer>? currentResults = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(serviceProvider);
        var profile = _registry.Get<TInput>(key);

        var priorResults = currentResults ?? Array.Empty<DecisionAnswer>();
        var inputType = input.GetType();
        foreach (var mapping in profile.Mappings)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var attributes = _inspector.GetAttributes(inputType, mapping.Member);
            yield return mapping.Map(input, new RldcMappingContext(priorResults, attributes), serviceProvider);
        }
    }
}
