using System.Text.Json.Serialization;

namespace Themis.Common.Answers;

/// <summary>Represents a categorical answer with label probabilities.</summary>
/// <param name="Choice">Selected answer label.</param>
/// <param name="Probabilities">Probability for each answer label.</param>
/// <param name="Confidence">Probability assigned to the selected label.</param>
public sealed record ChoiceAnswer(
    [property: JsonPropertyName("choice")] string Choice,
    [property: JsonPropertyName("probabilities")]
    IReadOnlyDictionary<string, double> Probabilities,
    [property: JsonPropertyName("confidence")] double Confidence
) : DecisionAnswer;
