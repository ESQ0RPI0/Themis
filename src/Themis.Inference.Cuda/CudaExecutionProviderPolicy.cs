using Microsoft.ML.OnnxRuntime;
using Themis.Inference.Providers;

namespace Themis.Inference.Extensions;

/// <summary>Provides the default session policy for the ONNX Runtime CUDA execution provider.</summary>
internal sealed class CudaExecutionProviderPolicy : IOnnxExecutionProviderPolicy
{
    /// <summary>Gets the ONNX Runtime CUDA provider name.</summary>
    internal const string ProviderName = "CUDAExecutionProvider";

    /// <inheritdoc />
    public string ExecutionProviderName => ProviderName;

    /// <inheritdoc />
    public int GetSelectionPriority(OrtEpDevice device) => 200;
}
