using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Themis.Inference.Providers;

namespace Themis.Inference.Extensions;

/// <summary>Provides dependency-injection registration for ONNX execution-provider policies.</summary>
public static class OnnxExecutionProviderServiceCollectionExtensions
{
    /// <summary>Registers one provider policy without replacing policies for other execution providers.</summary>
    /// <typeparam name="TPolicy">Provider policy implementation to register.</typeparam>
    /// <param name="services">Service collection to update.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddThemisOnnxExecutionProviderPolicy<TPolicy>(
        this IServiceCollection services)
        where TPolicy : class, IOnnxExecutionProviderPolicy
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IOnnxExecutionProviderPolicy, TPolicy>());
        return services;
    }
}
