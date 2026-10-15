namespace Themis.Core.Interfaces;

/// <summary>Describes the execution-device requirement for an inference runtime.</summary>
public enum InferenceExecutionPreference
{
    /// <summary>Use the runtime's default execution provider selection.</summary>
    RuntimeDefault,

    /// <summary>Use an accelerator when available and otherwise allow the runtime default.</summary>
    PreferAccelerator,

    /// <summary>Require a GPU or NPU execution provider.</summary>
    RequireAccelerator,

    /// <summary>Require a GPU execution provider.</summary>
    RequireGpu
}
