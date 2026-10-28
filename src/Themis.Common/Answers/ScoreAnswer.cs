using System.Text.Json.Serialization;

namespace Themis.Common.Answers;

/// <summary>Represents a numeric answer with an expected score and probabilities.</summary>
/// <param name="Score">Selected score index.</param>
/// <param name="ExpectedScore">Probability-weighted expected score.</param>
/// <param name="Probabilities">Probability for each legend value.</param>
/// <param name="Legend">Labels corresponding to score indexes.</param>
/// <param name="Confidence">Probability assigned to the selected score.</param>
public sealed record ScoreAnswer(
    [property: JsonPropertyName("score")] double Score,
    [property: JsonPropertyName("expectedScore")] double ExpectedScore,
    [property: JsonPropertyName("probabilities")]
    IReadOnlyDictionary<string, double> Probabilities,
    [property: JsonPropertyName("legend")] IReadOnlyList<string> Legend,
    [property: JsonPropertyName("confidence")] double Confidence
) : DecisionAnswer;
