using System.Text.Json.Serialization;

namespace Themis.Inference.Models;

/// <summary>Describes a standard Transformers sequence-classification ONNX contract.</summary>
public sealed record TransformersOnnxModelContract
{
    /// <summary>Gets the token ID input name.</summary>
    [JsonPropertyName("tokenIdsInput")]
    public required string TokenIdsInput { get; init; }

    /// <summary>Gets the attention mask input name.</summary>
    [JsonPropertyName("attentionMaskInput")]
    public required string AttentionMaskInput { get; init; }

    /// <summary>Gets the optional token type input name.</summary>
    [JsonPropertyName("tokenTypeIdsInput")]
    public string? TokenTypeIdsInput { get; init; }

    /// <summary>Gets the logits output name.</summary>
    [JsonPropertyName("logitsOutput")]
    public required string LogitsOutput { get; init; }

    /// <summary>Gets the exported sequence length.</summary>
    [JsonPropertyName("sequenceLength")]
    public required int SequenceLength { get; init; }

    /// <summary>Gets the number of classification labels.</summary>
    [JsonPropertyName("labelCount")]
    public required int LabelCount { get; init; }
}
