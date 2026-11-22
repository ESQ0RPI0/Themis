using System.Text.Json;
using Themis.Inference.Gguf.Runtime;

namespace Themis.Tests;

/// <summary>Claims and validates the minimal custom GGUF manifest used by extensibility tests.</summary>
internal sealed class CustomRlcdGgufDecisionContractFactory : IRlcdGgufDecisionContractFactory
{
    /// <inheritdoc />
    public bool CanHandle(RlcdGgufModelManifest manifest)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        return manifest.ContractType.Equals("custom-gguf-v1", StringComparison.Ordinal);
    }

    /// <inheritdoc />
    public void ValidateManifest(RlcdGgufModelManifest manifest)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        if (manifest.CustomMetadata is not { } metadata ||
            !metadata.TryGetValue("fixtureContract", out var value) ||
            value.GetString() != "validated")
        {
            throw new InvalidDataException("Custom GGUF fixture metadata is invalid.");
        }
    }

    /// <inheritdoc />
    public IRlcdGgufDecisionContract Create(RlcdGgufDecisionContractContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return new TestRlcdGgufDecisionContract(context.Manifest.ModelId);
    }
}
