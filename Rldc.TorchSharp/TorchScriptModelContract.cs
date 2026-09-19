using System.Text.Json.Serialization;

namespace Rldc.TorchSharp;

/// <summary>Describes the TorchScript inputs and typed logit outputs.</summary>
public sealed record TorchScriptModelContract
{
    /// <summary>Gets the TorchScript input name for token IDs.</summary>
    [JsonPropertyName("tokenIdsInput")]
    public required string TokenIdsInput { get; init; }

    /// <summary>Gets the TorchScript input name for the attention mask.</summary>
    [JsonPropertyName("attentionMaskInput")]
    public required string AttentionMaskInput { get; init; }

    /// <summary>Gets the optional TorchScript input name for token type IDs.</summary>
    [JsonPropertyName("tokenTypeIdsInput")]
    public string? TokenTypeIdsInput { get; init; }

    /// <summary>Gets the maximum sequence length accepted by the scripted model.</summary>
    [JsonPropertyName("sequenceLength")]
    public required int SequenceLength { get; init; }

    /// <summary>Gets the output name for choice logits.</summary>
    [JsonPropertyName("choiceLogitsOutput")]
    public required string ChoiceLogitsOutput { get; init; }

    /// <summary>Gets the output name for score logits.</summary>
    [JsonPropertyName("scoreLogitsOutput")]
    public required string ScoreLogitsOutput { get; init; }

    /// <summary>Gets the output name for noul logits.</summary>
    [JsonPropertyName("noulLogitsOutput")]
    public required string NoulLogitsOutput { get; init; }
}
