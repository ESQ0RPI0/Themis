using System.Text.Json.Serialization;

namespace Themis.Common;

/// <summary>Represents a non-choice answer with its probability and confidence.</summary>
/// <param name="Noul">Numeric noul value.</param>
/// <param name="Probability">Probability of the noul outcome.</param>
/// <param name="Confidence">Confidence in the reported outcome.</param>
public sealed record NoulAnswer(
    [property: JsonPropertyName("noul")] double Noul,
    [property: JsonPropertyName("probability")] double Probability,
    [property: JsonPropertyName("confidence")] double Confidence
) : DecisionAnswer;
