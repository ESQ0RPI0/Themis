using Grpc.Net.ClientFactory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Http;
using Microsoft.Extensions.Logging;
using Themis.Core.Extensions;
using Themis.Core.Interfaces;
using Themis.Inference.Remote.Grpc.V1;
using Themis.Inference.Remote.Rpc;

namespace Themis.Inference.Remote.Grpc;

/// <summary>Registers a configurable gRPC decision inference client.</summary>
public static class RemoteGrpcDecisionInferenceServiceCollectionExtensions
{
    private const string ClientName = "Themis.Remote.DecisionInference.Grpc";

    /// <summary>Registers the default gRPC protocol and Themis remote decision provider.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <param name="configureClient">Configures the generated gRPC client address and call options.</param>
    /// <returns>The HTTP client builder for channel and interceptor configuration.</returns>
    public static IHttpClientBuilder AddThemisRemoteGrpcDecisionInference(
        this IServiceCollection services,
        Action<GrpcClientFactoryOptions> configureClient)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configureClient);

        var grpcClientBuilder = services.AddGrpcClient<ThemisDecisionInference.ThemisDecisionInferenceClient>(
            configureClient);
        services.AddThemisRemoteRpcDecisionInference<GrpcDecisionRpcProtocol>();
        return grpcClientBuilder;
    }

    /// <summary>Registers the default gRPC protocol with DI-aware client configuration.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <param name="configureClient">Configures the generated gRPC client using the service provider.</param>
    /// <returns>The HTTP client builder for channel and interceptor configuration.</returns>
    public static IHttpClientBuilder AddThemisRemoteGrpcDecisionInference(
        this IServiceCollection services,
        Action<IServiceProvider, GrpcClientFactoryOptions> configureClient)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configureClient);

        var grpcClientBuilder = services.AddGrpcClient<ThemisDecisionInference.ThemisDecisionInferenceClient>(
            configureClient);
        services.AddThemisRemoteRpcDecisionInference<GrpcDecisionRpcProtocol>();
        return grpcClientBuilder;
    }

    /// <summary>Registers a gRPC decision client using options created from the service provider.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <param name="createClientOptions">Creates gRPC client options using registered services.</param>
    /// <returns>The HTTP client builder for channel and interceptor configuration.</returns>
    public static IHttpClientBuilder AddThemisRemoteGrpcDecisionInference(
        this IServiceCollection services,
        Func<IServiceProvider, GrpcClientFactoryOptions> createClientOptions)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(createClientOptions);

        return services.AddThemisRemoteGrpcDecisionInference((provider, options) =>
        {
            var configuredOptions = createClientOptions(provider)
                ?? throw new InvalidOperationException("The gRPC client options factory returned null.");
            CopyOptions(configuredOptions, options);
        });
    }

    /// <summary>Registers a separately configured keyed gRPC decision provider.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <param name="serviceKey">Unique key used to resolve this provider.</param>
    /// <param name="configureClient">Configures the generated gRPC client address and call options.</param>
    /// <returns>The HTTP client builder for channel and interceptor configuration.</returns>
    public static IHttpClientBuilder AddThemisRemoteGrpcDecisionInference(
        this IServiceCollection services,
        string serviceKey,
        Action<GrpcClientFactoryOptions> configureClient)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(serviceKey);
        ArgumentNullException.ThrowIfNull(configureClient);

        var clientName = $"{ClientName}:{serviceKey}";
        services.AddThemisKeyedDecisionInferenceProvider(serviceKey, provider =>
            new RemoteRpcDecisionInferenceProvider(
                provider.GetRequiredKeyedService<IRemoteDecisionRpcProtocol>(serviceKey),
                provider.GetService<ILogger<RemoteRpcDecisionInferenceProvider>>()));
        services.TryAddKeyedTransient<IRemoteDecisionRpcProtocol>(
            serviceKey,
            (provider, _) => new GrpcDecisionRpcProtocol(
                provider.GetRequiredService<GrpcClientFactory>()
                    .CreateClient<ThemisDecisionInference.ThemisDecisionInferenceClient>(clientName)));
        return services.AddGrpcClient<ThemisDecisionInference.ThemisDecisionInferenceClient>(
            clientName,
            configureClient);
    }

    /// <summary>Registers a keyed gRPC decision provider with DI-aware client configuration.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <param name="serviceKey">Unique key used to resolve this provider.</param>
    /// <param name="configureClient">Configures the generated gRPC client using the service provider.</param>
    /// <returns>The HTTP client builder for channel and interceptor configuration.</returns>
    public static IHttpClientBuilder AddThemisRemoteGrpcDecisionInference(
        this IServiceCollection services,
        string serviceKey,
        Action<IServiceProvider, GrpcClientFactoryOptions> configureClient)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(serviceKey);
        ArgumentNullException.ThrowIfNull(configureClient);

        var clientName = $"{ClientName}:{serviceKey}";
        services.AddThemisKeyedDecisionInferenceProvider(serviceKey, provider =>
            new RemoteRpcDecisionInferenceProvider(
                provider.GetRequiredKeyedService<IRemoteDecisionRpcProtocol>(serviceKey),
                provider.GetService<ILogger<RemoteRpcDecisionInferenceProvider>>()));
        services.TryAddKeyedTransient<IRemoteDecisionRpcProtocol>(
            serviceKey,
            (provider, _) => new GrpcDecisionRpcProtocol(
                provider.GetRequiredService<GrpcClientFactory>()
                    .CreateClient<ThemisDecisionInference.ThemisDecisionInferenceClient>(clientName)));
        return services.AddGrpcClient<ThemisDecisionInference.ThemisDecisionInferenceClient>(
            clientName,
            configureClient);
    }

    /// <summary>Registers a keyed gRPC decision client using options created from the service provider.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <param name="serviceKey">Unique key used to resolve this provider.</param>
    /// <param name="createClientOptions">Creates gRPC client options using registered services.</param>
    /// <returns>The HTTP client builder for channel and interceptor configuration.</returns>
    public static IHttpClientBuilder AddThemisRemoteGrpcDecisionInference(
        this IServiceCollection services,
        string serviceKey,
        Func<IServiceProvider, GrpcClientFactoryOptions> createClientOptions)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(serviceKey);
        ArgumentNullException.ThrowIfNull(createClientOptions);

        return services.AddThemisRemoteGrpcDecisionInference(
            serviceKey,
            (provider, options) =>
            {
                var configuredOptions = createClientOptions(provider)
                    ?? throw new InvalidOperationException("The gRPC client options factory returned null.");
                CopyOptions(configuredOptions, options);
            });
    }

    private static void CopyOptions(
        GrpcClientFactoryOptions source,
        GrpcClientFactoryOptions destination)
    {
        destination.Address = source.Address;
        foreach (var configureChannel in source.ChannelOptionsActions)
            destination.ChannelOptionsActions.Add(configureChannel);
        foreach (var configureCall in source.CallOptionsActions)
            destination.CallOptionsActions.Add(configureCall);
        foreach (var interceptor in source.InterceptorRegistrations)
            destination.InterceptorRegistrations.Add(interceptor);
        destination.Creator = source.Creator;
    }
}
