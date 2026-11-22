using Themis.Inference.Providers;

namespace Themis.Tests.Inference;

/// <summary>Exposes a fixed provider name so duplicate policy registration fails deterministically.</summary>
internal sealed class DuplicateOnnxExecutionProviderPolicy : IOnnxExecutionProviderPolicy
{
    /// <inheritdoc />
    public string ExecutionProviderName => "duplicate-test-provider";
}
