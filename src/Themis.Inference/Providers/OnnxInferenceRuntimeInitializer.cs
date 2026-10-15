using Rldc.Core.Interfaces;

namespace Rldc.Inference.Providers;

/// <summary>Uses the ONNX Runtime CPU execution provider without additional setup.</summary>
internal sealed class OnnxInferenceRuntimeInitializer : IInferenceRuntimeInitializer
{
    /// <inheritdoc />
    public Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.CompletedTask;
    }
}
