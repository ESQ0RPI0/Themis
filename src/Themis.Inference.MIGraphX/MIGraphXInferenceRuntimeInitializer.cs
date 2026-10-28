using Microsoft.ML.OnnxRuntime;
using Themis.Common.Exceptions;
using Themis.Core.Interfaces;

namespace Themis.Inference.Extensions;

/// <summary>Registers the MIGraphX plugin before ONNX sessions are created.</summary>
internal sealed class MIGraphXInferenceRuntimeInitializer : IInferenceRuntimeInitializer
{
    private const string RegistrationName = "themis_migraphx_ep";
    private static readonly SemaphoreSlim RegistrationGate = new(1, 1);
    private static string? _registeredPluginLibraryPath;
    private readonly string _pluginLibraryPath;

    /// <summary>Initializes the MIGraphX runtime initializer.</summary>
    /// <param name="configuration">Device-selection and profiling configuration.</param>
    /// <param name="pluginLibraryPath">Absolute path to the MIGraphX plugin library.</param>
    public MIGraphXInferenceRuntimeInitializer(
        InferenceRuntimeConfiguration configuration,
        string pluginLibraryPath)
    {
        Configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
        _pluginLibraryPath = Path.GetFullPath(
            pluginLibraryPath ?? throw new ArgumentNullException(nameof(pluginLibraryPath)));
    }

    /// <inheritdoc />
    public InferenceRuntimeConfiguration Configuration { get; }

    /// <inheritdoc />
    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!OperatingSystem.IsLinux())
            throw new PlatformNotSupportedException("The MIGraphX execution provider is supported on Linux only.");

        if (!File.Exists(_pluginLibraryPath))
        {
            throw new FileNotFoundException(
                "The configured MIGraphX ONNX Runtime plugin library was not found.",
                _pluginLibraryPath);
        }

        await RegistrationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var registeredPluginLibraryPath = Volatile.Read(ref _registeredPluginLibraryPath);
            if (registeredPluginLibraryPath is null)
            {
                OrtEnv.Instance().RegisterExecutionProviderLibrary(
                    RegistrationName,
                    _pluginLibraryPath);
                Volatile.Write(ref _registeredPluginLibraryPath, _pluginLibraryPath);
            }
            else if (!registeredPluginLibraryPath.Equals(_pluginLibraryPath, StringComparison.Ordinal))
            {
                throw new ThemisException(
                    $"The ONNX Runtime environment already registered MIGraphX plugin " +
                    $"'{registeredPluginLibraryPath}' and cannot also register '{_pluginLibraryPath}'.");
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
        if (Configuration.ExecutionPreference is not (
            InferenceExecutionPreference.RequireGpu or
            InferenceExecutionPreference.RequireAccelerator))
        {
            return;
        }

        var devices = OrtEnv.Instance().GetEpDevices();
        var available = devices.Any(device =>
            device.EpName.Equals(MIGraphXExecutionProviderPolicy.ProviderName, StringComparison.OrdinalIgnoreCase) &&
            device.HardwareDevice.Type is OrtHardwareDeviceType.GPU);
        if (available)
            return;

        var registeredDevices = string.Join(
            ", ",
            devices.Select(static device => $"{device.EpName}:{device.HardwareDevice.Type}"));
        throw new ThemisException(
            $"The MIGraphX execution provider is required by '{Configuration.ExecutionPreference}', " +
            $"but no matching MIGraphX GPU is available. Registered devices: [{registeredDevices}].");
    }
}
