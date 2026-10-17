using Microsoft.ML.OnnxRuntime;

namespace Themis.Inference.Providers;

/// <summary>Applies the session and run constraints required by DirectML.</summary>
internal sealed class DirectMlOnnxExecutionProviderPolicy : IOnnxExecutionProviderPolicy
{
    public const string ProviderName = "DmlExecutionProvider";

    /// <inheritdoc />
    public string ExecutionProviderName => ProviderName;

    /// <inheritdoc />
    public int GetSelectionPriority(OrtEpDevice device) => 100;

    /// <inheritdoc />
    public void ConfigureSessionOptions(
        OrtEpDevice device,
        SessionOptions sessionOptions,
        IReadOnlyDictionary<string, long> freeDimensionOverrides)
    {
        sessionOptions.GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_BASIC;
        sessionOptions.ExecutionMode = ExecutionMode.ORT_SEQUENTIAL;
        sessionOptions.EnableMemoryPattern = false;
        foreach (var (name, size) in freeDimensionOverrides)
            sessionOptions.AddFreeDimensionOverrideByName(name, size);
    }

    /// <inheritdoc />
    public bool RunOnWorkerThread => true;

    /// <inheritdoc />
    public bool SerializeRuns => true;
}
