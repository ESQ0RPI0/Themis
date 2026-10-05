using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Rldc;

namespace Rldc.Maf.Extensions;

/// <summary>Provides dependency-injection registration for the Rldc MAF integration.</summary>
public static class ServiceCollectionExtensions
{
    /// <summary>Registers Rldc and the MAF chat-client adapter.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <param name="configure">Optional MAF options configuration callback.</param>
    /// <param name="configureRldc">Optional Rldc options configuration callback.</param>
    /// <param name="configureServices">Optional callback for registering or replacing Rldc or MAF services.</param>
    /// <returns>The same service collection for chaining.</returns>
    public static IServiceCollection AddRldcMaf(
        this IServiceCollection services,
        Action<RldcMafOptions>? configure = null,
        Action<RldcOptions>? configureRldc = null,
        Action<IServiceCollection>? configureServices = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddRldc(configureRldc, configureServices);
        services.AddOptions<RldcMafOptions>();
        if (configure is not null)
            services.Configure(configure);
        services.TryAddSingleton<IRldcMafProvider, RldcInferenceMafProvider>();
        services.TryAddSingleton<RldcMafChatClient>();
        services.TryAddSingleton<RldcMafAgentFactory>();
        services.TryAddSingleton<Microsoft.Extensions.AI.IChatClient>(provider =>
            provider.GetRequiredService<RldcMafChatClient>());
        return services;
    }
}
