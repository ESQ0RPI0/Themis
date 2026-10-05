using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Rldc.Core.Packing;

/// <summary>Describes one model-packing implementation.</summary>
public interface IModelPacker
{
    /// <summary>Gets the explicit format key handled by the packer.</summary>
    string FormatKey { get; }

    /// <summary>Packs a model into an Rldc artifact bundle.</summary>
    /// <param name="request">Packing request.</param>
    /// <param name="cancellationToken">Token used to cancel the operation.</param>
    /// <returns>A task that completes when the bundle is written.</returns>
    Task PackAsync(ModelPackRequest request, CancellationToken cancellationToken = default);
}

/// <summary>Contains common inputs for a model-packing operation.</summary>
public sealed record ModelPackRequest
{
    /// <summary>Gets the source repository URL or owner/name.</summary>
    public required string Source { get; init; }

    /// <summary>Gets the output bundle directory.</summary>
    public required string OutputDirectory { get; init; }

    /// <summary>Gets the model-data root that contains the output bundle.</summary>
    public string? ModelRootDirectory { get; init; }

    /// <summary>Gets the model file path in the source repository.</summary>
    public string ModelFile { get; init; } = "laya.onnx";

    /// <summary>Gets the tokenizer file path in the source repository.</summary>
    public string TokenizerFile { get; init; } = "tokenizer.json";

    /// <summary>Gets the optional calibration/configuration file.</summary>
    public string ConfigFile { get; init; } = "laya_config.json";

    /// <summary>Gets explicitly selected external data files.</summary>
    public IReadOnlyList<string> ExternalDataFiles { get; init; } = [];

    /// <summary>Gets the exported sequence length.</summary>
    public int SequenceLength { get; init; } = 512;

    /// <summary>Gets the maximum number of options.</summary>
    public int MaxOptions { get; init; } = 32;

    /// <summary>Gets the source revision.</summary>
    public string Revision { get; init; } = "main";

    /// <summary>Gets whether this packing operation may download remote model files.</summary>
    public bool AllowDownload { get; init; }
}

/// <summary>Resolves model packers by explicit format key.</summary>
public interface IModelPackerRegistry
{
    /// <summary>Gets a packer for a format key.</summary>
    /// <param name="formatKey">Explicit format key.</param>
    /// <returns>The registered packer.</returns>
    IModelPacker Get(string formatKey);
}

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

/// <summary>Registers the generic keyed model-packer registry.</summary>
public static class ModelPackerServiceCollectionExtensions
{
    /// <summary>Adds the generic model-packer registry.</summary>
    /// <param name="services">Service collection to update.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddRldcModelPackers(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddSingleton<IModelPackerRegistry, ModelPackerRegistry>();
        return services;
    }
}
