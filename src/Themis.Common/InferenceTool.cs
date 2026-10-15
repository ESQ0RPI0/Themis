using System.Text.Json;
using System.Text.Json.Serialization;

namespace Themis.Common;

/// <summary>Describes a callable tool exposed to a conversational inference provider.</summary>
/// <param name="Name">Tool name.</param>
/// <param name="Description">Optional tool description.</param>
/// <param name="Parameters">JSON schema describing the tool parameters.</param>
public sealed record InferenceTool(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("description")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? Description,
    [property: JsonPropertyName("parameters")] JsonElement Parameters);

/// <summary>Represents a tool call produced by conversational inference.</summary>
/// <param name="Name">Name of the requested tool.</param>
/// <param name="Arguments">JSON arguments for the tool call.</param>
/// <param name="CallId">Optional identifier used to correlate a tool result.</param>
public sealed record InferenceToolCall(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("arguments")] JsonElement Arguments,
    [property: JsonPropertyName("callId")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? CallId = null);

/// <summary>Requests JSON-formatted conversational output, optionally constrained by a schema.</summary>
/// <param name="JsonSchema">Optional JSON schema for the response.</param>
/// <param name="Name">Optional schema name.</param>
/// <param name="Description">Optional schema description.</param>
public sealed record InferenceResponseFormat(
    [property: JsonPropertyName("jsonSchema")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    JsonElement? JsonSchema = null,
    [property: JsonPropertyName("name")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? Name = null,
    [property: JsonPropertyName("description")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? Description = null);
