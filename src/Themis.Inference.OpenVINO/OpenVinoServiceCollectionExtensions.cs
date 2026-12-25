using Intel.ML.OnnxRuntime.EP.OpenVINO;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Themis.Core.Interfaces;
using Themis.Inference.Providers;

namespace Themis.Inference.Extensions;

/// <summary>Provides dependency-injection registration for the OpenVINO ONNX Runtime execution provider.</summary>
public static class OpenVinoServiceCollectionExtensions
{
    /// <summary>Registers OpenVINO execution-provider discovery and accelerator selection for ONNX inference.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <param name="configuration">Optional device-selection and profiling configuration.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddThemisOpenVINO(
        this IServiceCollection services,
        InferenceRuntimeConfiguration? configuration = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        var runtimeConfiguration = configuration ?? new InferenceRuntimeConfiguration
        {
            ExecutionPreference = InferenceExecutionPreference.RequireAccelerator,
            RequiredExecutionProviderName = OpenVINOEp.GetEpName()
        };
        services.Replace(ServiceDescriptor.Singleton<IInferenceRuntimeInitializer>(
            _ => new OpenVinoInferenceRuntimeInitializer(runtimeConfiguration)));
        services.TryAddEnumerable(
            ServiceDescriptor.Singleton<IOnnxExecutionProviderPolicy, OpenVinoExecutionProviderPolicy>());
        return services;
    }
}
