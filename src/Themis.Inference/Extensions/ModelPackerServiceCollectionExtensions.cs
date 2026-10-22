using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Themis.Core.Packing;
using Themis.Inference.Gguf;
using Themis.Inference.Onnx;

namespace Themis.Inference.Extensions;

/// <summary>Registers built-in model packers with the generic Core registry.</summary>
public static class ModelPackerServiceCollectionExtensions
{
    /// <summary>Gets the canonical format key registered for the built-in RLCD ONNX packer.</summary>
    public const string RlcdOnnxFormatKey = "rlcd-onnx";

    /// <summary>Gets the canonical format key registered for the built-in RLCD GGUF packer.</summary>
    [Obsolete("Use Themis.Inference.Gguf.GgufModelPackerServiceCollectionExtensions.RlcdGgufFormatKey from the Themis.Inference.Gguf package. This compatibility API will be removed in the next major version.")]
    public const string RlcdGgufFormatKey = "rlcd-gguf";

    /// <summary>Gets the legacy format key registered for the ONNX packer.</summary>
    [Obsolete("Replace this legacy ONNX key with Themis.Inference.Extensions.ModelPackerServiceCollectionExtensions.RlcdOnnxFormatKey from the Themis.Inference package. This compatibility API will be removed in the next major version.")]
    public const string LayaOnnxFormatKey = "laya-onnx";

    /// <summary>Gets the legacy format key registered for the GGUF packer.</summary>
    [Obsolete("Use Themis.Inference.Gguf.GgufModelPackerServiceCollectionExtensions.RlcdGgufFormatKey from the Themis.Inference.Gguf package. This compatibility API will be removed in the next major version.")]
    public const string LayaGgufFormatKey = "laya-gguf";

    /// <summary>Adds the built-in RLCD ONNX packer.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddThemisOnnxModelPackers(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddThemisModelPackers();
        services.TryAddKeyedSingleton<IModelPacker, RlcdOnnxModelPacker>(RlcdOnnxFormatKey);
#pragma warning disable CS0618 // Register the legacy key so existing packer callers keep working.
        services.TryAddKeyedSingleton<IModelPacker, RlcdOnnxModelPacker>(LayaOnnxFormatKey);
#pragma warning restore CS0618
        return services;
    }

    /// <summary>Adds the built-in RLCD GGUF packer.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <returns>The same service collection for chaining.</returns>
    [Obsolete("Use Themis.Inference.Gguf.GgufModelPackerServiceCollectionExtensions.AddThemisRlcdGgufModelPacker from the Themis.Inference.Gguf package. This compatibility API will be removed in the next major version.")]
    public static IServiceCollection AddThemisRlcdGgufModelPacker(this IServiceCollection services)
        => GgufModelPackerServiceCollectionExtensions.AddThemisRlcdGgufModelPacker(services);

    /// <summary>Adds the RLCD GGUF packer under its canonical and legacy format keys.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <returns>The same service collection for chaining.</returns>
    [Obsolete("Replace this legacy Laya packer registration with Themis.Inference.Gguf.GgufModelPackerServiceCollectionExtensions.AddThemisRlcdGgufModelPacker from the Themis.Inference.Gguf package. This compatibility API will be removed in the next major version.")]
    public static IServiceCollection AddThemisLayaGgufModelPacker(this IServiceCollection services)
    {
#pragma warning disable CS0618 // Preserve the old packer registration method until the next major version.
        return AddThemisRlcdGgufModelPacker(services);
#pragma warning restore CS0618
    }
}
