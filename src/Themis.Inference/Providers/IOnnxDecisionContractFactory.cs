using Themis.Inference.Artifacts;

namespace Themis.Inference.Providers;

/// <summary>Creates a per-bundle ONNX decision contract handler for the default provider.</summary>
public interface IOnnxDecisionContractFactory
{
    /// <summary>Indicates whether this factory supports the supplied manifest.</summary>
    /// <param name="manifest">Validated model manifest.</param>
    /// <returns><see langword="true"/> when this factory can handle the manifest.</returns>
    bool CanHandle(InferenceArtifactManifest manifest);

    /// <summary>Validates contract-specific manifest metadata after common bundle validation.</summary>
    /// <param name="manifest">Manifest whose common fields and declared artifact paths were validated.</param>
    void ValidateManifest(InferenceArtifactManifest manifest)
    {
        ArgumentNullException.ThrowIfNull(manifest);
    }

    /// <summary>Creates a contract handler for the resolved bundle.</summary>
    /// <param name="context">Resolved artifact and configuration context.</param>
    /// <returns>The per-bundle contract handler.</returns>
    IOnnxDecisionContractHandler Create(OnnxDecisionContractContext context);
}
