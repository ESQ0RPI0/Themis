using Microsoft.ML.OnnxRuntime;
using Themis.Inference.Providers;

namespace Themis.Inference.Extensions;

/// <summary>Configures TensorRT-first execution with CUDA handling unsupported graph partitions.</summary>
internal sealed class TensorRTExecutionProviderPolicy : IOnnxExecutionProviderPolicy
{
    /// <summary>Gets the ONNX Runtime TensorRT provider name.</summary>
    internal const string ProviderName = "TensorrtExecutionProvider";
    private const string CudaProviderName = "CUDAExecutionProvider";

    /// <inheritdoc />
    public string ExecutionProviderName => ProviderName;

    /// <inheritdoc />
    public int GetSelectionPriority(OrtEpDevice device)
    {
        ArgumentNullException.ThrowIfNull(device);
        return 250;
    }

    /// <inheritdoc />
    public IReadOnlyDictionary<string, string> GetExecutionProviderOptions(OrtEpDevice device)
    {
        ArgumentNullException.ThrowIfNull(device);
        return new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["trt_engine_cache_enable"] = "0",
            ["trt_timing_cache_enable"] = "0"
        };
    }

    /// <inheritdoc />
    public IReadOnlyList<string> GetFallbackExecutionProviderNames() => [CudaProviderName];
}
