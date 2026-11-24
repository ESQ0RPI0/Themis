using Microsoft.Extensions.DependencyInjection;
using Themis.Inference.Remote.Http;

namespace Themis.Inference.Remote.SystemOne;

/// <summary>Registers configurable System One decision inference over the shared HTTP transport.</summary>
public static class SystemOneDecisionInferenceServiceCollectionExtensions
{
    /// <summary>Registers an unkeyed System One decision provider.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <param name="configureProtocol">Optional request and response customization.</param>
    /// <returns>The named HTTP client builder for endpoint and authentication configuration.</returns>
    public static IHttpClientBuilder AddThemisSystemOneDecisionInference(
        this IServiceCollection services,
        Action<SystemOneDecisionHttpProtocolOptions>? configureProtocol = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        var options = new SystemOneDecisionHttpProtocolOptions();
        if (configureProtocol is not null)
            configureProtocol(options);
        return services.AddThemisRemoteHttpDecisionInference(
            _ => new SystemOneDecisionHttpProtocol(options));
    }

    /// <summary>Registers a keyed System One decision provider.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <param name="serviceKey">Unique key used to select this provider.</param>
    /// <param name="configureProtocol">Optional request and response customization.</param>
    /// <returns>The keyed HTTP client builder for endpoint and authentication configuration.</returns>
    public static IHttpClientBuilder AddThemisSystemOneDecisionInference(
        this IServiceCollection services,
        string serviceKey,
        Action<SystemOneDecisionHttpProtocolOptions>? configureProtocol = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(serviceKey);
        var options = new SystemOneDecisionHttpProtocolOptions();
        if (configureProtocol is not null)
            configureProtocol(options);
        return services.AddThemisRemoteHttpDecisionInference(
            serviceKey,
            _ => new SystemOneDecisionHttpProtocol(options));
    }
}
