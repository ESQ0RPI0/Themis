using System.Text.Json.Serialization;
namespace Rldc.Common;

/// <summary>Represents InferenceOptions data exchanged by the library.</summary>
/// <param name="Temperature">Gets the Temperature value.</param>
/// <param name="MaxTokens">Gets the MaxTokens value.</param>
/// <param name="TopP">Gets the TopP value.</param>
public sealed record InferenceOptions(
    [property: JsonPropertyName("temperature")] double Temperature = 0,
    [property: JsonPropertyName("maxTokens")] int MaxTokens = 256,
    [property: JsonPropertyName("topP")] double TopP = 1
);
