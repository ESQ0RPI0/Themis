using Microsoft.ML.OnnxRuntime;
using Microsoft.Windows.AI.MachineLearning;

namespace Themis.Tests.WinML.Integration;

/// <summary>Initializes Windows ML providers required by GPU and NPU integration tests.</summary>
internal static class GpuExecutionProviderTestSupport
{
    private static readonly SemaphoreSlim InitializationGate = new(1, 1);

    /// <summary>Registers installed Windows ML providers, then returns the registered GPU and NPU devices.</summary>
    /// <param name="cancellationToken">Token used to cancel provider setup.</param>
    /// <returns>GPU providers, catalog readiness, and all ONNX Runtime devices.</returns>
    public static async Task<(string[] GpuProviderNames, string[] CatalogProviderStates, string[] RegisteredDeviceNames)>
        EnsureRegisteredAsync(CancellationToken cancellationToken = default)
    {
        await InitializationGate.WaitAsync(cancellationToken);
        try
        {
            var catalog = ExecutionProviderCatalog.GetDefault();
            await catalog.EnsureAndRegisterCertifiedAsync();
            cancellationToken.ThrowIfCancellationRequested();
            var registeredDevices = OrtEnv.Instance().GetEpDevices();
            var catalogProviderStates = catalog.FindAllProviders()
                .Select(static provider => $"{provider.Name}:{provider.ReadyState}")
                .ToArray();
            var registeredDeviceNames = registeredDevices
                .Select(static device => $"{device.EpName}:{device.HardwareDevice.Type}")
                .ToArray();
            var gpuProviderNames = registeredDevices
                .Where(static device => device.HardwareDevice.Type is OrtHardwareDeviceType.GPU)
                .Select(static device => device.EpName)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();

            return (gpuProviderNames, catalogProviderStates, registeredDeviceNames);
        }
        finally
        {
            InitializationGate.Release();
        }
    }

    /// <summary>Formats diagnostics explaining why a required GPU provider is unavailable.</summary>
    /// <param name="requiredProviderName">Optional provider name required by the test.</param>
    /// <param name="discovery">Results from Windows ML and ONNX Runtime provider discovery.</param>
    /// <returns>A message containing the requested provider and discovery results.</returns>
    public static string DescribeUnavailable(
        string? requiredProviderName,
        (string[] GpuProviderNames, string[] CatalogProviderStates, string[] RegisteredDeviceNames) discovery)
    {
        var requirement = requiredProviderName is null
            ? "Windows ML did not register a GPU execution provider."
            : $"Windows ML did not register the {requiredProviderName} GPU execution provider.";
        return $"{requirement} Catalog providers: [{string.Join(", ", discovery.CatalogProviderStates)}]; " +
            $"ONNX Runtime devices: [{string.Join(", ", discovery.RegisteredDeviceNames)}].";
    }
}
