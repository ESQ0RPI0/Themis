using System.Text.Json.Serialization;
namespace Rldc.Common.Responses;

/// <summary>Represents InferenceResponse data exchanged by the library.</summary>
/// <param name="Text">Gets the Text value.</param>
/// <param name="Model">Gets the Model value.</param>
/// <param name="Confidence">Gets the Confidence value.</param>
/// <param name="Usage">Gets the Usage value.</param>
public sealed record InferenceResponse(
    [property: JsonPropertyName("text")] string Text,
    [property: JsonPropertyName("model")] string Model,
    [property: JsonPropertyName("confidence")] double? Confidence = null,
    [property: JsonPropertyName("usage")] TokenUsage? Usage = null
);
