using Microsoft.Extensions.DependencyInjection;
using System.Net.Http.Headers;
using Themis.Common.Exceptions;
using Themis.Inference.Remote.Http;

namespace Themis.Inference.Remote.Jev;

/// <summary>Registers Jev System One decision inference services.</summary>
public static class JevDecisionInferenceServiceCollectionExtensions
{
    /// <summary>The default environment variable used to resolve the Jev API key.</summary>
    public const string DefaultApiKeyEnvironmentVariableName = "TYPESAFE_API_KEY";

    private static readonly Uri DefaultBaseAddress = new("https://api.typesafe.ai/");

    /// <summary>Registers Jev System One and configures its HTTP client through the host callback.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <param name="configureHttpClient">Host callback used to configure the Jev HTTP client.</param>
    /// <param name="apiKeyEnvironmentVariableName">
    /// Environment variable containing the API key, or <see langword="null"/> when the callback supplies
    /// authorization itself.
    /// </param>
    /// <returns>The HTTP client builder for additional host configuration and message handlers.</returns>
    public static IHttpClientBuilder AddThemisJevDecisionInference(
        this IServiceCollection services,
        Action<IServiceProvider, HttpClient> configureHttpClient,
        string? apiKeyEnvironmentVariableName = DefaultApiKeyEnvironmentVariableName)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configureHttpClient);

        var apiKey = ReadApiKeyFromEnvironment(apiKeyEnvironmentVariableName);
        return services.AddThemisRemoteHttpDecisionInference<JevDecisionHttpProtocol>()
            .ConfigureHttpClient((serviceProvider, client) =>
            {
                if (apiKey is not null)
                {
                    client.DefaultRequestHeaders.Authorization =
                        new AuthenticationHeaderValue("Bearer", apiKey);
                }

                configureHttpClient(serviceProvider, client);
            });
    }

    /// <summary>Registers a separately configured keyed Jev decision provider.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <param name="serviceKey">Unique key used to resolve this provider.</param>
    /// <param name="configureHttpClient">Host callback used to configure this provider's HTTP client.</param>
    /// <param name="apiKeyEnvironmentVariableName">
    /// Environment variable containing the API key, or <see langword="null"/> when the callback supplies
    /// authorization itself.
    /// </param>
    /// <returns>The keyed HTTP client builder for additional host configuration.</returns>
    public static IHttpClientBuilder AddThemisJevDecisionInference(
        this IServiceCollection services,
        string serviceKey,
        Action<IServiceProvider, HttpClient> configureHttpClient,
        string? apiKeyEnvironmentVariableName = DefaultApiKeyEnvironmentVariableName)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(serviceKey);
        ArgumentNullException.ThrowIfNull(configureHttpClient);

        var apiKey = ReadApiKeyFromEnvironment(apiKeyEnvironmentVariableName);
        return services.AddThemisRemoteHttpDecisionInference<JevDecisionHttpProtocol>(serviceKey)
            .ConfigureHttpClient((serviceProvider, client) =>
            {
                if (apiKey is not null)
                    client.DefaultRequestHeaders.Authorization =
                        new AuthenticationHeaderValue("Bearer", apiKey);

                configureHttpClient(serviceProvider, client);
            });
    }

    /// <summary>Registers Jev System One with its default endpoint and environment-based API key.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <param name="apiKeyEnvironmentVariableName">
    /// Environment variable containing the API key, or <see langword="null"/> when the host configures
    /// authorization itself.
    /// </param>
    /// <returns>The HTTP client builder for host configuration and message handlers.</returns>
    public static IHttpClientBuilder AddThemisJevDefaultDecisionInference(
        this IServiceCollection services,
        string? apiKeyEnvironmentVariableName = DefaultApiKeyEnvironmentVariableName)
    {
        ArgumentNullException.ThrowIfNull(services);

        return services.AddThemisJevDecisionInference((_, client) =>
        {
            client.BaseAddress ??= DefaultBaseAddress;
        }, apiKeyEnvironmentVariableName);
    }

    /// <summary>Registers Jev System One under a provider key using its default endpoint and API key.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <param name="serviceKey">Unique key used to resolve this provider.</param>
    /// <param name="apiKeyEnvironmentVariableName">
    /// Environment variable containing the API key, or <see langword="null"/> when the host configures
    /// authorization itself.
    /// </param>
    /// <returns>The keyed HTTP client builder for host configuration and message handlers.</returns>
    public static IHttpClientBuilder AddThemisJevDefaultDecisionInferenceKeyed(
        this IServiceCollection services,
        string serviceKey,
        string? apiKeyEnvironmentVariableName = DefaultApiKeyEnvironmentVariableName)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(serviceKey);

        return services.AddThemisJevDecisionInference(
            serviceKey,
            (_, client) => client.BaseAddress ??= DefaultBaseAddress,
            apiKeyEnvironmentVariableName);
    }

    private static string? ReadApiKeyFromEnvironment(string? environmentVariableName)
    {
        if (environmentVariableName is null)
            return null;

        ArgumentException.ThrowIfNullOrWhiteSpace(environmentVariableName);
        var apiKey = Environment.GetEnvironmentVariable(environmentVariableName)?.Trim();
        if (string.IsNullOrEmpty(apiKey))
        {
            throw new ThemisConfigurationException(
                $"Jev API key was not found in environment variable '{environmentVariableName}'.");
        }

        if (apiKey.Any(character => character is < '!' or > '~'))
        {
            throw new ThemisConfigurationException(
                $"Jev API key in environment variable '{environmentVariableName}' must contain printable ASCII characters without whitespace.");
        }

        return apiKey;
    }
}
