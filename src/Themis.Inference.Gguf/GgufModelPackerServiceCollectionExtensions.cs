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

    /// <summary>Gets the legacy format key registered for the RLCD GGUF packer.</summary>
    public const string LayaGgufFormatKey = "laya-gguf";

    /// <summary>Adds the built-in RLCD GGUF packer under its canonical and legacy keys.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <returns>The same service collection for chaining.</returns>
    public static IServiceCollection AddThemisRlcdGgufModelPacker(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddThemisModelPackers();
        services.TryAddKeyedSingleton<IModelPacker, RlcdGgufModelPacker>(RlcdGgufFormatKey);
#pragma warning disable CS0618 // Register the legacy key so existing packer callers keep working.
        services.TryAddKeyedSingleton<IModelPacker, RlcdGgufModelPacker>(LayaGgufFormatKey);
#pragma warning restore CS0618
        return services;
    }
}
