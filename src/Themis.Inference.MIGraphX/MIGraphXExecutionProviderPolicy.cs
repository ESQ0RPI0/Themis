using Microsoft.ML.OnnxRuntime;
using Themis.Inference.Providers;

namespace Themis.Inference.Extensions;

/// <summary>Applies ONNX session settings required by the MIGraphX plugin.</summary>
internal sealed class MIGraphXExecutionProviderPolicy : IOnnxExecutionProviderPolicy
{
    internal const string ProviderName = "MIGraphXExecutionProvider";
    private const int SelectionPriority = 300;

    /// <inheritdoc />
    public string ExecutionProviderName => ProviderName;

    /// <inheritdoc />
    public int GetSelectionPriority(OrtEpDevice device) => SelectionPriority;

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
