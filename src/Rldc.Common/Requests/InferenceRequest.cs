using System.Text.Json.Serialization;
namespace Rldc.Common.Requests;

/// <summary>Represents InferenceRequest data exchanged by the library.</summary>
/// <param name="Model">Gets the Model value.</param>
/// <param name="Messages">Gets the Messages value.</param>
/// <param name="Options">Gets the Options value.</param>
public sealed record InferenceRequest(
    [property: JsonPropertyName("model")] string Model,
    [property: JsonPropertyName("messages")] IReadOnlyList<ChatMessage> Messages,
    [property: JsonPropertyName("options")] InferenceOptions Options
);
