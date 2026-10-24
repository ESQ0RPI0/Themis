using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Themis.Core.Interfaces;
using Themis.Inference.Providers;

namespace Themis.Inference.Extensions;

/// <summary>Provides dependency-injection registration for Qualcomm QNN NPU inference through Windows ML.</summary>
public static class QnnServiceCollectionExtensions
{
    /// <summary>Registers Windows ML discovery and requires the QNN NPU by default for ONNX inference.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <param name="configuration">Optional device-selection and profiling configuration.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddThemisQNN(
        this IServiceCollection services,
        InferenceRuntimeConfiguration? configuration = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        var runtimeConfiguration = configuration is null
            ? new InferenceRuntimeConfiguration
            {
                ExecutionPreference = InferenceExecutionPreference.RequireAccelerator,
                RequiredExecutionProviderName = QnnExecutionProviderPolicy.ProviderName
            }
            : configuration.RequiredExecutionProviderName is null
                ? configuration with
                {
                    RequiredExecutionProviderName = QnnExecutionProviderPolicy.ProviderName
                }
                : configuration;
        services.AddThemisWinML(runtimeConfiguration);
        services.TryAddEnumerable(
            ServiceDescriptor.Singleton<IOnnxExecutionProviderPolicy, QnnExecutionProviderPolicy>());
        return services;
    }
}
