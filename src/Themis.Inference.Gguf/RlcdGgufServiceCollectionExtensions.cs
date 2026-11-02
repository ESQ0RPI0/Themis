using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Themis.Core.Extensions;
using Themis.Core.Interfaces;

namespace Themis.Inference.Gguf.Runtime;

/// <summary>Registers typed RLCD GGUF inference backed by an external llama.cpp server.</summary>
public static class RlcdGgufServiceCollectionExtensions
{
    private const string HttpClientName = "Themis.RlcdGguf";

    /// <summary>Registers the RLCD GGUF decision provider.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <param name="configure">Optional bundle and endpoint configuration.</param>
    /// <returns>The same service collection for chaining.</returns>
    public static IServiceCollection AddThemisRlcdGgufDecisionInference(
        this IServiceCollection services,
        Action<RlcdGgufOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddOptions<RlcdGgufOptions>();
        if (configure is not null)
            services.Configure(configure);

        services.AddHttpClient(HttpClientName);
        services.TryAddSingleton<IDecisionInferenceProvider>(provider =>
            new RlcdGgufDecisionInferenceProvider(
                provider.GetRequiredService<IHttpClientFactory>().CreateClient(HttpClientName),
                provider.GetRequiredService<IOptions<RlcdGgufOptions>>(),
                provider.GetService<Microsoft.Extensions.Logging.ILoggerFactory>()
                    ?.CreateLogger<RlcdGgufDecisionInferenceProvider>()));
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
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(serviceKey);

        var optionsName = $"{HttpClientName}:{serviceKey}";
        var httpClientName = optionsName;
        services.AddThemisKeyedDecisionInferenceProvider(serviceKey, provider =>
            new RlcdGgufDecisionInferenceProvider(
                provider.GetRequiredService<IHttpClientFactory>().CreateClient(httpClientName),
                Options.Create(provider.GetRequiredService<IOptionsMonitor<RlcdGgufOptions>>().Get(optionsName)),
                provider.GetService<ILoggerFactory>()?.CreateLogger<RlcdGgufDecisionInferenceProvider>()));
        services.AddOptions<RlcdGgufOptions>(optionsName);
        if (configure is not null)
            services.Configure(optionsName, configure);
        services.AddHttpClient(httpClientName);
        return services;
    }
}
