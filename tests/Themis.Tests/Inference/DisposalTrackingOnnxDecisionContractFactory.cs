using Themis.Inference.Artifacts;
using Themis.Inference.Providers;

namespace Themis.Tests.Inference;

/// <summary>Creates a contract handler that records cleanup after failed ONNX provider construction.</summary>
internal sealed class DisposalTrackingOnnxDecisionContractFactory : IOnnxDecisionContractFactory
{
    /// <summary>Gets the number of handler disposal calls.</summary>
    public int DisposeCount { get; private set; }

    /// <summary>Gets the number of handler creation calls.</summary>
    public int CreateCount { get; private set; }

    /// <inheritdoc />
    public bool CanHandle(InferenceArtifactManifest manifest) =>
        manifest.ContractType.Equals("custom-test-v1", StringComparison.Ordinal);

    /// <inheritdoc />
    public IOnnxDecisionContractHandler Create(OnnxDecisionContractContext context)
    {
        CreateCount++;
        return new DisposalTrackingOnnxDecisionContractHandler(() => DisposeCount++);
    }
}
