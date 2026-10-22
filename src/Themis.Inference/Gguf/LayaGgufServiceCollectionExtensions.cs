using Microsoft.Extensions.DependencyInjection;

namespace Themis.Inference.Gguf;

#pragma warning disable CS0618 // Preserve the obsolete public compatibility registration.
/// <summary>Compatibility registration methods for legacy Laya GGUF inference.</summary>
[Obsolete("Replace this legacy Laya registration with Themis.Inference.Gguf.Runtime.RlcdGgufServiceCollectionExtensions.AddThemisRlcdGgufDecisionInference from the Themis.Inference.Gguf package. This compatibility API will be removed in the next major version.")]
public static class LayaGgufServiceCollectionExtensions
{
    /// <summary>Registers RLCD GGUF inference using legacy Laya options.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <param name="configure">Optional bundle and endpoint configuration.</param>
    /// <returns>The same service collection for chaining.</returns>
    public static IServiceCollection AddThemisLayaGgufDecisionInference(
        this IServiceCollection services,
        Action<LayaGgufOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        var legacyOptions = new LayaGgufOptions();
        configure?.Invoke(legacyOptions);
        return Runtime.RlcdGgufServiceCollectionExtensions.AddThemisRlcdGgufDecisionInference(
            services,
            options =>
            {
                options.BundleDirectory = legacyOptions.BundleDirectory;
                options.EmbeddingsEndpoint = legacyOptions.EmbeddingsEndpoint;
            });
    }
}
#pragma warning restore CS0618
