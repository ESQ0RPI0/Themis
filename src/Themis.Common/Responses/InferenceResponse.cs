using System.Text.Json.Serialization;
namespace Themis.Common.Responses;

/// <summary>Represents InferenceResponse data exchanged by the library.</summary>
/// <param name="Text">Gets the Text value.</param>
/// <param name="Model">Gets the Model value.</param>
/// <param name="Confidence">Gets the Confidence value.</param>
/// <param name="Usage">Gets the Usage value.</param>
/// <param name="ToolCalls">Optional tool calls requested by the model.</param>
public sealed record InferenceResponse(
    [property: JsonPropertyName("text")] string Text,
    [property: JsonPropertyName("model")] string Model,
    [property: JsonPropertyName("confidence")] double? Confidence = null,
    [property: JsonPropertyName("usage")] TokenUsage? Usage = null,
    [property: JsonPropertyName("toolCalls")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<InferenceToolCall>? ToolCalls = null
)
{
    /// <summary>Creates a response with the original text, model, confidence, and usage contract.</summary>
    /// <param name="Text">Generated text.</param>
    /// <param name="Model">Model identifier.</param>
    /// <param name="Confidence">Optional confidence score.</param>
    /// <param name="Usage">Optional token usage.</param>
    public InferenceResponse(string Text, string Model, double? Confidence, TokenUsage? Usage)
        : this(Text, Model, Confidence, Usage, null)
    {
    }

    /// <summary>Deconstructs the original response members.</summary>
    /// <param name="Text">Generated text.</param>
    /// <param name="Model">Model identifier.</param>
    /// <param name="Confidence">Optional confidence score.</param>
    /// <param name="Usage">Optional token usage.</param>
    public void Deconstruct(
        out string Text,
        out string Model,
        out double? Confidence,
        out TokenUsage? Usage)
    {
        Text = this.Text;
        Model = this.Model;
        Confidence = this.Confidence;
        Usage = this.Usage;
    }
}
