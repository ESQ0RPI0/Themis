namespace Themis.Inference.Gguf;

/// <summary>Contains the tokenized input and option markers for one RLCD question.</summary>
internal sealed record RlcdGgufInputRow(
    IReadOnlyList<int> TokenIds,
    IReadOnlyList<int> MarkerPositions,
    int QuestionType);
