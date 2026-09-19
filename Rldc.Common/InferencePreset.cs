using System.Text.Json.Serialization;
namespace Rldc.Common;
public sealed record InferencePreset([property: JsonPropertyName("name")] string Name, [property: JsonPropertyName("model")] string Model, [property: JsonPropertyName("options")] InferenceOptions Options, [property: JsonPropertyName("systemPrompt")] string? SystemPrompt = null);
