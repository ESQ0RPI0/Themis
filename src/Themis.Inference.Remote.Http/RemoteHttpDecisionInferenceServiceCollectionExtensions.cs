using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Http;
using Microsoft.Extensions.Logging;
using Themis.Core.Extensions;
using Themis.Core.Interfaces;

namespace Themis.Inference.Remote.Http;

/// <summary>Registers configurable HTTP decision inference services.</summary>
public static class RemoteHttpDecisionInferenceServiceCollectionExtensions
{
    /// <summary>Registers an HTTP decision provider using the supplied protocol mapper.</summary>
    /// <typeparam name="TProtocol">Protocol implementation used to map requests and responses.</typeparam>
    /// <param name="services">Service collection to update.</param>
    /// <returns>The named HTTP client builder for host configuration and message handlers.</returns>
    public static IHttpClientBuilder AddThemisRemoteHttpDecisionInference<TProtocol>(
        this IServiceCollection services)
        where TProtocol : class, IRemoteDecisionHttpProtocol
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddTransient<IRemoteDecisionHttpProtocol, TProtocol>();
        services.TryAddTransient<IDecisionInferenceProvider>(
            provider => provider.GetRequiredService<RemoteHttpDecisionInferenceProvider>());
        return services.AddHttpClient<RemoteHttpDecisionInferenceProvider>(
            RemoteHttpDecisionInferenceProvider.HttpClientName);
    }

    /// <summary>Registers a separately configured keyed HTTP decision provider.</summary>
    /// <typeparam name="TProtocol">Protocol implementation used to map requests and responses.</typeparam>
    /// <param name="services">Service collection to update.</param>
    /// <param name="serviceKey">Unique key used to resolve this provider.</param>
    /// <returns>The named HTTP client builder for host configuration and message handlers.</returns>
    public static IHttpClientBuilder AddThemisRemoteHttpDecisionInference<TProtocol>(
        this IServiceCollection services,
        string serviceKey)
        where TProtocol : class, IRemoteDecisionHttpProtocol
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(serviceKey);

        var httpClientName = $"{RemoteHttpDecisionInferenceProvider.HttpClientName}:{serviceKey}";
        services.AddThemisKeyedDecisionInferenceProvider(serviceKey, provider =>
            new RemoteHttpDecisionInferenceProvider(
                provider.GetRequiredService<IHttpClientFactory>().CreateClient(httpClientName),
                provider.GetRequiredKeyedService<IRemoteDecisionHttpProtocol>(serviceKey),
                provider.GetService<ILogger<RemoteHttpDecisionInferenceProvider>>()));
        services.AddKeyedTransient<IRemoteDecisionHttpProtocol, TProtocol>(serviceKey);
        return services.AddHttpClient(httpClientName);
    }
}
