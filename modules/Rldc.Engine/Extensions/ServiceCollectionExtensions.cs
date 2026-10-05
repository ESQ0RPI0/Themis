using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Rldc.Common;
using Rldc.Common.Attributes;
using Rldc.Common.Interfaces;
using Rldc.Engine.Interfaces;
using Rldc.Engine.Mapping;

namespace Rldc.Engine.Extensions;

/// <summary>Registers RLDC Engine orchestration, mappings, and command services.</summary>
public static class ServiceCollectionExtensions
{
    /// <summary>Registers Engine services over the decision router already registered by RLDC.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <returns>The same service collection for chaining.</returns>
    public static IServiceCollection AddRldcEngine(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddSingleton<IJsonWrapper, JsonWrapper>();
        services.TryAddSingleton<RldcMappingRegistry>();
        services.TryAddSingleton<MappingAttributeInspector>();
        services.TryAddScoped<IRldcHandler, RldcHandler>();
        services.TryAddSingleton(typeof(IRldcMapper<>), typeof(RldcMapper<>));
        services.TryAddScoped(typeof(IRldcCommandQueue<>), typeof(RldcCommandQueue<>));
        services.TryAddScoped(typeof(IRldcCommandService<>), typeof(RldcCommandService<>));
        services.TryAddScoped(typeof(IRldcProcessor<>), typeof(RldcProcessor<>));
        return services;
    }
}
