using Microsoft.Extensions.DependencyInjection;
using Themis.Core.Interfaces;

namespace Themis.Core.Extensions;

/// <summary>Provides registration helpers for keyed decision inference providers.</summary>
public static class DecisionInferenceProviderServiceCollectionExtensions
{
    /// <summary>Registers a keyed decision provider and rejects duplicate provider keys.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <param name="providerKey">Unique key used to select the provider.</param>
    /// <param name="implementationFactory">Factory that creates the keyed provider.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddThemisKeyedDecisionInferenceProvider(
        this IServiceCollection services,
        string providerKey,
        Func<IServiceProvider, IDecisionInferenceProvider> implementationFactory)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(providerKey);
        ArgumentNullException.ThrowIfNull(implementationFactory);

        if (services.Any(descriptor =>
                descriptor.ServiceType == typeof(IDecisionInferenceProvider) &&
                string.Equals(descriptor.ServiceKey as string, providerKey, StringComparison.Ordinal)))
        {
            throw new InvalidOperationException(
                $"A decision inference provider is already registered with key '{providerKey}'.");
        }

        services.AddKeyedSingleton<IDecisionInferenceProvider>(
            providerKey,
            (provider, _) => implementationFactory(provider));
        return services;
    }
}
