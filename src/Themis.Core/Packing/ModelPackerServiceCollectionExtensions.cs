using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Themis.Core.Packing;

/// <summary>Registers the generic keyed model-packer registry.</summary>
public static class ModelPackerServiceCollectionExtensions
{
    /// <summary>Adds the generic model-packer registry.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddThemisModelPackers(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddSingleton<IModelPackerRegistry, ModelPackerRegistry>();
        return services;
    }
}
