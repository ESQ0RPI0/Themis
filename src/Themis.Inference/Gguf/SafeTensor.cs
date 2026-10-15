namespace Themis.Inference.Gguf;

/// <summary>Describes one tensor's scalar type, shape, and optional decoded values.</summary>
internal sealed record SafeTensor(
    string DataType,
    IReadOnlyList<long> Shape,
    float[]? Float32Values);
