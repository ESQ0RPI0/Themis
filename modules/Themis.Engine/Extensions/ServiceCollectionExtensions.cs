using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Themis.Common;
using Themis.Common.Attributes;
using Themis.Common.Interfaces;
using Themis.Engine.Interfaces;
using Themis.Engine.Mapping;
using Themis.Engine.Storage;

namespace Themis.Engine.Extensions;

/// <summary>Registers Themis Engine orchestration, mappings, and command services.</summary>
public static class ServiceCollectionExtensions
{
    /// <summary>Registers Engine services over the decision router already registered by Themis.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <returns>The same service collection for chaining.</returns>
    public static IServiceCollection AddThemisEngine(this IServiceCollection services) =>
        AddThemisEngine(services, configure: null);

    /// <summary>Registers Engine services and configures optional Engine behavior.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <param name="configure">Optional Engine settings callback.</param>
    /// <returns>The same service collection for chaining.</returns>
    public static IServiceCollection AddThemisEngine(
        this IServiceCollection services,
        Action<ThemisEngineOptions>? configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        var options = new ThemisEngineOptions();
        configure?.Invoke(options);
        services.TryAddSingleton(options);
        services.TryAddSingleton<IJsonWrapper, JsonWrapper>();
        services.TryAddSingleton<ThemisMappingRegistry>();
        services.TryAddSingleton<MappingAttributeInspector>();
        services.TryAddScoped<IThemisHandler, ThemisHandler>();
        services.TryAddSingleton(typeof(IThemisMapper<>), typeof(ThemisMapper<>));
        services.TryAddScoped(typeof(IThemisCommandQueue<>), typeof(ThemisCommandQueue<>));
        services.TryAddScoped(typeof(IThemisCommandService<>), typeof(ThemisCommandService<>));
        services.TryAddScoped(typeof(IThemisProcessor<>), typeof(ThemisProcessor<>));
        return services;
    }

    /// <summary>Registers a JSON-file store for persisted decision definitions.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <param name="filePath">Path to the JSON definition file.</param>
    /// <returns>The same service collection for chaining.</returns>
    public static IServiceCollection AddThemisEngineJsonDecisionStorage(
        this IServiceCollection services,
        string filePath)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        services.TryAddSingleton<IThemisDecisionDefinitionStore>(provider =>
            new JsonFileThemisDecisionDefinitionStore(
                filePath,
                provider.GetRequiredService<IJsonWrapper>()));
        return services;
    }
}
