using Themis.Inference.Artifacts;
using Themis.Inference.Providers;

namespace Themis.Tests.Inference.Providers.Examples;

/// <summary>Registers the Vela render31 handler for its custom artifact-manifest contract.</summary>
internal sealed class VelaRender31OnnxDecisionContractFactoryExample : IOnnxDecisionContractFactory
{
    private const string ContractType = "vela-render31-v1";

    /// <inheritdoc />
    public bool CanHandle(InferenceArtifactManifest manifest)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        return manifest.ContractType.Equals(ContractType, StringComparison.OrdinalIgnoreCase);
    }

    /// <inheritdoc />
    public IOnnxDecisionContractHandler Create(OnnxDecisionContractContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return new VelaRender31OnnxDecisionContractHandlerExample(context);
    }
}
