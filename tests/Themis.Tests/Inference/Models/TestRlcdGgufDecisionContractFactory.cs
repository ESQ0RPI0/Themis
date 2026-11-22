using Themis.Inference.Gguf.Runtime;

namespace Themis.Tests;

/// <summary>Creates the custom GGUF contract used to exercise extension-point registration.</summary>
internal sealed class TestRlcdGgufDecisionContractFactory : IRlcdGgufDecisionContractFactory
{
    /// <inheritdoc />
    public bool CanHandle(RlcdGgufModelManifest manifest)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        return true;
    }

    /// <inheritdoc />
    public IRlcdGgufDecisionContract Create(RlcdGgufDecisionContractContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return new TestRlcdGgufDecisionContract(context.Manifest.ModelId);
    }
}
