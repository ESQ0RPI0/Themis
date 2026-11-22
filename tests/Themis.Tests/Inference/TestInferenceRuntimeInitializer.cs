using Themis.Core.Interfaces;

namespace Themis.Tests.Inference;

/// <summary>Provides a no-op ONNX runtime initializer for constructor-only tests.</summary>
internal sealed class TestInferenceRuntimeInitializer : IInferenceRuntimeInitializer
{
    /// <inheritdoc />
    public Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.CompletedTask;
    }
}
