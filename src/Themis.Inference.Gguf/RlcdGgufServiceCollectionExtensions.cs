using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Themis.Core.Extensions;
using Themis.Core.Interfaces;
using Themis.Inference.Artifacts;
using Themis.Inference.Gguf;

namespace Themis.Inference.Gguf.Runtime;

/// <summary>Registers typed RLCD GGUF inference backed by an external llama.cpp server.</summary>
public static class RlcdGgufServiceCollectionExtensions
{
    private const string HttpClientName = "Themis.RlcdGguf";

    /// <summary>Registers a factory that extends or replaces a GGUF decision-model contract.</summary>
    /// <typeparam name="TFactory">Contract factory implementation to register.</typeparam>
    /// <param name="services">Service collection to update.</param>
    /// <returns>The same service collection for chaining.</returns>
    public static IServiceCollection AddThemisRlcdGgufDecisionContractFactory<TFactory>(
        this IServiceCollection services)
        where TFactory : class, IRlcdGgufDecisionContractFactory
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddEnumerable(
            ServiceDescriptor.Singleton<IRlcdGgufDecisionContractFactory, TFactory>());
        return services;
    }

    /// <summary>Registers a custom runtime that returns token embeddings for GGUF decision contracts.</summary>
    /// <typeparam name="TClient">Embedding runtime implementation to register.</typeparam>
    /// <param name="services">Service collection to update.</param>
    /// <returns>The same service collection for chaining.</returns>
    public static IServiceCollection AddThemisGgufEmbeddingClient<TClient>(
        this IServiceCollection services)
        where TClient : class, IGgufEmbeddingClient
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddSingleton<IGgufEmbeddingClient, TClient>();
        return services;
    }

    /// <summary>Registers the RLCD GGUF decision provider.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <param name="configure">Optional bundle and endpoint configuration.</param>
    /// <returns>The same service collection for chaining.</returns>
    public static IServiceCollection AddThemisRlcdGgufDecisionInference(
        this IServiceCollection services,
        Action<RlcdGgufOptions>? configure = null)
        => AddThemisRlcdGgufDecisionInference(services, configure, null);

    /// <summary>Registers RLCD GGUF inference and optional defaults for on-demand packing.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <param name="configure">Optional bundle and endpoint configuration.</param>
    /// <param name="configurePacker">Optional defaults for source files used during on-demand packing.</param>
    /// <returns>The same service collection for chaining.</returns>
    public static IServiceCollection AddThemisRlcdGgufDecisionInference(
        this IServiceCollection services,
        Action<RlcdGgufOptions>? configure,
        Action<RlcdGgufPackerOptions>? configurePacker)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddOptions<RlcdGgufOptions>();
        if (configure is not null)
            services.Configure(configure);

        services.AddThemisRlcdGgufModelPacker(configurePacker);
        services.AddThemisHuggingFaceModelDownloader();
        services.AddHttpClient(HttpClientName)
            .ConfigurePrimaryHttpMessageHandler(
                static () => new HttpClientHandler { AllowAutoRedirect = false });
        services.TryAddSingleton<IDecisionInferenceProvider>(provider =>
        {
            var options = provider.GetRequiredService<IOptions<RlcdGgufOptions>>().Value;
            if (options.PackOnMissingManifest ||
                !string.IsNullOrWhiteSpace(options.Model))
            {
                return new DeferredRlcdGgufDecisionInferenceProvider(
                    provider,
                    options,
                    HttpClientName,
                    provider.GetService<ILoggerFactory>());
            }

            return new RlcdGgufDecisionInferenceProvider(
                provider.GetRequiredService<IHttpClientFactory>().CreateClient(HttpClientName),
                Options.Create(options),
                provider.GetService<ILoggerFactory>()?.CreateLogger<RlcdGgufDecisionInferenceProvider>(),
                provider.GetServices<IRlcdGgufDecisionContractFactory>(),
                provider.GetService<IGgufEmbeddingClient>());
        });
        return services;
    }

    /// <summary>Registers a separately configured keyed RLCD GGUF decision provider.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <param name="serviceKey">Unique key used to resolve this provider.</param>
    /// <param name="configure">Optional bundle and endpoint configuration.</param>
    /// <returns>The same service collection for chaining.</returns>
    public static IServiceCollection AddThemisRlcdGgufDecisionInference(
        this IServiceCollection services,
        string serviceKey,
        Action<RlcdGgufOptions>? configure = null)
        => AddThemisRlcdGgufDecisionInference(services, serviceKey, configure, null);

    /// <summary>Registers a separately configured keyed RLCD GGUF provider with optional packing defaults.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <param name="serviceKey">Unique key used to resolve this provider.</param>
    /// <param name="configure">Optional bundle and endpoint configuration.</param>
    /// <param name="configurePacker">Optional defaults for source files used during on-demand packing.</param>
    /// <returns>The same service collection for chaining.</returns>
    public static IServiceCollection AddThemisRlcdGgufDecisionInference(
        this IServiceCollection services,
        string serviceKey,
        Action<RlcdGgufOptions>? configure,
        Action<RlcdGgufPackerOptions>? configurePacker)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(serviceKey);

        services.AddThemisRlcdGgufModelPacker(configurePacker);
        services.AddThemisHuggingFaceModelDownloader();
        var optionsName = $"{HttpClientName}:{serviceKey}";
        var httpClientName = optionsName;
        services.AddThemisKeyedDecisionInferenceProvider(serviceKey, provider =>
        {
            var options = provider.GetRequiredService<IOptionsMonitor<RlcdGgufOptions>>().Get(optionsName);
            if (options.PackOnMissingManifest ||
                !string.IsNullOrWhiteSpace(options.Model))
            {
                return new DeferredRlcdGgufDecisionInferenceProvider(
                    provider,
                    options,
                    httpClientName,
                    provider.GetService<ILoggerFactory>());
            }

            return new RlcdGgufDecisionInferenceProvider(
                provider.GetRequiredService<IHttpClientFactory>().CreateClient(httpClientName),
                Options.Create(options),
                provider.GetService<ILoggerFactory>()?.CreateLogger<RlcdGgufDecisionInferenceProvider>(),
                provider.GetServices<IRlcdGgufDecisionContractFactory>(),
                provider.GetService<IGgufEmbeddingClient>());
        });
        services.AddOptions<RlcdGgufOptions>(optionsName);
        if (configure is not null)
            services.Configure(optionsName, configure);
        services.AddHttpClient(httpClientName)
            .ConfigurePrimaryHttpMessageHandler(
                static () => new HttpClientHandler { AllowAutoRedirect = false });
        return services;
    }
}
