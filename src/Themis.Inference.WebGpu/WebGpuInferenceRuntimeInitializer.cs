using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.EP.WebGpu;
using System.Runtime.InteropServices;
using Themis.Common.Exceptions;
using Themis.Core.Interfaces;

namespace Themis.Inference.Extensions;

/// <summary>Registers the ONNX Runtime WebGPU plugin before creating inference sessions.</summary>
internal sealed class WebGpuInferenceRuntimeInitializer : IInferenceRuntimeInitializer
{
    private const string RegistrationName = "themis_webgpu_ep";
    private static readonly SemaphoreSlim RegistrationGate = new(1, 1);
    private static bool _registered;

    /// <summary>Initializes the WebGPU runtime initializer.</summary>
    /// <param name="configuration">Device-selection and profiling configuration.</param>
    public WebGpuInferenceRuntimeInitializer(InferenceRuntimeConfiguration configuration)
    {
        Configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
    }

    /// <inheritdoc />
    public InferenceRuntimeConfiguration Configuration { get; }

    /// <inheritdoc />
    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!OperatingSystem.IsLinux() || RuntimeInformation.ProcessArchitecture is not Architecture.X64)
        {
            throw new PlatformNotSupportedException(
                "The WebGPU provider prototype currently targets Linux x64 with a Vulkan loader.");
        }

        await RegistrationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!Volatile.Read(ref _registered))
            {
                OrtEnv.Instance().RegisterExecutionProviderLibrary(
                    RegistrationName,
                    WebGpuEp.GetLibraryPath());
                Volatile.Write(ref _registered, true);
            }
        }
        finally
        {
            RegistrationGate.Release();
        }

        cancellationToken.ThrowIfCancellationRequested();
        EnsureRequiredDeviceAvailable();
    }

    private void EnsureRequiredDeviceAvailable()
    {
        var requiredProviderName = Configuration.RequiredExecutionProviderName;
        var webGpuIsRequired = requiredProviderName is not null
            ? requiredProviderName.Equals(WebGpuEp.GetEpName(), StringComparison.OrdinalIgnoreCase)
            : Configuration.ExecutionPreference is
                InferenceExecutionPreference.RequireGpu or
                InferenceExecutionPreference.RequireAccelerator;
        if (!webGpuIsRequired)
            return;

        var devices = OrtEnv.Instance().GetEpDevices();
        var available = devices.Any(device =>
            device.EpName.Equals(WebGpuEp.GetEpName(), StringComparison.OrdinalIgnoreCase) &&
            device.HardwareDevice.Type is OrtHardwareDeviceType.GPU);
        if (available)
            return;

        var registeredDevices = string.Join(
            ", ",
            devices.Select(static device => $"{device.EpName}:{device.HardwareDevice.Type}"));
        throw new ThemisException(
            $"The WebGPU execution provider is required by '{Configuration.ExecutionPreference}', " +
            $"but no WebGPU GPU is available. Registered devices: [{registeredDevices}].");
    }
}
