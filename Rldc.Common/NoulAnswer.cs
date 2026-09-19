using System.Text.Json.Serialization;
namespace Rldc.Common;
public sealed record NoulAnswer([property: JsonPropertyName("noul")] double Noul,[property: JsonPropertyName("probability")] double Probability,[property: JsonPropertyName("confidence")] double Confidence):DecisionAnswer;
