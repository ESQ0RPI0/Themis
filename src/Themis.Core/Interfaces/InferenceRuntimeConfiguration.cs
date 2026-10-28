namespace Themis.Core.Interfaces;

/// <summary>Contains inference device-selection and runtime profiling settings.</summary>
public sealed record InferenceRuntimeConfiguration
{
    /// <summary>Gets the default configuration, which leaves provider selection to the runtime.</summary>
    public static InferenceRuntimeConfiguration Default { get; } = new();

    /// <summary>Gets the required or preferred execution device.</summary>
    public InferenceExecutionPreference ExecutionPreference { get; init; }

    /// <summary>Gets the exact ONNX Runtime execution-provider name required for session creation.</summary>
    /// <remarks>
    /// When set, a matching provider device must be registered or session creation fails without falling back.
    /// The execution preference still restricts the matching device type unless it is <see cref="InferenceExecutionPreference.RuntimeDefault"/>.
    /// </remarks>
    public string? RequiredExecutionProviderName { get; init; }

    /// <summary>Gets an optional ONNX Runtime profiling file prefix.</summary>
    public string? ProfileFilePrefix { get; init; }
}
