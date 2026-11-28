using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Themis.Core.Extensions;
using Themis.Core.Interfaces;
using Themis.Inference.Models;
using Themis.Inference.Providers;
using Themis.Common.Exceptions;

namespace Themis.Inference.Ollama.Extensions;

/// <summary>Registers Ollama System One decision inference services.</summary>
public static class OllamaServiceCollectionExtensions
{
    /// <summary>Registers Ollama System One as the typed decision inference provider.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <param name="configure">Optional Ollama endpoint configuration.</param>
    /// <returns>The same service collection for chaining.</returns>
    public static IServiceCollection AddThemisOllamaSystemOneDecisionInference(
        this IServiceCollection services,
        Action<OllamaOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddOptions<OllamaOptions>();
        if (configure is not null)
            services.Configure(configure);

        services.AddHttpClient(
                nameof(OllamaSystemOneDecisionInferenceProvider),
                ConfigureOllamaClient)
            .ConfigurePrimaryHttpMessageHandler(
                static () => new HttpClientHandler { AllowAutoRedirect = false });
        services.TryAddSingleton<IDecisionInferenceProvider>(provider =>
            new OllamaSystemOneDecisionInferenceProvider(
                provider.GetRequiredService<IHttpClientFactory>(),
                provider.GetService<ILogger<OllamaSystemOneDecisionInferenceProvider>>()));
        return services;
    }

    /// <summary>Registers a separately configured keyed Ollama System One decision provider.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <param name="serviceKey">Unique key used to resolve this provider.</param>
    /// <param name="configure">Optional Ollama endpoint configuration.</param>
    /// <returns>The same service collection for chaining.</returns>
    public static IServiceCollection AddThemisOllamaSystemOneDecisionInference(
        this IServiceCollection services,
        string serviceKey,
        Action<OllamaOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(serviceKey);

        var optionsName = GetOptionsName(serviceKey);
        var httpClientName = GetHttpClientName(serviceKey);
        services.AddThemisKeyedDecisionInferenceProvider(serviceKey, provider =>
            new OllamaSystemOneDecisionInferenceProvider(
                provider.GetRequiredService<IHttpClientFactory>(),
                provider.GetService<ILogger<OllamaSystemOneDecisionInferenceProvider>>(),
                httpClientName));
        services.AddOptions<OllamaOptions>(optionsName);
        if (configure is not null)
            services.Configure(optionsName, configure);
        services.AddHttpClient(httpClientName, (serviceProvider, client) =>
                ConfigureOllamaClient(serviceProvider, client, optionsName))
            .ConfigurePrimaryHttpMessageHandler(
                static () => new HttpClientHandler { AllowAutoRedirect = false });
        return services;
    }

    private static string GetOptionsName(string serviceKey) => $"Themis.Ollama:{serviceKey}";

    private static string GetHttpClientName(string serviceKey) => $"Themis.Ollama:{serviceKey}";

    private static void ConfigureOllamaClient(IServiceProvider services, HttpClient client) =>
        ConfigureOllamaClient(services, client, Options.DefaultName);

    private static void ConfigureOllamaClient(
        IServiceProvider services,
        HttpClient client,
        string optionsName)
    {
        var endpoint = services.GetRequiredService<IOptionsMonitor<OllamaOptions>>().Get(optionsName).Endpoint;
        if (endpoint is null ||
            !endpoint.IsAbsoluteUri ||
            (endpoint.Scheme is not "http" and not "https") ||
            !string.IsNullOrEmpty(endpoint.Query) ||
            !string.IsNullOrEmpty(endpoint.Fragment))
        {
            throw new ThemisConfigurationException(
                "OllamaOptions.Endpoint must be an absolute HTTP or HTTPS base address without a query or fragment.");
        }

        var endpointBuilder = new UriBuilder(endpoint);
        if (!endpointBuilder.Path.EndsWith('/'))
            endpointBuilder.Path += "/";
        client.BaseAddress = endpointBuilder.Uri;
    }
}
