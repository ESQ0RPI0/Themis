using Microsoft.ML.OnnxRuntime;

namespace Themis.Inference.Providers;

/// <summary>Configures session creation and run behavior for one ONNX Runtime execution provider.</summary>
public interface IOnnxExecutionProviderPolicy
{
    /// <summary>Gets the execution-provider name reported by ONNX Runtime.</summary>
    string ExecutionProviderName { get; }

    /// <summary>Gets whether this policy permits selecting a particular execution-provider device.</summary>
    /// <param name="device">Candidate execution-provider device.</param>
    /// <returns>Whether the device is eligible for this provider policy.</returns>
    bool IsDeviceEligible(OrtEpDevice device)
    {
        ArgumentNullException.ThrowIfNull(device);
        return true;
    }

    /// <summary>Gets the priority used when choosing among eligible devices; higher values are preferred.</summary>
    /// <param name="device">Candidate execution-provider device.</param>
    /// <returns>The device-selection priority.</returns>
    int GetSelectionPriority(OrtEpDevice device) => 0;

    /// <summary>Gets options passed when attaching the selected device to an ONNX session.</summary>
    /// <param name="device">Selected execution-provider device.</param>
    /// <returns>Execution-provider options keyed by their ONNX Runtime option names.</returns>
    IReadOnlyDictionary<string, string> GetExecutionProviderOptions(OrtEpDevice device) =>
        new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>Gets the ordered execution-provider names to append after the selected provider.</summary>
    /// <returns>Fallback providers that should receive graph partitions not claimed by the selected provider.</returns>
    IReadOnlyList<string> GetFallbackExecutionProviderNames() => [];

    /// <summary>Applies provider-specific session settings before attaching the execution provider.</summary>
    /// <param name="device">Selected execution-provider device.</param>
    /// <param name="sessionOptions">Session options to configure.</param>
    /// <param name="freeDimensionOverrides">Model-specific dimensions available for provider configuration.</param>
    void ConfigureSessionOptions(
        OrtEpDevice device,
        SessionOptions sessionOptions,
        IReadOnlyDictionary<string, long> freeDimensionOverrides)
    {
    }

    /// <summary>Gets whether ONNX session runs should execute on a worker thread.</summary>
    bool RunOnWorkerThread => false;

    /// <summary>Gets whether ONNX session runs must be serialized.</summary>
    bool SerializeRuns => false;
}
