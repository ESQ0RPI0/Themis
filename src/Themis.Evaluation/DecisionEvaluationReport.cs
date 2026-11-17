using System.Text.Json.Serialization;
using Themis.Common;

namespace Themis.Evaluation;

/// <summary>Summarizes one deterministic offline evaluation run.</summary>
public sealed record DecisionEvaluationReport(
    [property: JsonPropertyName("provider")] string Provider,
    [property: JsonPropertyName("model")] string Model,
    [property: JsonPropertyName("caseCount")] int CaseCount,
    [property: JsonPropertyName("failureCount")] int FailureCount,
    [property: JsonPropertyName("reviewCount")] int ReviewCount,
    [property: JsonPropertyName("coverage")] double Coverage,
    [property: JsonPropertyName("p50LatencyMilliseconds")] double P50LatencyMilliseconds,
    [property: JsonPropertyName("p95LatencyMilliseconds")] double P95LatencyMilliseconds,
    [property: JsonPropertyName("throughputPerSecond")] double ThroughputPerSecond,
    [property: JsonPropertyName("usage")] DecisionUsage Usage,
    [property: JsonPropertyName("questions")] IReadOnlyList<DecisionEvaluationMetric> Questions);
