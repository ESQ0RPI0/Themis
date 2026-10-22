namespace Themis.Inference.Foundry.Providers;

/// <summary>Contains the text and usage metadata returned by Foundry.</summary>
/// <param name="Model">The model name returned by Foundry, when provided.</param>
/// <param name="OutputText">Structured JSON text returned by the model.</param>
/// <param name="InputTokens">Input tokens reported by Foundry.</param>
/// <param name="OutputTokens">Output tokens reported by Foundry.</param>
internal sealed record FoundryModelResponse(
    string? Model,
    string OutputText,
    int InputTokens,
    int OutputTokens);
