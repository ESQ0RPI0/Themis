using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Themis.Core.Packing;
using Themis.Inference.Gguf.Runtime;

namespace Themis.Inference.Gguf;

/// <summary>Registers GGUF model packers.</summary>
public static class GgufModelPackerServiceCollectionExtensions
{
    /// <summary>Gets the canonical format key registered for the RLCD GGUF packer.</summary>
    public const string RlcdGgufFormatKey = "rlcd-gguf";

    /// <summary>Adds the built-in RLCD GGUF packer.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <param name="configure">Optional defaults and file-selection configuration.</param>
    /// <returns>The same service collection for chaining.</returns>
    public static IServiceCollection AddThemisRlcdGgufModelPacker(
        this IServiceCollection services,
        Action<RlcdGgufPackerOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddThemisModelPackers();
        services.AddOptions<RlcdGgufPackerOptions>();
        if (configure is not null)
            services.Configure(configure);
        services.TryAddKeyedSingleton<IModelPacker, RlcdGgufModelPacker>(RlcdGgufFormatKey);
        return services;
    }
}
