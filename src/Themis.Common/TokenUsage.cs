using System.Text.Json.Serialization;
namespace Themis.Common;

/// <summary>Represents TokenUsage data exchanged by the library.</summary>
/// <param name="PromptTokens">Gets the PromptTokens value.</param>
/// <param name="CompletionTokens">Gets the CompletionTokens value.</param>
public sealed record TokenUsage(
    [property: JsonPropertyName("promptTokens")] int PromptTokens,
    [property: JsonPropertyName("completionTokens")] int CompletionTokens
);
