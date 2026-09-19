namespace Rldc.Common;

public static class InferencePresets
{
    public static InferencePreset Deterministic { get; } = new("deterministic", "deterministic", new(0, 256, 1));
    public static IReadOnlyList<InferencePreset> All { get; } = [Deterministic];
}
