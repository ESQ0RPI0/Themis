namespace Themis.Inference.Onnx;

/// <summary>Contains flattened BPE inputs and their two-dimensional tensor shape.</summary>
/// <param name="TokenIds">Flattened token IDs.</param>
/// <param name="AttentionMask">Flattened attention mask.</param>
/// <param name="TokenTypeIds">Optional flattened token type IDs.</param>
/// <param name="Shape">Batch and sequence dimensions.</param>
/// <param name="InputTokens">Number of encoded input tokens.</param>
internal sealed record BpeOnnxInputBatch(
    long[] TokenIds,
    long[] AttentionMask,
    long[]? TokenTypeIds,
    int[] Shape,
    int InputTokens);
