using System.Runtime.InteropServices;
using Themis.Core.Interfaces;

namespace Themis.Inference.Extensions;

/// <summary>Validates the operating-system boundary for the TensorRT execution provider.</summary>
internal sealed class TensorRTInferenceRuntimeInitializer : IInferenceRuntimeInitializer
{
    /// <summary>Initializes the TensorRT runtime initializer.</summary>
    /// <param name="configuration">Device-selection and profiling configuration.</param>
    public TensorRTInferenceRuntimeInitializer(InferenceRuntimeConfiguration configuration)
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
                "The TensorRT execution provider currently targets Linux x64.");
        }

        return Task.CompletedTask;
    }
}
