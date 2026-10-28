using Microsoft.ML.OnnxRuntime;
using Themis.Inference.Providers;

namespace Themis.Inference.Extensions;

/// <summary>Selects Qualcomm QNN NPU devices and excludes QNN devices backed by a GPU.</summary>
internal sealed class QnnExecutionProviderPolicy : IOnnxExecutionProviderPolicy
{
    internal const string ProviderName = "QNNExecutionProvider";

    /// <inheritdoc />
    public string ExecutionProviderName => ProviderName;

    /// <inheritdoc />
    public bool IsDeviceEligible(OrtEpDevice device)
    {
        ArgumentNullException.ThrowIfNull(device);
        return device.HardwareDevice.Type is OrtHardwareDeviceType.NPU;
    }

    /// <inheritdoc />
    public int GetSelectionPriority(OrtEpDevice device)
    {
        ArgumentNullException.ThrowIfNull(device);
        return 300;
    }
}
