using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Themis.Core.Interfaces;
using Themis.Inference.Providers;

namespace Themis.Inference.Extensions;

/// <summary>Provides dependency-injection registration for ONNX Runtime CUDA inference on Linux x64.</summary>
public static class CudaServiceCollectionExtensions
{
    /// <summary>Registers CUDA device selection for Themis ONNX inference.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <param name="configuration">Optional device-selection and profiling configuration.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddThemisCuda(
        this IServiceCollection services,
        InferenceRuntimeConfiguration? configuration = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        var runtimeConfiguration = configuration ?? new InferenceRuntimeConfiguration
        {
            ExecutionPreference = InferenceExecutionPreference.RequireGpu,
            RequiredExecutionProviderName = CudaExecutionProviderPolicy.ProviderName
        };
        services.Replace(ServiceDescriptor.Singleton<IInferenceRuntimeInitializer>(
            _ => new CudaInferenceRuntimeInitializer(runtimeConfiguration)));
        services.TryAddEnumerable(
            ServiceDescriptor.Singleton<IOnnxExecutionProviderPolicy, CudaExecutionProviderPolicy>());
        return services;
    }
}
