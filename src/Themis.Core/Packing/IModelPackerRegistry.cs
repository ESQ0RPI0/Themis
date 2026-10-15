namespace Themis.Core.Packing;

/// <summary>Resolves model packers by explicit format key.</summary>
public interface IModelPackerRegistry
{
    /// <summary>Gets a packer for a format key.</summary>
    /// <param name="formatKey">Explicit format key.</param>
    /// <returns>The registered packer.</returns>
    IModelPacker Get(string formatKey);
}
