using System.Text.Json.Serialization;

namespace Themis.Evaluation;

/// <summary>Combines the legacy evaluation report with correctness-aware automation metrics.</summary>
public sealed record DecisionEvaluationQualityReport(
    [property: JsonPropertyName("report")] DecisionEvaluationReport Report,
    [property: JsonPropertyName("correctnessAwareReviewCount")] int CorrectnessAwareReviewCount,
    [property: JsonPropertyName("correctnessAwareCoverage")] double CorrectnessAwareCoverage);
