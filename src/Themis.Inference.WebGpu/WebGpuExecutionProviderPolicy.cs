using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.EP.WebGpu;
using Themis.Inference.Providers;

namespace Themis.Inference.Extensions;

/// <summary>Provides the ONNX Runtime WebGPU provider selection policy.</summary>
internal sealed class WebGpuExecutionProviderPolicy : IOnnxExecutionProviderPolicy
{
    private const int SelectionPriority = 400;

    /// <inheritdoc />
    public string ExecutionProviderName => WebGpuEp.GetEpName();

    /// <inheritdoc />
    public int GetSelectionPriority(OrtEpDevice device)
    {
        ArgumentNullException.ThrowIfNull(device);
        return SelectionPriority;
    }
}
