using System.Text.Json.Serialization;
namespace Themis.Common;

/// <summary>Represents ChatMessage data exchanged by the library.</summary>
/// <param name="Role">Gets the Role value.</param>
/// <param name="Content">Gets the Content value.</param>
public sealed record ChatMessage(
    [property: JsonPropertyName("role")] string Role,
    [property: JsonPropertyName("content")] string Content
)
{
    /// <summary>Gets or initializes tool calls returned with this message.</summary>
    [JsonPropertyName("tool_calls")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<InferenceToolCall>? ToolCalls { get; init; }

    /// <summary>Gets or initializes the identifier of the tool call this message answers.</summary>
    [JsonPropertyName("tool_call_id")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ToolCallId { get; init; }

    /// <summary>Gets or initializes the tool name for this tool result.</summary>
    [JsonPropertyName("tool_name")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ToolName { get; init; }
}
