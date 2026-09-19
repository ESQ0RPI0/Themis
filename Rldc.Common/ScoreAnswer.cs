using System.Text.Json.Serialization;
namespace Rldc.Common;
public sealed record ScoreAnswer([property: JsonPropertyName("score")] double Score,[property: JsonPropertyName("expectedScore")] double ExpectedScore,[property: JsonPropertyName("probabilities")] IReadOnlyDictionary<string,double> Probabilities,[property: JsonPropertyName("legend")] IReadOnlyList<string> Legend,[property: JsonPropertyName("confidence")] double Confidence):DecisionAnswer;
