using System.Text.Json.Serialization;

namespace Themis.Inference.Onnx;

/// <summary>Describes the tensor contract emitted by the RLCD ONNX exporter.</summary>
public record RlcdOnnxModelContract
{
    /// <summary>Gets the token ID input name.</summary>
    [JsonPropertyName("tokenIdsInput")]
    public required string TokenIdsInput { get; init; }

    /// <summary>Gets the attention mask input name.</summary>
    [JsonPropertyName("attentionMaskInput")]
    public required string AttentionMaskInput { get; init; }

    /// <summary>Gets the marker positions input name.</summary>
    [JsonPropertyName("markerPositionsInput")]
    public required string MarkerPositionsInput { get; init; }

    /// <summary>Gets the marker mask input name.</summary>
    [JsonPropertyName("markerMaskInput")]
    public required string MarkerMaskInput { get; init; }

    /// <summary>Gets the question type input name.</summary>
    [JsonPropertyName("questionTypeInput")]
    public required string QuestionTypeInput { get; init; }

    /// <summary>Gets the decision logits output name.</summary>
    [JsonPropertyName("decisionLogitsOutput")]
    public required string DecisionLogitsOutput { get; init; }

    /// <summary>Gets the action logits output name.</summary>
    [JsonPropertyName("actionLogitsOutput")]
    public required string ActionLogitsOutput { get; init; }

    /// <summary>Gets the fixed exported sequence length.</summary>
    [JsonPropertyName("sequenceLength")]
    public required int SequenceLength { get; init; }

    /// <summary>Gets the maximum exported option count.</summary>
    [JsonPropertyName("maxOptions")]
    public required int MaxOptions { get; init; }

    /// <summary>Gets whether the validated graph supports multiple questions in one inference call.</summary>
    /// <remarks>Defaults to false; dynamic input dimensions alone do not establish batch support.</remarks>
    [JsonPropertyName("supportsQuestionBatching")]
    public bool SupportsQuestionBatching { get; init; }

    /// <summary>Gets the optional question-type calibration temperatures.</summary>
    [JsonPropertyName("temperature")]
    public IReadOnlyList<double>? Temperature { get; init; }

    /// <summary>Gets the optional option-cardinality calibration temperatures.</summary>
    [JsonPropertyName("temperatureByOptions")]
    public IReadOnlyDictionary<string, double>? TemperatureByOptions { get; init; }
}
