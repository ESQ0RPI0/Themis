using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Rldc.Maf.Extensions;

/// <summary>Provides dependency-injection registration for the Rldc MAF integration.</summary>
public static class ServiceCollectionExtensions
{
    /// <summary>Registers Rldc and the MAF chat-client adapter.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <param name="configure">Optional MAF configuration callback.</param>
    /// <returns>The same service collection for chaining.</returns>
    public static IServiceCollection AddRldcMaf(
        this IServiceCollection services,
        Action<RldcMafOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddRldc();
        services.AddOptions<RldcMafOptions>();
        if (configure is not null)
            services.Configure(configure);
        services.AddSingleton<IRldcMafProvider, RldcInferenceMafProvider>();
        services.AddSingleton<RldcMafChatClient>();
        services.AddSingleton<Microsoft.Extensions.AI.IChatClient>(provider =>
            provider.GetRequiredService<RldcMafChatClient>());
        return services;
    }
}
