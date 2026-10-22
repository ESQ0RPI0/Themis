#pragma warning disable CS0618 // This wrapper intentionally preserves the legacy registration API.
using Microsoft.Extensions.DependencyInjection;

namespace Themis.Inference.Gguf.Runtime;

/// <summary>Legacy service-registration methods for RLCD GGUF inference.</summary>
[Obsolete("Replace this legacy registration type with Themis.Inference.Gguf.Runtime.RlcdGgufServiceCollectionExtensions from the Themis.Inference.Gguf package. This compatibility API will be removed in the next major version.")]
public static class LayaGgufServiceCollectionExtensions
{
    /// <summary>Registers RLCD GGUF inference using the legacy configuration type.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <param name="configure">Optional bundle and endpoint configuration.</param>
    /// <returns>The same service collection for chaining.</returns>
    [Obsolete("Replace this legacy registration with Themis.Inference.Gguf.Runtime.RlcdGgufServiceCollectionExtensions.AddThemisRlcdGgufDecisionInference from the Themis.Inference.Gguf package. This compatibility API will be removed in the next major version.")]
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
