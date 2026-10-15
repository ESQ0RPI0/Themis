using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Themis.Common;
using Themis.Common.Attributes;
using Themis.Common.Interfaces;
using Themis.Engine.Interfaces;
using Themis.Engine.Mapping;

namespace Themis.Engine.Extensions;

/// <summary>Registers Themis Engine orchestration, mappings, and command services.</summary>
public static class ServiceCollectionExtensions
{
    /// <summary>Registers Engine services over the decision router already registered by Themis.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <returns>The same service collection for chaining.</returns>
    public static IServiceCollection AddThemisEngine(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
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
}
