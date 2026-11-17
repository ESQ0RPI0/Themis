using Microsoft.Extensions.DependencyInjection;
using Themis.Core.Interfaces;

namespace Themis.Core.Extensions;

/// <summary>Registers host-controlled lifecycles for decision providers.</summary>
public static class DecisionProviderLifecycleServiceCollectionExtensions
{
    /// <summary>Registers a lifecycle-controlled default provider created by a host factory.</summary>
    /// <remarks>
    /// Use this registration in place of other default provider registrations. The factory must return an
    /// instance owned by this lifecycle, not another container-owned singleton.
    /// </remarks>
    /// <param name="services">Service collection to update.</param>
    /// <param name="providerFactory">Factory that creates the provider instance owned by the lifecycle.</param>
    /// <param name="activationMode">Controls whether initialization is lazy or host-triggered.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddThemisDecisionProviderLifecycle(
        this IServiceCollection services,
        Func<IServiceProvider, CancellationToken, Task<IDecisionInferenceProvider>> providerFactory,
        DecisionProviderActivationMode activationMode = DecisionProviderActivationMode.FirstUse)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(providerFactory);
        ValidateActivationMode(activationMode);
        ThrowIfLifecycleAlreadyRegistered(services, serviceKey: null);
        ThrowIfProviderAlreadyRegistered(services, serviceKey: null);

        services.AddSingleton<DecisionProviderLifecycle>(provider =>
            new DecisionProviderLifecycle(
                cancellationToken => providerFactory(provider, cancellationToken),
                activationMode));
        services.AddSingleton<IDecisionProviderLifecycle>(
            provider => provider.GetRequiredService<DecisionProviderLifecycle>());
        services.AddSingleton<IDecisionInferenceProvider>(
            provider => provider.GetRequiredService<DecisionProviderLifecycle>());
        return services;
    }

    /// <summary>Registers a keyed lifecycle-controlled provider created by a host factory.</summary>
    /// <remarks>The factory must return an instance owned by this lifecycle, not another container-owned singleton.</remarks>
    /// <param name="services">Service collection to update.</param>
    /// <param name="serviceKey">Key used to select and control the provider lifecycle.</param>
    /// <param name="providerFactory">Factory that creates the provider instance owned by the lifecycle.</param>
    /// <param name="activationMode">Controls whether initialization is lazy or host-triggered.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddThemisKeyedDecisionProviderLifecycle(
        this IServiceCollection services,
        string serviceKey,
        Func<IServiceProvider, CancellationToken, Task<IDecisionInferenceProvider>> providerFactory,
        DecisionProviderActivationMode activationMode = DecisionProviderActivationMode.FirstUse)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(serviceKey);
        ArgumentNullException.ThrowIfNull(providerFactory);
        ValidateActivationMode(activationMode);
        ThrowIfLifecycleAlreadyRegistered(services, serviceKey);
        ThrowIfProviderAlreadyRegistered(services, serviceKey);

        services.AddThemisKeyedDecisionInferenceProvider(
            serviceKey,
            provider => provider.GetRequiredKeyedService<DecisionProviderLifecycle>(serviceKey));
        services.AddKeyedSingleton<DecisionProviderLifecycle>(
            serviceKey,
            (provider, _) => new DecisionProviderLifecycle(
                cancellationToken => providerFactory(provider, cancellationToken),
                activationMode));
        services.AddKeyedSingleton<IDecisionProviderLifecycle>(
            serviceKey,
            (provider, _) => provider.GetRequiredKeyedService<DecisionProviderLifecycle>(serviceKey));
        return services;
    }

    private static void ValidateActivationMode(DecisionProviderActivationMode activationMode)
    {
        if (!Enum.IsDefined(activationMode))
            throw new ArgumentOutOfRangeException(nameof(activationMode));
    }

    private static void ThrowIfLifecycleAlreadyRegistered(IServiceCollection services, object? serviceKey)
    {
        if (services.Any(descriptor =>
                descriptor.ServiceType == typeof(IDecisionProviderLifecycle) &&
                Equals(descriptor.ServiceKey, serviceKey)))
            throw new InvalidOperationException(
                serviceKey is null
                    ? "A default decision provider lifecycle is already registered."
                    : $"A decision provider lifecycle is already registered with key '{serviceKey}'.");
    }

    private static void ThrowIfProviderAlreadyRegistered(IServiceCollection services, object? serviceKey)
    {
        if (services.Any(descriptor =>
                descriptor.ServiceType == typeof(IDecisionInferenceProvider) &&
                Equals(descriptor.ServiceKey, serviceKey)))
            throw new InvalidOperationException(
                serviceKey is null
                    ? "A default decision inference provider is already registered; use the lifecycle registration instead."
                    : $"A decision inference provider is already registered with key '{serviceKey}'.");
    }
}
