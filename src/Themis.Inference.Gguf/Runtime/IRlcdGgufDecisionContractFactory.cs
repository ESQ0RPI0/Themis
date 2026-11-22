namespace Themis.Inference.Gguf.Runtime;

/// <summary>Creates a per-bundle decision contract used by the default GGUF provider.</summary>
public interface IRlcdGgufDecisionContractFactory
{
    /// <summary>Indicates whether this factory supports the supplied GGUF manifest.</summary>
    /// <param name="manifest">Validated GGUF manifest.</param>
    /// <returns><see langword="true"/> when this factory can handle the manifest.</returns>
    bool CanHandle(RlcdGgufModelManifest manifest);

    /// <summary>Validates contract-specific metadata after shared GGUF bundle validation.</summary>
    /// <param name="manifest">Manifest whose shared fields and declared artifact paths were validated.</param>
    void ValidateManifest(RlcdGgufModelManifest manifest)
    {
        ArgumentNullException.ThrowIfNull(manifest);
    }

    /// <summary>Creates a contract implementation for the resolved bundle.</summary>
    /// <param name="context">Resolved artifact and manifest context.</param>
    /// <returns>The per-bundle decision contract.</returns>
    IRlcdGgufDecisionContract Create(RlcdGgufDecisionContractContext context);
}
