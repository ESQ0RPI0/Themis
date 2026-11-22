using Themis.Inference.Artifacts;
using Themis.Inference.Providers;

namespace Themis.Tests.Inference.Providers.Examples;

/// <summary>Test factory that replaces RLCD inference with deterministic answers.</summary>
internal sealed class TestOnnxDecisionContractFactory : IOnnxDecisionContractFactory
{
    /// <inheritdoc />
    public bool CanHandle(InferenceArtifactManifest manifest)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        return manifest.RlcdModelContract is not null;
    }

    /// <inheritdoc />
    public IOnnxDecisionContractHandler Create(OnnxDecisionContractContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return new TestOnnxDecisionContractHandler(context.Manifest.ModelId);
    }
}
