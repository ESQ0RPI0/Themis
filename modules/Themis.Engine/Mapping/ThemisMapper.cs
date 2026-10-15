using Themis.Common;
using Themis.Common.Attributes;
using Themis.Engine.Interfaces;

namespace Themis.Engine.Mapping;

/// <summary>Executes registered mappings for a specific input type.</summary>
/// <typeparam name="TInput">Input model type.</typeparam>
/// <param name="registry">Store containing input-type mapping profiles.</param>
/// <param name="inspector">Inspector used to apply mapping attributes.</param>
internal sealed class ThemisMapper<TInput>(
    ThemisMappingRegistry registry,
    MappingAttributeInspector inspector) : IThemisMapper<TInput>
{
    private readonly ThemisMappingRegistry _registry = registry ?? throw new ArgumentNullException(nameof(registry));
    private readonly MappingAttributeInspector _inspector = inspector ?? throw new ArgumentNullException(nameof(inspector));

    /// <inheritdoc />
    public ThemisMapperBuilder<TInput> CreateMap(string key) =>
        new(_registry, key, _inspector);

    /// <inheritdoc />
    public IEnumerable<ThemisMappedDecision<TInput>> MapOne(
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
            yield return mapping.Map(input, new ThemisMappingContext(priorResults, attributes), serviceProvider);
        }
    }
}
