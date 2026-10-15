using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Themis.Core.Interfaces;

namespace Themis.Inference.Gguf;

/// <summary>Registers typed Laya GGUF inference backed by an external llama.cpp server.</summary>
public static class LayaGgufServiceCollectionExtensions
{
    private const string HttpClientName = "Themis.LayaGguf";

    /// <summary>Registers the Laya GGUF decision provider.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <param name="configure">Optional bundle and endpoint configuration.</param>
    /// <returns>The same service collection for chaining.</returns>
    public static IServiceCollection AddThemisLayaGgufDecisionInference(
        this IServiceCollection services,
        Action<LayaGgufOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddOptions<LayaGgufOptions>();
        if (configure is not null)
            services.Configure(configure);

        services.AddHttpClient(HttpClientName);
        services.TryAddSingleton<IDecisionInferenceProvider>(provider =>
            new LayaGgufDecisionInferenceProvider(
                provider.GetRequiredService<IHttpClientFactory>().CreateClient(HttpClientName),
                provider.GetRequiredService<IOptions<LayaGgufOptions>>()));
        return services;
    }
}
