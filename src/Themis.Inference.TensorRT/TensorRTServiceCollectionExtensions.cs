using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Themis.Core.Interfaces;
using Themis.Inference.Providers;

namespace Themis.Inference.Extensions;

/// <summary>Provides dependency-injection registration for the experimental ONNX Runtime TensorRT provider.</summary>
public static class TensorRTServiceCollectionExtensions
{
    /// <summary>Registers TensorRT as the required provider with CUDA fallback for unsupported graph partitions.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <param name="configuration">Optional device-selection and profiling configuration.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddThemisTensorRT(
        this IServiceCollection services,
        InferenceRuntimeConfiguration? configuration = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        var runtimeConfiguration = configuration ?? new InferenceRuntimeConfiguration
        {
            ExecutionPreference = InferenceExecutionPreference.RequireGpu,
            RequiredExecutionProviderName = TensorRTExecutionProviderPolicy.ProviderName
        };

        services.Replace(ServiceDescriptor.Singleton<IInferenceRuntimeInitializer>(
            _ => new TensorRTInferenceRuntimeInitializer(runtimeConfiguration)));
        services.TryAddEnumerable(
            ServiceDescriptor.Singleton<IOnnxExecutionProviderPolicy, TensorRTCudaFallbackExecutionProviderPolicy>());
        services.TryAddEnumerable(
            ServiceDescriptor.Singleton<IOnnxExecutionProviderPolicy, TensorRTExecutionProviderPolicy>());
        return services;
    }
}
