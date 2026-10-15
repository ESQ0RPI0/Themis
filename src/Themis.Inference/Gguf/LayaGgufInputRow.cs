namespace Themis.Inference.Gguf;

/// <summary>Contains the tokenized input and option markers for one Laya question.</summary>
internal sealed record LayaGgufInputRow(
    IReadOnlyList<int> TokenIds,
    IReadOnlyList<int> MarkerPositions,
    int QuestionType);
