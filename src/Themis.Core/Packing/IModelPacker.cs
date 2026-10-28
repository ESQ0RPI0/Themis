namespace Themis.Core.Packing;

/// <summary>Describes one model-packing implementation.</summary>
public interface IModelPacker
{
    /// <summary>Gets the explicit format key handled by the packer.</summary>
    string FormatKey { get; }

    /// <summary>Packs a model into an Themis artifact bundle.</summary>
    /// <param name="request">Packing request.</param>
    /// <param name="cancellationToken">Token used to cancel the operation.</param>
    /// <returns>A task that completes when the bundle is written.</returns>
    Task PackAsync(ModelPackRequest request, CancellationToken cancellationToken = default);
}
