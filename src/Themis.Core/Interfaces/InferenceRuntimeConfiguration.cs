namespace Themis.Core.Interfaces;

/// <summary>Contains runtime-neutral inference device and profiling preferences.</summary>
public sealed record InferenceRuntimeConfiguration
{
    /// <summary>Gets the default configuration, which leaves provider selection to the runtime.</summary>
    public static InferenceRuntimeConfiguration Default { get; } = new();

    /// <summary>Gets the required or preferred execution device.</summary>
    public InferenceExecutionPreference ExecutionPreference { get; init; }

    /// <summary>Gets an optional ONNX Runtime profiling file prefix.</summary>
    public string? ProfileFilePrefix { get; init; }
}
