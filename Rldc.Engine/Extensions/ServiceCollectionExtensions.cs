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
        services.AddSingleton<RldcMappingRegistry>();
        services.AddSingleton<MappingAttributeInspector>();
        services.AddScoped<IRldcHandler, RldcHandler>();
        services.AddSingleton(typeof(IRldcMapper<>), typeof(RldcMapper<>));
        services.AddScoped(typeof(IRldcCommandQueue<>), typeof(RldcCommandQueue<>));
        services.AddScoped(typeof(IRldcCommandService<>), typeof(RldcCommandService<>));
        services.AddScoped(typeof(IRldcProcessor<>), typeof(RldcProcessor<>));
        return services;
    }
}
