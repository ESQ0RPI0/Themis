using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Themis.Inference.Gguf;

/// <summary>Compatibility registration methods for RLCD GGUF inference.</summary>
[Obsolete("Use Themis.Inference.Gguf.Runtime.RlcdGgufServiceCollectionExtensions.AddThemisRlcdGgufDecisionInference from the Themis.Inference.Gguf package. This compatibility API will be removed in the next major version.")]
public static class RlcdGgufServiceCollectionExtensions
{
    /// <summary>Registers RLCD GGUF inference using the compatibility options type.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <param name="configure">Optional bundle and endpoint configuration.</param>
    /// <returns>The same service collection for chaining.</returns>
    public static IServiceCollection AddThemisRlcdGgufDecisionInference(
        this IServiceCollection services,
        Action<RlcdGgufOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        var legacyOptions = new RlcdGgufOptions();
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
