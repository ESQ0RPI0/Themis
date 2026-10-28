using Intel.ML.OnnxRuntime.EP.OpenVINO;
using Microsoft.ML.OnnxRuntime;
using Themis.Core.Interfaces;
using Themis.Common.Exceptions;

namespace Themis.Inference.Extensions;

/// <summary>Registers the OpenVINO plugin execution provider before ONNX sessions are created.</summary>
internal sealed class OpenVinoInferenceRuntimeInitializer : IInferenceRuntimeInitializer
{
    private const string RegistrationName = "themis_openvino_ep";
    private static readonly SemaphoreSlim RegistrationGate = new(1, 1);
    private static bool _registered;

    /// <summary>Initializes the OpenVINO runtime initializer.</summary>
    /// <param name="configuration">Device-selection and profiling configuration.</param>
    public OpenVinoInferenceRuntimeInitializer(InferenceRuntimeConfiguration configuration)
    {
        Configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
    }

    /// <inheritdoc />
    public InferenceRuntimeConfiguration Configuration { get; }

    /// <inheritdoc />
    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!Volatile.Read(ref _registered))
        {
            await RegistrationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                if (!Volatile.Read(ref _registered))
                {
                    OrtEnv.Instance().RegisterExecutionProviderLibrary(
                        RegistrationName,
                        OpenVINOEp.GetLibraryPath());
                    Volatile.Write(ref _registered, true);
                }
            }
            finally
            {
                RegistrationGate.Release();
            }
        }

        EnsureRequiredDeviceAvailable();
    }

    private void EnsureRequiredDeviceAvailable()
    {
        var devices = OrtEnv.Instance().GetEpDevices();
        var available = Configuration.ExecutionPreference switch
        {
            InferenceExecutionPreference.RequireGpu => devices.Any(device =>
                device.EpName.Equals(OpenVINOEp.GetEpName(), StringComparison.OrdinalIgnoreCase) &&
                device.HardwareDevice.Type is OrtHardwareDeviceType.GPU),
            InferenceExecutionPreference.RequireAccelerator => devices.Any(device =>
                device.EpName.Equals(OpenVINOEp.GetEpName(), StringComparison.OrdinalIgnoreCase) &&
                device.HardwareDevice.Type is OrtHardwareDeviceType.GPU or OrtHardwareDeviceType.NPU),
            _ => true
        };
        if (available)
            return;

        var requiredDevice = Configuration.ExecutionPreference is InferenceExecutionPreference.RequireGpu
            ? "GPU"
            : "GPU or NPU";
        var registeredDevices = string.Join(
            ", ",
            devices.Select(static device => $"{device.EpName}:{device.HardwareDevice.Type}"));
        throw new ThemisException(
            $"The OpenVINO execution provider is required by '{Configuration.ExecutionPreference}', " +
            $"but no matching OpenVINO {requiredDevice} is available. " +
            $"Registered devices: [{registeredDevices}].");
    }
}
