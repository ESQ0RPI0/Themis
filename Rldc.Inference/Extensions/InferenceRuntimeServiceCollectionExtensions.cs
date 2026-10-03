using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Rldc.Core.Interfaces;
using Rldc.Inference.Providers;

namespace Rldc.Inference.Extensions;

/// <summary>Provides dependency-injection registration for inference runtimes.</summary>
public static class InferenceRuntimeServiceCollectionExtensions
{
    /// <summary>Registers the default ONNX Runtime initialization strategy.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddRldcOnnxInferenceRuntime(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddSingleton<IInferenceRuntimeInitializer, OnnxInferenceRuntimeInitializer>();
        return services;
    }

}
