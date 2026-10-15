using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Themis.Core.Packing;
using Themis.Inference.Gguf;
using Themis.Inference.Onnx;

namespace Themis.Inference.Extensions;

/// <summary>Registers ONNX model packers with the generic Core registry.</summary>
public static class ModelPackerServiceCollectionExtensions
{
    /// <summary>Gets the format key registered for the built-in Laya ONNX packer.</summary>
    public const string LayaOnnxFormatKey = "laya-onnx";

    /// <summary>Gets the format key registered for the built-in Laya GGUF packer.</summary>
    public const string LayaGgufFormatKey = "laya-gguf";

    /// <summary>Adds the built-in Laya ONNX packer.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddThemisOnnxModelPackers(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddThemisModelPackers();
        services.TryAddKeyedSingleton<IModelPacker, LayaOnnxModelPacker>(LayaOnnxFormatKey);
        return services;
    }

    /// <summary>Adds the built-in Laya GGUF packer.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <returns>The same service collection for chaining.</returns>
    public static IServiceCollection AddThemisLayaGgufModelPacker(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddThemisModelPackers();
        services.TryAddKeyedSingleton<IModelPacker, LayaGgufModelPacker>(LayaGgufFormatKey);
        return services;
    }
}
