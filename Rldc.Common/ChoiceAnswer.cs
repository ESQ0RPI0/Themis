using System.Text.Json.Serialization;
namespace Rldc.Common;
public sealed record ChoiceAnswer([property: JsonPropertyName("choice")] string Choice,[property: JsonPropertyName("probabilities")] IReadOnlyDictionary<string,double> Probabilities,[property: JsonPropertyName("confidence")] double Confidence):DecisionAnswer;
