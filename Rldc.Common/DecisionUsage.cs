using System.Text.Json.Serialization;

namespace Rldc.Common;

/// <summary>Reports measurements for a decision inference operation.</summary>
/// <param name="InputTokens">Number of input tokens processed.</param>
/// <param name="Questions">Number of questions evaluated.</param>
/// <param name="LatencyMilliseconds">Elapsed inference time in milliseconds.</param>
public sealed record DecisionUsage(
    [property: JsonPropertyName("inputTokens")] int InputTokens,
    [property: JsonPropertyName("questions")] int Questions,
    [property: JsonPropertyName("latencyMilliseconds")] double LatencyMilliseconds = 0
);
