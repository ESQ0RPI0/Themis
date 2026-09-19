namespace Rldc.Common;

/// <summary>Provides predefined inference configurations.</summary>
public static class InferencePresets
{
    /// <summary>Gets the deterministic inference preset.</summary>
    public static InferencePreset Deterministic { get; } = new("deterministic", "deterministic", new(0, 256, 1));
    /// <summary>Gets all available inference presets.</summary>
    public static IReadOnlyList<InferencePreset> All { get; } = [Deterministic];
}
