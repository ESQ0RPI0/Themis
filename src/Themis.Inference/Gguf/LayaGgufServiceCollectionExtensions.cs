#pragma warning disable CS0618 // This wrapper intentionally preserves the legacy registration API.
using Microsoft.Extensions.DependencyInjection;

namespace Themis.Inference.Gguf;

/// <summary>Legacy service-registration methods for RLCD GGUF inference.</summary>
[Obsolete("This legacy API is deprecated and will be removed in a future major version. Use RlcdGgufServiceCollectionExtensions instead.")]
public static class LayaGgufServiceCollectionExtensions
{
    /// <summary>Registers RLCD GGUF inference using the legacy configuration type.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <param name="configure">Optional bundle and endpoint configuration.</param>
    /// <returns>The same service collection for chaining.</returns>
    [Obsolete("This legacy API is deprecated and will be removed in a future major version. Use AddThemisRlcdGgufDecisionInference instead.")]
    public static IServiceCollection AddThemisLayaGgufDecisionInference(
        this IServiceCollection services,
        Action<LayaGgufOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        var legacyOptions = new LayaGgufOptions();
        configure?.Invoke(legacyOptions);
        return RlcdGgufServiceCollectionExtensions.AddThemisRlcdGgufDecisionInference(
            services,
            options =>
            {
                options.BundleDirectory = legacyOptions.BundleDirectory;
                options.EmbeddingsEndpoint = legacyOptions.EmbeddingsEndpoint;
            });
    }
}
#pragma warning restore CS0618
