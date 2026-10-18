using Intel.ML.OnnxRuntime.EP.OpenVINO;
using Microsoft.ML.OnnxRuntime;
using Themis.Inference.Providers;

namespace Themis.Inference.Extensions;

/// <summary>Applies ONNX session settings required by the OpenVINO plugin.</summary>
internal sealed class OpenVinoExecutionProviderPolicy : IOnnxExecutionProviderPolicy
{
    /// <inheritdoc />
    public string ExecutionProviderName => OpenVINOEp.GetEpName();

    /// <inheritdoc />
    public int GetSelectionPriority(OrtEpDevice device) => int.MaxValue;

    /// <inheritdoc />
    public void ConfigureSessionOptions(
        OrtEpDevice device,
        SessionOptions sessionOptions,
        IReadOnlyDictionary<string, long> freeDimensionOverrides)
    {
        foreach (var (name, size) in freeDimensionOverrides)
            sessionOptions.AddFreeDimensionOverrideByName(name, size);
    }
}
