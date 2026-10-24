using Microsoft.ML.OnnxRuntime;
using Themis.Inference.Providers;

namespace Themis.Inference.Extensions;

/// <summary>Provides the CUDA fallback policy used by the TensorRT integration.</summary>
internal sealed class TensorRTCudaFallbackExecutionProviderPolicy : IOnnxExecutionProviderPolicy
{
    /// <summary>Gets the ONNX Runtime CUDA provider name.</summary>
    internal const string ProviderName = "CUDAExecutionProvider";

    /// <inheritdoc />
    public string ExecutionProviderName => ProviderName;

    /// <inheritdoc />
    public int GetSelectionPriority(OrtEpDevice device)
    {
        ArgumentNullException.ThrowIfNull(device);
        return 200;
    }
}
