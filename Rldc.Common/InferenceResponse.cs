using System.Text.Json.Serialization;
namespace Rldc.Common;
public sealed record InferenceResponse([property: JsonPropertyName("text")] string Text, [property: JsonPropertyName("model")] string Model, [property: JsonPropertyName("confidence")] double? Confidence = null, [property: JsonPropertyName("usage")] TokenUsage? Usage = null);
