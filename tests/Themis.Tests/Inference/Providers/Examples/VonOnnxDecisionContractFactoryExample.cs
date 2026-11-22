using Themis.Inference.Artifacts;
using Themis.Inference.Providers;

namespace Themis.Tests.Inference.Providers.Examples;

/// <summary>Registers the Von option-marker handler for its custom artifact-manifest contract.</summary>
internal sealed class VonOnnxDecisionContractFactoryExample : IOnnxDecisionContractFactory
{
    private const string ContractType = "von-option-marker-v1";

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
        return new VonOnnxDecisionContractHandlerExample(context);
    }
}
