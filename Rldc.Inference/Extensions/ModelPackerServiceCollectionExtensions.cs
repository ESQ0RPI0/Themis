using Microsoft.Extensions.DependencyInjection;
using Rldc.Core.Packing;
using Rldc.Inference.Onnx;

namespace Rldc.Inference.Extensions;

/// <summary>Registers ONNX model packers with the generic Core registry.</summary>
public static class ModelPackerServiceCollectionExtensions
{
    /// <summary>Adds the built-in Laya ONNX packer.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddRldcOnnxModelPackers(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddRldcModelPackers();
        services.AddKeyedSingleton<IModelPacker, LayaOnnxModelPacker>(LayaOnnxModelPacker.DefaultFormatKey);
        return services;
    }
}
