using System.Text.Json.Serialization;
namespace Rldc.Common;
public sealed record InferenceRequest([property: JsonPropertyName("model")] string Model, [property: JsonPropertyName("messages")] IReadOnlyList<ChatMessage> Messages, [property: JsonPropertyName("options")] InferenceOptions Options);
