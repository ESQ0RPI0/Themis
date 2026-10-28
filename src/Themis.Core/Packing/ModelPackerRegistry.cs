using Microsoft.Extensions.DependencyInjection;

namespace Themis.Core.Packing;

/// <summary>Resolves packers from keyed dependency-injection registrations.</summary>
internal sealed class ModelPackerRegistry(IServiceProvider services) : IModelPackerRegistry
{
    private readonly IServiceProvider _services = services ?? throw new ArgumentNullException(nameof(services));

    /// <inheritdoc />
    public IModelPacker Get(string formatKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(formatKey);
        return _services.GetKeyedService<IModelPacker>(formatKey)
            ?? throw new KeyNotFoundException($"No model packer is registered for format '{formatKey}'.");
    }
}
