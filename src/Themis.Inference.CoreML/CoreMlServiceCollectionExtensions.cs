using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Themis.Core.Interfaces;
using Themis.Inference.Providers;

namespace Themis.Inference.Extensions;

/// <summary>Provides dependency-injection registration for the ONNX Runtime Core ML execution provider.</summary>
public static class CoreMlServiceCollectionExtensions
{
    /// <summary>Registers Core ML provider discovery and selection for ONNX inference.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <param name="configuration">Optional device-selection and profiling configuration.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddThemisCoreML(
        this IServiceCollection services,
        InferenceRuntimeConfiguration? configuration = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        var runtimeConfiguration = configuration ?? new InferenceRuntimeConfiguration
        {
            ExecutionPreference = InferenceExecutionPreference.RequireAccelerator,
            RequiredExecutionProviderName = CoreMlExecutionProviderPolicy.ProviderName
        };
        services.Replace(ServiceDescriptor.Singleton<IInferenceRuntimeInitializer>(
            _ => new CoreMlInferenceRuntimeInitializer(runtimeConfiguration)));
        services.TryAddEnumerable(
            ServiceDescriptor.Singleton<IOnnxExecutionProviderPolicy, CoreMlExecutionProviderPolicy>());
        return services;
    }
}
