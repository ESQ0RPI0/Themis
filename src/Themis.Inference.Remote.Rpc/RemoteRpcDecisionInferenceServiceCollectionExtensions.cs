using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Themis.Core.Extensions;
using Themis.Core.Interfaces;

namespace Themis.Inference.Remote.Rpc;

/// <summary>Registers configurable RPC decision inference services.</summary>
public static class RemoteRpcDecisionInferenceServiceCollectionExtensions
{
    /// <summary>Registers an RPC decision provider using the supplied protocol.</summary>
    /// <typeparam name="TProtocol">Service-specific RPC invocation and response mapper.</typeparam>
    /// <param name="services">Service collection to update.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddThemisRemoteRpcDecisionInference<TProtocol>(
        this IServiceCollection services)
        where TProtocol : class, IRemoteDecisionRpcProtocol
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddTransient<IRemoteDecisionRpcProtocol, TProtocol>();
        services.TryAddTransient<RemoteRpcDecisionInferenceProvider>();
        services.TryAddTransient<IDecisionInferenceProvider>(
            provider => provider.GetRequiredService<RemoteRpcDecisionInferenceProvider>());
        return services;
    }

    /// <summary>Registers a separately configured keyed RPC decision provider.</summary>
    /// <typeparam name="TProtocol">Service-specific RPC invocation and response mapper.</typeparam>
    /// <param name="services">Service collection to update.</param>
    /// <param name="serviceKey">Unique key used to resolve this provider.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddThemisRemoteRpcDecisionInference<TProtocol>(
        this IServiceCollection services,
        string serviceKey)
        where TProtocol : class, IRemoteDecisionRpcProtocol
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(serviceKey);

        services.AddThemisKeyedDecisionInferenceProvider(serviceKey, provider =>
            new RemoteRpcDecisionInferenceProvider(
                provider.GetRequiredKeyedService<IRemoteDecisionRpcProtocol>(serviceKey),
                provider.GetService<ILogger<RemoteRpcDecisionInferenceProvider>>()));
        services.AddKeyedTransient<IRemoteDecisionRpcProtocol, TProtocol>(serviceKey);
        return services;
    }
}
