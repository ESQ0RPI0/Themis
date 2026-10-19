namespace Themis.Inference.Onnx;

/// <summary>Contains the RLCD model's flattened batch inputs and their ONNX tensor shapes.</summary>
/// <param name="Ids">Flattened token IDs.</param>
/// <param name="Attention">Flattened token attention masks.</param>
/// <param name="MarkerPositions">Flattened option-marker positions.</param>
/// <param name="MarkerMask">Flattened marker validity mask.</param>
/// <param name="QuestionTypes">Question type identifiers for each batch row.</param>
/// <param name="InputShape">Two-dimensional shape for token and attention tensors.</param>
/// <param name="MarkerShape">Two-dimensional shape for marker tensors.</param>
/// <param name="InputTokens">Number of non-padding input tokens.</param>
internal sealed record RlcdOnnxInputBatch(
    long[] Ids,
    long[] Attention,
    long[] MarkerPositions,
    bool[] MarkerMask,
    long[] QuestionTypes,
    long[] InputShape,
    long[] MarkerShape,
    int InputTokens);
