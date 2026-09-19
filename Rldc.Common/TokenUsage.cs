using System.Text.Json.Serialization;
namespace Rldc.Common;
public sealed record TokenUsage([property: JsonPropertyName("promptTokens")] int PromptTokens, [property: JsonPropertyName("completionTokens")] int CompletionTokens);
