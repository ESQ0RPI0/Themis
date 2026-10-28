using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Themis.Core.Interfaces;
using Themis.Inference.Providers;

namespace Themis.Inference.Extensions;

/// <summary>Provides dependency-injection registration for the AMD MIGraphX ONNX Runtime plugin.</summary>
public static class MIGraphXServiceCollectionExtensions
{
    /// <summary>Registers MIGraphX plugin discovery and GPU selection for ONNX inference.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <param name="pluginLibraryPath">Absolute path to an ONNX Runtime-compatible MIGraphX plugin library.</param>
    /// <param name="configuration">Optional device-selection and profiling configuration.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddThemisMIGraphX(
        this IServiceCollection services,
        string pluginLibraryPath,
        InferenceRuntimeConfiguration? configuration = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginLibraryPath);
        if (!Path.IsPathRooted(pluginLibraryPath))
        {
            throw new ArgumentException(
                "The MIGraphX plugin library path must be absolute.",
                nameof(pluginLibraryPath));
        }

        var runtimeConfiguration = configuration ?? new InferenceRuntimeConfiguration
        {
            ExecutionPreference = InferenceExecutionPreference.RequireGpu,
            RequiredExecutionProviderName = MIGraphXExecutionProviderPolicy.ProviderName
        };
        services.Replace(ServiceDescriptor.Singleton<IInferenceRuntimeInitializer>(
            _ => new MIGraphXInferenceRuntimeInitializer(runtimeConfiguration, pluginLibraryPath)));
        services.TryAddEnumerable(
            ServiceDescriptor.Singleton<IOnnxExecutionProviderPolicy, MIGraphXExecutionProviderPolicy>());
        return services;
    }
}
