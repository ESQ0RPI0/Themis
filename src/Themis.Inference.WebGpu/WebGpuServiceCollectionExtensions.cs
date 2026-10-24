using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.ML.OnnxRuntime.EP.WebGpu;
using Themis.Core.Interfaces;
using Themis.Inference.Providers;

namespace Themis.Inference.Extensions;

/// <summary>Provides dependency-injection registration for ONNX Runtime WebGPU inference on Linux x64.</summary>
public static class WebGpuServiceCollectionExtensions
{
    /// <summary>Registers WebGPU plugin discovery and GPU selection for ONNX inference.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <param name="configuration">Optional device-selection and profiling configuration.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddThemisWebGpu(
        this IServiceCollection services,
        InferenceRuntimeConfiguration? configuration = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        var runtimeConfiguration = configuration ?? new InferenceRuntimeConfiguration
        {
            ExecutionPreference = InferenceExecutionPreference.RequireGpu,
            RequiredExecutionProviderName = WebGpuEp.GetEpName()
        };
        services.Replace(ServiceDescriptor.Singleton<IInferenceRuntimeInitializer>(
            _ => new WebGpuInferenceRuntimeInitializer(runtimeConfiguration)));
        services.TryAddEnumerable(
            ServiceDescriptor.Singleton<IOnnxExecutionProviderPolicy, WebGpuExecutionProviderPolicy>());
        return services;
    }
}
