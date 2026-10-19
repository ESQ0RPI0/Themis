using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Themis.Core.Interfaces;
using Themis.Inference.Models;
using Themis.Inference.Providers;
using Themis.Common.Exceptions;

namespace Themis.Inference.Ollama.Extensions;

/// <summary>Registers Ollama conversational inference services.</summary>
public static class OllamaServiceCollectionExtensions
{
    /// <summary>Registers the Ollama provider and model catalog without registering decision inference.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <param name="configure">Optional Ollama endpoint and default-model configuration.</param>
    /// <returns>The same service collection for chaining.</returns>
    public static IServiceCollection AddThemisOllamaChat(
        this IServiceCollection services,
        Action<OllamaOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddOptions<OllamaOptions>();
        if (configure is not null)
            services.Configure(configure);

        services.AddHttpClient(nameof(OllamaInferenceProvider), ConfigureOllamaClient);
        services.AddHttpClient(nameof(OllamaModelCatalog), ConfigureOllamaClient);
        services.TryAddTransient(provider => new OllamaInferenceProvider(
            provider.GetRequiredService<IHttpClientFactory>().CreateClient(nameof(OllamaInferenceProvider)),
            provider.GetRequiredService<IOptions<OllamaOptions>>().Value,
            provider.GetService<ILogger<OllamaInferenceProvider>>()));
        services.TryAddTransient(provider => new OllamaModelCatalog(
            provider.GetRequiredService<IHttpClientFactory>().CreateClient(nameof(OllamaModelCatalog)),
            provider.GetService<ILogger<OllamaModelCatalog>>()));
        services.TryAddTransient<IInferenceProvider>(provider =>
            provider.GetRequiredService<OllamaInferenceProvider>());
        services.TryAddTransient<IOllamaModelCatalog>(provider =>
            provider.GetRequiredService<OllamaModelCatalog>());
        return services;
    }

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
            ConfigureOllamaClient);
        services.TryAddSingleton<IDecisionInferenceProvider>(provider =>
            new OllamaSystemOneDecisionInferenceProvider(
                provider.GetRequiredService<IHttpClientFactory>(),
                provider.GetService<ILogger<OllamaSystemOneDecisionInferenceProvider>>()));
        return services;
    }

    private static void ConfigureOllamaClient(IServiceProvider services, HttpClient client)
    {
        var endpoint = services.GetRequiredService<IOptions<OllamaOptions>>().Value.Endpoint;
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
