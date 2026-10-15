using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Themis.Core.Interfaces;

namespace Themis.Inference.Extensions;

/// <summary>Provides dependency-injection registration for the Windows ML inference runtime.</summary>
public static class WinMlServiceCollectionExtensions
{
    /// <summary>Registers Windows ML execution-provider discovery and accelerator selection for ONNX inference.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <param name="configuration">Optional device-selection and profiling configuration.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddThemisWinML(
        this IServiceCollection services,
        InferenceRuntimeConfiguration? configuration = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        var runtimeConfiguration = configuration ?? new InferenceRuntimeConfiguration
        {
            ExecutionPreference = InferenceExecutionPreference.RequireAccelerator
        };
        services.Replace(ServiceDescriptor.Singleton<IInferenceRuntimeInitializer>(
            provider => new WinMlInferenceRuntimeInitializer(
                runtimeConfiguration,
                provider.GetService<ILogger<WinMlInferenceRuntimeInitializer>>())));
        return services;
    }
}
