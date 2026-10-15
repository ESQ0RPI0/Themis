using System.Text.Json.Serialization;
namespace Themis.Common;

/// <summary>Represents InferenceOptions data exchanged by the library.</summary>
/// <param name="Temperature">Gets the Temperature value.</param>
/// <param name="MaxTokens">Gets the MaxTokens value.</param>
/// <param name="TopP">Gets the TopP value.</param>
/// <param name="StopSequences">Optional text sequences that stop generation.</param>
/// <param name="Seed">Optional deterministic sampling seed.</param>
/// <param name="FrequencyPenalty">Optional frequency penalty when supported by the provider.</param>
/// <param name="PresencePenalty">Optional presence penalty when supported by the provider.</param>
public sealed record InferenceOptions(
    [property: JsonPropertyName("temperature")] double Temperature = 0,
    [property: JsonPropertyName("maxTokens")] int MaxTokens = 256,
    [property: JsonPropertyName("topP")] double TopP = 1,
    [property: JsonPropertyName("stopSequences")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<string>? StopSequences = null,
    [property: JsonPropertyName("seed")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    long? Seed = null,
    [property: JsonPropertyName("frequencyPenalty")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    double? FrequencyPenalty = null,
    [property: JsonPropertyName("presencePenalty")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    double? PresencePenalty = null
)
{
    /// <summary>Creates an inference-options value with the original generation settings.</summary>
    /// <param name="Temperature">Sampling temperature.</param>
    /// <param name="MaxTokens">Maximum generated-token count.</param>
    /// <param name="TopP">Nucleus-sampling probability.</param>
    public InferenceOptions(double Temperature, int MaxTokens, double TopP)
        : this(Temperature, MaxTokens, TopP, null, null, null, null)
    {
    }

    /// <summary>Deconstructs the original generation settings.</summary>
    /// <param name="Temperature">Sampling temperature.</param>
    /// <param name="MaxTokens">Maximum generated-token count.</param>
    /// <param name="TopP">Nucleus-sampling probability.</param>
    public void Deconstruct(out double Temperature, out int MaxTokens, out double TopP)
    {
        Temperature = this.Temperature;
        MaxTokens = this.MaxTokens;
        TopP = this.TopP;
    }
}
