using System.Text.Json.Serialization;

namespace Themis.Inference.Onnx;

/// <summary>Defines app-wide tensor-name defaults for the built-in RLCD ONNX contract.</summary>
public sealed class RlcdOnnxContractOptions
{
    /// <summary>Gets or sets the default token ID input name.</summary>
    [JsonPropertyName("defaultTokenIdsInput")]
    public string? DefaultTokenIdsInput { get; set; }

    /// <summary>Gets or sets the default attention mask input name.</summary>
    [JsonPropertyName("defaultAttentionMaskInput")]
    public string? DefaultAttentionMaskInput { get; set; }

    /// <summary>Gets or sets the default marker positions input name.</summary>
    [JsonPropertyName("defaultMarkerPositionsInput")]
    public string? DefaultMarkerPositionsInput { get; set; }

    /// <summary>Gets or sets the default marker mask input name.</summary>
    [JsonPropertyName("defaultMarkerMaskInput")]
    public string? DefaultMarkerMaskInput { get; set; }

    /// <summary>Gets or sets the default question type input name.</summary>
    [JsonPropertyName("defaultQuestionTypeInput")]
    public string? DefaultQuestionTypeInput { get; set; }

    /// <summary>Gets or sets the default decision logits output name.</summary>
    [JsonPropertyName("defaultDecisionLogitsOutput")]
    public string? DefaultDecisionLogitsOutput { get; set; }

    /// <summary>Gets or sets the default action logits output name.</summary>
    [JsonPropertyName("defaultActionLogitsOutput")]
    public string? DefaultActionLogitsOutput { get; set; }
}
