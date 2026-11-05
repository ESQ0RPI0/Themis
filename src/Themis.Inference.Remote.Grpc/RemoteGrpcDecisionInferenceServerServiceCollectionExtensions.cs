using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Themis.Core;
using Themis.Core.Extensions;
using Themis.Core.Interfaces;

namespace Themis.Inference.Remote.Grpc;

/// <summary>Registers the default gRPC decision inference service and its routing dependencies.</summary>
public static class RemoteGrpcDecisionInferenceServerServiceCollectionExtensions
{
    /// <summary>Registers the gRPC service with the configured decision router.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddThemisRemoteGrpcDecisionInferenceServer(
        this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddThemisDecisionRouter();
        services.TryAddTransient<ThemisDecisionInferenceGrpcService>();
        return services;
    }

    /// <summary>Registers the gRPC service with a router created from the service provider.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <param name="createRouter">Creates the decision router using registered services.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddThemisRemoteGrpcDecisionInferenceServer(
        this IServiceCollection services,
        Func<IServiceProvider, ThemisDecisionRouter> createRouter)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(createRouter);

        services.TryAddSingleton<ThemisDecisionRouter>(provider =>
            createRouter(provider)
            ?? throw new InvalidOperationException("The decision router factory returned null."));
        services.TryAddTransient<ThemisDecisionInferenceGrpcService>();
        return services;
    }

    /// <summary>Registers an unkeyed decision provider and the gRPC service that routes through it.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <param name="createProvider">Creates the decision provider using registered services.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddThemisRemoteGrpcDecisionInferenceServer(
        this IServiceCollection services,
        Func<IServiceProvider, IDecisionInferenceProvider> createProvider)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(createProvider);

        services.AddSingleton<IDecisionInferenceProvider>(provider =>
            createProvider(provider)
            ?? throw new InvalidOperationException("The decision provider factory returned null."));
        return services.AddThemisRemoteGrpcDecisionInferenceServer();
    }

    /// <summary>Registers a keyed decision provider and the gRPC service that routes through it.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <param name="providerKey">Key used by routed RPC calls to select this provider.</param>
    /// <param name="createProvider">Creates the decision provider using registered services.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddThemisRemoteGrpcDecisionInferenceServer(
        this IServiceCollection services,
        string providerKey,
        Func<IServiceProvider, IDecisionInferenceProvider> createProvider)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(providerKey);
        ArgumentNullException.ThrowIfNull(createProvider);

        services.AddThemisKeyedDecisionInferenceProvider(providerKey, createProvider);
        return services.AddThemisRemoteGrpcDecisionInferenceServer();
    }
}
