using System.Text.Json.Serialization;
namespace Rldc.Common;
public sealed record DecisionUsage([property: JsonPropertyName("inputTokens")] int InputTokens,[property: JsonPropertyName("questions")] int Questions,[property: JsonPropertyName("latencyMilliseconds")] double LatencyMilliseconds=0);
