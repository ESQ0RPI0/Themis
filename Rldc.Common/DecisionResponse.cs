using System.Text.Json.Serialization;
namespace Rldc.Common;
public sealed record DecisionResponse([property: JsonPropertyName("answers")] IReadOnlyDictionary<string,DecisionAnswer> Answers,[property: JsonPropertyName("model")] string Model,[property: JsonPropertyName("usage")] DecisionUsage Usage,[property: JsonPropertyName("routing")] RoutingMetadata? Routing=null);
