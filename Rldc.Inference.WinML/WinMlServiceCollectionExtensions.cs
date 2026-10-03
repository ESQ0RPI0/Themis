using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Rldc.Core.Interfaces;

namespace Rldc.Inference.Extensions;

/// <summary>Provides dependency-injection registration for the Windows ML inference runtime.</summary>
public static class WinMlServiceCollectionExtensions
{
    /// <summary>Activates Windows ML execution-provider discovery and registration for ONNX inference.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddRldcWinML(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.Replace(
            ServiceDescriptor.Singleton<IInferenceRuntimeInitializer, WinMlInferenceRuntimeInitializer>());
        return services;
    }
}
