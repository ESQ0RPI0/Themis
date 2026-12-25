using System.Runtime.InteropServices;
using Themis.Core.Interfaces;

namespace Themis.Inference.Extensions;

/// <summary>Supplies CUDA device-selection settings to the shared ONNX inference runtime.</summary>
internal sealed class CudaInferenceRuntimeInitializer : IInferenceRuntimeInitializer
{
    /// <summary>Initializes the runtime configuration for CUDA provider selection.</summary>
    /// <param name="configuration">CUDA device-selection and profiling configuration.</param>
    public CudaInferenceRuntimeInitializer(InferenceRuntimeConfiguration configuration)
    {
        Configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
    }

    /// <inheritdoc />
    public InferenceRuntimeConfiguration Configuration { get; }

    /// <inheritdoc />
    public Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!OperatingSystem.IsLinux() || RuntimeInformation.ProcessArchitecture is not Architecture.X64)
        {
            throw new PlatformNotSupportedException(
                "The CUDA execution provider currently targets Linux x64.");
        }

        return Task.CompletedTask;
    }
}
