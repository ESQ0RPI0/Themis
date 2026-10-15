using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Themis;

namespace Themis.Maf.Extensions;

/// <summary>Provides dependency-injection registration for the Themis MAF integration.</summary>
public static class ServiceCollectionExtensions
{
    /// <summary>Registers Themis and the MAF chat-client adapter.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <param name="configure">Optional MAF options configuration callback.</param>
    /// <param name="configureThemis">Optional Themis options configuration callback.</param>
    /// <param name="configureServices">Optional callback for registering or replacing Themis or MAF services.</param>
    /// <returns>The same service collection for chaining.</returns>
    public static IServiceCollection AddThemisMaf(
        this IServiceCollection services,
        Action<ThemisMafOptions>? configure = null,
        Action<ThemisOptions>? configureThemis = null,
        Action<IServiceCollection>? configureServices = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddThemis(configureThemis, configureServices);
        services.AddOptions<ThemisMafOptions>();
        if (configure is not null)
            services.Configure(configure);
        services.TryAddSingleton<IThemisMafProvider, ThemisInferenceMafProvider>();
        services.TryAddSingleton<ThemisMafChatClient>();
        services.TryAddSingleton<ThemisMafAgentFactory>();
        services.TryAddSingleton<Microsoft.Extensions.AI.IChatClient>(provider =>
            provider.GetRequiredService<ThemisMafChatClient>());
        return services;
    }
}
