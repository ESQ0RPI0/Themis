using Themis.Common;
using Themis.Evaluation;
using Themis.Verdict.Tool;

namespace Themis.Tests.Tools;

[TestClass]
public sealed class EvaluateDecisionCommandTests
{
    [TestMethod]
    public void EvaluateQualityGates_WhenAllMetricsMeetThresholds_ReturnsEmpty()
    {
        var qualityReport = CreateQualityReport(failureCount: 0, coverage: 0.90, correctnessAwareCoverage: 0.85, accuracy: 0.92);

        var failures = EvaluateDecisionCommand.EvaluateQualityGates(
            qualityReport,
            minAccuracy: 0.85,
            minCoverage: 0.80,
            maxFailures: 0);

        Assert.AreEqual(0, failures.Count);
    }

    [TestMethod]
    public void EvaluateQualityGates_WhenAccuracyBelowMinimum_ReportsQuestionFailure()
    {
        var qualityReport = CreateQualityReport(failureCount: 0, coverage: 0.90, correctnessAwareCoverage: 0.85, accuracy: 0.70);

        var failures = EvaluateDecisionCommand.EvaluateQualityGates(
            qualityReport,
            minAccuracy: 0.80,
            minCoverage: null,
            maxFailures: null);

        Assert.AreEqual(1, failures.Count);
        StringAssert.Contains(failures[0], "department");
        StringAssert.Contains(failures[0], "--min-accuracy");
    }

    [TestMethod]
    public void EvaluateQualityGates_WhenCorrectnessAwareCoverageBelowMinimum_ReportsCoverageFailure()
    {
        var qualityReport = CreateQualityReport(failureCount: 0, coverage: 0.95, correctnessAwareCoverage: 0.65, accuracy: 0.85);

        var failures = EvaluateDecisionCommand.EvaluateQualityGates(
            qualityReport,
            minAccuracy: null,
            minCoverage: 0.75,
            maxFailures: null);

        Assert.AreEqual(1, failures.Count);
        StringAssert.Contains(failures[0], "--min-coverage");
    }

    [TestMethod]
    public void EvaluateQualityGates_WhenFailureCountExceedsMaximum_ReportsFailureCountViolation()
    {
        var qualityReport = CreateQualityReport(failureCount: 2, coverage: 0.90, correctnessAwareCoverage: 0.80, accuracy: 0.90);

        var failures = EvaluateDecisionCommand.EvaluateQualityGates(
            qualityReport,
            minAccuracy: null,
            minCoverage: null,
            maxFailures: 1);

        Assert.AreEqual(1, failures.Count);
        StringAssert.Contains(failures[0], "--max-failures");
    }

    [TestMethod]
    public void FormatSummary_WhenQualityReportProvided_IncludesCorrectnessAwareCoverage()
    {
        var qualityReport = CreateQualityReport(failureCount: 0, coverage: 0.90, correctnessAwareCoverage: 0.80, accuracy: 0.88);

        var summary = EvaluateDecisionCommand.FormatSummary(qualityReport);

        StringAssert.Contains(summary, "correctness-aware coverage");
        StringAssert.Contains(summary, "department (choice)");
    }

    [TestMethod]
    [DataRow("-0.1")]
    [DataRow("1.5")]
    [DataRow("NaN")]
    public void ParseOptionalUnitIntervalOption_WhenOutOfRange_ThrowsArgumentException(string rawValue)
    {
        Assert.ThrowsExactly<ArgumentException>(() =>
            EvaluateDecisionCommand.ParseOptionalUnitIntervalOption(rawValue, "min-accuracy"));
    }

    [TestMethod]
    public void ParseOptionalNonNegativeIntOption_WhenNegative_ThrowsArgumentException()
    {
        Assert.ThrowsExactly<ArgumentException>(() =>
            EvaluateDecisionCommand.ParseOptionalNonNegativeIntOption("-1", "max-failures"));
    }

    [TestMethod]
    public void EvaluateQualityGates_WhenMultipleGatesAndOneOfThreeQuestionsFail_ReportsAllViolations()
    {
        var qualityReport = CreateMultiQuestionQualityReport(
            failureCount: 3,
            coverage: 0.90,
            correctnessAwareCoverage: 0.68,
            departmentAccuracy: 0.95,
            severityAccuracy: 0.72,
            escalateAccuracy: 0.88);

        var failures = EvaluateDecisionCommand.EvaluateQualityGates(
            qualityReport,
            minAccuracy: 0.85,
            minCoverage: 0.75,
            maxFailures: 1);

        Assert.AreEqual(3, failures.Count);
        StringAssert.Contains(failures[0], "--max-failures");
        StringAssert.Contains(failures[1], "--min-coverage");
        StringAssert.Contains(failures[2], "severity");
        StringAssert.Contains(failures[2], "--min-accuracy");
    }

    [TestMethod]
    public void FormatSummary_WhenCalibrationMetricsAreUnavailable_WritesNaPlaceholders()
    {
        var metric = new DecisionEvaluationMetric(
            QuestionId: "escalate",
            AnswerKind: "noul",
            Count: 10,
            Correct: 9,
            Accuracy: 0.90,
            BrierScore: null,
            ExpectedCalibrationError: null,
            ConfusionCounts: new Dictionary<string, int> { ["true => true"] = 9 });
        var report = new DecisionEvaluationReport(
            Provider: "onnx",
            Model: "incident-triage",
            CaseCount: 10,
            FailureCount: 0,
            ReviewCount: 1,
            Coverage: 0.90,
            P50LatencyMilliseconds: 8.4,
            P95LatencyMilliseconds: 15.2,
            ThroughputPerSecond: 62.5,
            Usage: new DecisionUsage(50, 10, 80),
            Questions: [metric]);
        var qualityReport = new DecisionEvaluationQualityReport(report, 1, 0.90);

        var summary = EvaluateDecisionCommand.FormatSummary(qualityReport);

        StringAssert.Contains(summary, "escalate (noul)");
        StringAssert.Contains(summary, "Brier n/a, ECE n/a");
    }

    [TestMethod]
    [DataRow("0", 0.0)]
    [DataRow("1", 1.0)]
    [DataRow("0.75", 0.75)]
    public void ParseUnitIntervalOption_WhenBoundaryValueProvided_ReturnsParsedValue(string rawValue, double expected)
    {
        var parsed = EvaluateDecisionCommand.ParseUnitIntervalOption(rawValue, "threshold", defaultValue: 0.5);

        Assert.AreEqual(expected, parsed);
    }

    [TestMethod]
    public void ParseUnitIntervalOption_WhenNullProvided_ReturnsDefaultValue()
    {
        var parsed = EvaluateDecisionCommand.ParseUnitIntervalOption(null, "threshold", defaultValue: 0.5);

        Assert.AreEqual(0.5, parsed);
    }

    private static DecisionEvaluationQualityReport CreateMultiQuestionQualityReport(
        int failureCount,
        double coverage,
        double correctnessAwareCoverage,
        double departmentAccuracy,
        double severityAccuracy,
        double escalateAccuracy)
    {
        DecisionEvaluationMetric[] metrics =
        [
            new("department", "choice", 40, (int)Math.Round(departmentAccuracy * 40), departmentAccuracy, 0.05, 0.02, new Dictionary<string, int>()),
            new("severity", "score", 30, (int)Math.Round(severityAccuracy * 30), severityAccuracy, 0.14, 0.09, new Dictionary<string, int>()),
            new("escalate", "noul", 30, (int)Math.Round(escalateAccuracy * 30), escalateAccuracy, 0.07, 0.03, new Dictionary<string, int>())
        ];
        var report = new DecisionEvaluationReport(
            Provider: "onnx",
            Model: "support-triage",
            CaseCount: 100,
            FailureCount: failureCount,
            ReviewCount: 10,
            Coverage: coverage,
            P50LatencyMilliseconds: 11.2,
            P95LatencyMilliseconds: 22.8,
            ThroughputPerSecond: 48.0,
            Usage: new DecisionUsage(1000, 100, 1100),
            Questions: metrics);
        return new DecisionEvaluationQualityReport(report, 32, correctnessAwareCoverage);
    }

    private static DecisionEvaluationQualityReport CreateQualityReport(
        int failureCount,
        double coverage,
        double correctnessAwareCoverage,
        double accuracy)
    {
        var metric = new DecisionEvaluationMetric(
            QuestionId: "department",
            AnswerKind: "choice",
            Count: 10,
            Correct: (int)Math.Round(accuracy * 10),
            Accuracy: accuracy,
            BrierScore: 0.08,
            ExpectedCalibrationError: 0.03,
            ConfusionCounts: new Dictionary<string, int> { ["billing->billing"] = 8 });
        var report = new DecisionEvaluationReport(
            Provider: "onnx",
            Model: "support-triage",
            CaseCount: 10,
            FailureCount: failureCount,
            ReviewCount: 1,
            Coverage: coverage,
            P50LatencyMilliseconds: 12.5,
            P95LatencyMilliseconds: 24.0,
            ThroughputPerSecond: 40.0,
            Usage: new DecisionUsage(100, 10, 110),
            Questions: [metric]);
        return new DecisionEvaluationQualityReport(
            Report: report,
            CorrectnessAwareReviewCount: 2,
            CorrectnessAwareCoverage: correctnessAwareCoverage);
    }
}
