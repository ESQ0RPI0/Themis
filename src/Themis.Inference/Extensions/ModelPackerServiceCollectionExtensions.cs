using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Themis.Core.Packing;
using Themis.Inference.Onnx;

namespace Themis.Inference.Extensions;

/// <summary>Registers built-in model packers with the generic Core registry.</summary>
public static class ModelPackerServiceCollectionExtensions
{
    /// <summary>Gets the canonical format key registered for the built-in RLCD ONNX packer.</summary>
    public const string RlcdOnnxFormatKey = "rlcd-onnx";

    /// <summary>Adds the built-in RLCD ONNX packer.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <param name="configure">Optional source and file-selection defaults.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddThemisOnnxModelPackers(
        this IServiceCollection services,
        Action<RlcdOnnxPackerOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddThemisModelPackers();
        services.AddLogging();
        services.AddOptions<RlcdOnnxPackerOptions>();
        services.AddOptions<RlcdOnnxContractOptions>();
        if (configure is not null)
            services.Configure(configure);
        services.TryAddKeyedSingleton<IModelPacker, RlcdOnnxModelPacker>(RlcdOnnxFormatKey);
        return services;
    }

    /// <summary>Configures default RLCD ONNX tensor names without changing packer artifact defaults.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <param name="configure">Configuration callback for RLCD ONNX tensor-name defaults.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection ConfigureThemisRlcdOnnxContractDefaults(
        this IServiceCollection services,
        Action<RlcdOnnxContractOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);
        services.AddOptions<RlcdOnnxContractOptions>();
        services.Configure(configure);
        return services;
    }
}
