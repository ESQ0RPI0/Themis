using Themis.Inference.Artifacts;
using Themis.Inference.Providers;

namespace Themis.Tests;

/// <summary>Validates custom manifest metadata during remote-bundle resolution tests.</summary>
internal sealed class TestCustomOnnxDecisionContractFactory : IOnnxDecisionContractFactory
{
    /// <summary>Gets the number of custom manifests validated.</summary>
    public int ValidationCount { get; private set; }

    /// <inheritdoc />
    public bool CanHandle(InferenceArtifactManifest manifest)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        return manifest.ContractType.Equals("custom-fixture-v1", StringComparison.Ordinal);
    }

    /// <inheritdoc />
    public void ValidateManifest(InferenceArtifactManifest manifest)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        if (manifest.CustomMetadata is not { } metadata ||
            !metadata.TryGetValue("fixtureContract", out var value) ||
            value.GetString() != "validated")
        {
            throw new InvalidDataException("Custom fixture manifest metadata is invalid.");
        }

        ValidationCount++;
    }

    /// <inheritdoc />
    public IOnnxDecisionContractHandler Create(OnnxDecisionContractContext context) =>
        throw new NotSupportedException("This test factory validates acquisition only.");
}
