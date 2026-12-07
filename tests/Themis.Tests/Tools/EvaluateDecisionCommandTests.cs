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
