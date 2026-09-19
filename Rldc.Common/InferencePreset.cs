using System.Text.Json.Serialization;
namespace Rldc.Common;

/// <summary>Represents InferencePreset data exchanged by the library.</summary>
/// <param name="Name">Gets the Name value.</param>
/// <param name="Model">Gets the Model value.</param>
/// <param name="Options">Gets the Options value.</param>
/// <param name="SystemPrompt">Gets the SystemPrompt value.</param>
public sealed record InferencePreset(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("model")] string Model,
    [property: JsonPropertyName("options")] InferenceOptions Options,
    [property: JsonPropertyName("systemPrompt")] string? SystemPrompt = null
);
