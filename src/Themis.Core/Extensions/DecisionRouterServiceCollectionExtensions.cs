using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Themis.Core.Interfaces;

namespace Themis.Core.Extensions;

/// <summary>Provides dependency-injection registration for typed decision routing.</summary>
public static class DecisionRouterServiceCollectionExtensions
{
    /// <summary>Registers the shared decision router for the configured inference provider.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <param name="options">Optional routing and cache settings.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddThemisDecisionRouter(
        this IServiceCollection services,
        DecisionRouterOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        var routerOptions = options ?? new DecisionRouterOptions();
        return services.AddThemisDecisionRouter(_ => routerOptions);
    }

    /// <summary>Registers the shared decision router with options created from the service provider.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <param name="configureOptions">Factory for routing and cache settings.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddThemisDecisionRouter(
        this IServiceCollection services,
        Func<IServiceProvider, DecisionRouterOptions> configureOptions)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configureOptions);

        services.TryAddSingleton<ThemisDecisionRouter>(provider =>
        {
            var options = configureOptions(provider)
                ?? throw new InvalidOperationException("The decision router options factory returned null.");
            return new ThemisDecisionRouter(
                provider.GetService<IDecisionInferenceProvider>(),
                provider,
                options,
                provider.GetService<ILogger<ThemisDecisionRouter>>());
        });
        return services;
    }
}
