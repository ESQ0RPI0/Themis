using System.Text.Json.Serialization;
namespace Rldc.Common;
public sealed record InferenceOptions([property: JsonPropertyName("temperature")] double Temperature = 0, [property: JsonPropertyName("maxTokens")] int MaxTokens = 256, [property: JsonPropertyName("topP")] double TopP = 1);
