using System.Runtime.InteropServices;
using Microsoft.ML.OnnxRuntime;
using Themis.Common.Exceptions;
using Themis.Core.Interfaces;

namespace Themis.Inference.Extensions;

/// <summary>Validates the Apple runtime when Core ML is explicitly required.</summary>
internal sealed class CoreMlInferenceRuntimeInitializer : IInferenceRuntimeInitializer
{
    /// <summary>Initializes the Core ML runtime initializer.</summary>
    /// <param name="configuration">Device-selection and profiling configuration.</param>
    public CoreMlInferenceRuntimeInitializer(InferenceRuntimeConfiguration configuration)
    {
        Configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
    }

    /// <inheritdoc />
    public InferenceRuntimeConfiguration Configuration { get; }

    /// <inheritdoc />
    public Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!string.Equals(
                Configuration.RequiredExecutionProviderName,
                CoreMlExecutionProviderPolicy.ProviderName,
                StringComparison.OrdinalIgnoreCase))
            return Task.CompletedTask;

        if (!OperatingSystem.IsMacOS() || RuntimeInformation.ProcessArchitecture is not Architecture.Arm64)
        {
            throw new PlatformNotSupportedException(
                "The Core ML provider prototype currently targets macOS arm64.");
        }

        var devices = OrtEnv.Instance().GetEpDevices();
        if (devices.Any(device =>
                device.EpName.Equals(
                    CoreMlExecutionProviderPolicy.ProviderName,
                    StringComparison.OrdinalIgnoreCase)))
            return Task.CompletedTask;

        var registeredDevices = string.Join(
            ", ",
            devices.Select(static device => $"{device.EpName}:{device.HardwareDevice.Type}"));
        throw new ThemisException(
            "The Core ML execution provider is required, but the loaded ONNX Runtime " +
            "native runtime does not expose CoreMLExecutionProvider. Use a matching " +
            "macOS arm64 runtime built with Core ML support. " +
            $"Registered devices: [{registeredDevices}].");
    }
}
