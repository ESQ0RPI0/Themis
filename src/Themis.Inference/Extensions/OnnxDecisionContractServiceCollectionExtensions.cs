using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Themis.Inference.Providers;

namespace Themis.Inference.Extensions;

/// <summary>Registers custom ONNX decision-contract factories for the default ONNX provider.</summary>
public static class OnnxDecisionContractServiceCollectionExtensions
{
    /// <summary>Registers a factory that can replace or extend the default provider's model contracts.</summary>
    /// <typeparam name="TFactory">Contract factory implementation to register.</typeparam>
    /// <param name="services">Service collection to update.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddThemisOnnxDecisionContractFactory<TFactory>(
        this IServiceCollection services)
        where TFactory : class, IOnnxDecisionContractFactory
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddEnumerable(
            ServiceDescriptor.Singleton<IOnnxDecisionContractFactory, TFactory>());
        return services;
    }
}
