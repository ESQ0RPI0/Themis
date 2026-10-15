using System.Text.Json.Serialization;

namespace Themis.Common.Responses;

/// <summary>Represents a partial or final update from a streaming inference provider.</summary>
/// <param name="Text">Text delta for this update.</param>
/// <param name="Model">Optional model identifier that produced the update.</param>
/// <param name="ToolCalls">Optional tool calls emitted by the model.</param>
/// <param name="Usage">Optional token usage, normally present on the final update.</param>
/// <param name="IsFinal">Whether this update ends the response.</param>
public sealed record InferenceResponseUpdate(
    [property: JsonPropertyName("text")] string? Text = null,
    [property: JsonPropertyName("model")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? Model = null,
    [property: JsonPropertyName("toolCalls")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<InferenceToolCall>? ToolCalls = null,
    [property: JsonPropertyName("usage")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    TokenUsage? Usage = null,
    [property: JsonPropertyName("isFinal")] bool IsFinal = false);
